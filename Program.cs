using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Security.Principal;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

namespace RyzenTempGlass;

static class Program
{
    const string SingleInstanceMutexName = @"Local\RyzenTempGlass_SingleInstance_mopretyy";
    const string ActivateEventName = @"Local\RyzenTempGlass_ActivateEvent_mopretyy";

    [STAThread]
    static void Main(string[] args)
    {
        bool preview = args.Contains("--preview", StringComparer.OrdinalIgnoreCase) ||
            args.Contains("--preview-check", StringComparer.OrdinalIgnoreCase) ||
            Path.GetFileNameWithoutExtension(Environment.ProcessPath ?? "").Contains("Preview", StringComparison.OrdinalIgnoreCase);
        string? captureOutput = args.Length == 2 && args[0] == "--capture" ? Path.GetFullPath(args[1]) : null;
        if (!preview && captureOutput == null && !IsAdministrator())
        {
            var info = new ProcessStartInfo
            {
                FileName = Environment.ProcessPath ?? Application.ExecutablePath,
                UseShellExecute = true,
                Verb = "runas",
                Arguments = string.Join(" ", args.Select(a => "\"" + a.Replace("\"", "\\\"") + "\""))
            };
            try { Process.Start(info); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
            return;
        }

        var suffix = preview ? "_Preview" : captureOutput != null ? "_Capture" : "";
        using var mutex = new Mutex(true, SingleInstanceMutexName + suffix, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(ActivateEventName + suffix);
                ev.Set();
            }
            catch { }
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        using var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName + suffix);
        string? previewOutput = args.Length == 2 && args[0] == "--preview-check" ? Path.GetFullPath(args[1]) : null;
        using var ctx = new TrayApplicationContext(activateEvent, captureOutput, preview, previewOutput);
        Application.Run(ctx);
    }

    static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }
}

sealed class TrayApplicationContext : ApplicationContext
{
    readonly RyzenController _controller;
    readonly GlassWindow _mainWindow;
    readonly GlassWindow _settingsWindow;
    readonly DesktopWidgetForm _widgetForm;
    readonly TrayManager _trayManager;
    readonly RegisteredWaitHandle _activateWait;
    readonly SynchronizationContext _uiContext;
    readonly bool _startupHooks;
    bool _lastOnAc;
    bool _exiting;

    public TrayApplicationContext(EventWaitHandle activateEvent, string? captureOutput = null, bool preview = false, string? previewOutput = null)
    {
        var winFormsContext = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(winFormsContext);
        _uiContext = winFormsContext;

        var previewPath = Path.Combine(AppSettings.SettingsDirectory, "preview-settings.json");
        var settings = captureOutput != null ? WindowsCapture.CreateSettings(captureOutput) :
            AppSettings.Load(preview ? previewPath : null);
        if (preview) settings.StoragePath = previewPath;
        (Engine.EngineServices Services, Engine.EnginePaths Paths)? captureFixture =
            captureOutput != null ? WindowsCapture.CreateEngineFixture(captureOutput) : null;
        _controller = new RyzenController(settings, previewOnly: preview,
            engineServices: captureFixture?.Services, enginePaths: captureFixture?.Paths);
        _startupHooks = captureOutput == null && !preview;
        if (_startupHooks)
        {
            _lastOnAc = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
            _controller.InitializeEngine();
            _controller.RestoreActiveProfile();
            if (_lastOnAc)
                _ = Task.Run(async () => await _controller.ApplyStartupProfileIfNeededAsync());
            else
                _ = Task.Run(async () => await _controller.ApplyAutonomyOnBatteryIfNeededAsync());
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
        }

        _settingsWindow = new GlassWindow(_controller, ResetWidgetPosition, ExitApplication, settingsSurface: true, openMain: ShowMainWindow);
        _mainWindow = new GlassWindow(_controller, ResetWidgetPosition, ExitApplication, openSettings: ShowSettings);
        _mainWindow.CaptureMode = _settingsWindow.CaptureMode = captureOutput != null || previewOutput != null;
        _widgetForm = new DesktopWidgetForm(_controller);
        _mainWindow.WidgetBounds = () => _controller.Settings.WidgetEnabled
            ? new Rectangle(_widgetForm.DesktopScreenPosition, _widgetForm.Size) : Rectangle.Empty;
        _settingsWindow.WidgetBounds = () => new Rectangle(_widgetForm.DesktopScreenPosition, _widgetForm.Size);
        _widgetForm.DesktopBoundsChanged += _mainWindow.RepositionMenu;
        _trayManager = new TrayManager(_controller, ShowMainWindow, ExitApplication);

        _ = _mainWindow.Handle;

        _activateWait = ThreadPool.RegisterWaitForSingleObject(
            activateEvent,
            (_, _) => _uiContext.Post(_ => ShowMainWindow(), null),
            null,
            Timeout.Infinite,
            false);

        _mainWindow.ShowAndActivate();
        if (settings.WidgetEnabled)
            _widgetForm.Show();
        if (captureOutput != null)
            WindowsCapture.Run(captureOutput, _mainWindow, _settingsWindow, _widgetForm, _trayManager, _controller, ExitApplication);
        else if (previewOutput != null)
            WindowsCapture.RunPreview(previewOutput, _mainWindow, _settingsWindow, _widgetForm, _controller, ExitApplication);
    }

    void ShowSettings()
    {
        if (_exiting) return;
        _settingsWindow.OpenSection(_mainWindow.RequestedSection ?? "appearance");
        _mainWindow.RequestedSection = null;
        _settingsWindow.ShowAndActivate();
    }

    void ShowMainWindow()
    {
        if (_exiting) return;
        _mainWindow.ShowAndActivate();
    }

    void ResetWidgetPosition()
    {
        _controller.UpdateSettings(s =>
        {
            s.WidgetCorner = "free";
            s.WidgetX = null;
            s.WidgetY = null;
            s.WidgetEnabled = true;
        });
        _widgetForm.SyncPositionFromSettings();
    }

    void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (_exiting || !_startupHooks) return;
        var onAc = SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
        var enteredAc = onAc && !_lastOnAc;
        var leftAc = !onAc && _lastOnAc;
        _lastOnAc = onAc;
        if (e.Mode != PowerModes.StatusChange) return;
        if (enteredAc)
            _ = Task.Run(async () => await _controller.ApplyStartupProfileIfNeededAsync());
        else if (leftAc)
            _ = Task.Run(async () => await _controller.ApplyAutonomyOnBatteryIfNeededAsync());
    }

    void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;

        if (_startupHooks) SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        _activateWait.Unregister(null);
        _trayManager.Dispose();
        _controller.Dispose();

        _widgetForm.AllowRealClose = true;
        _widgetForm.Close();
        _widgetForm.Dispose();

        _mainWindow.AllowRealClose = true;
        _mainWindow.Close();
        _mainWindow.Dispose();
        _settingsWindow.AllowRealClose = true;
        _settingsWindow.Close();
        _settingsWindow.Dispose();

        ExitThread();
    }
}
