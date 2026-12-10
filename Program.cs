using System;
using System.Diagnostics;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

namespace RyzenTempGlass;

static class Program
{
    const string SingleInstanceMutexName = @"Local\RyzenTempGlass_SingleInstance_mopretyy";
    const string ActivateEventName = @"Local\RyzenTempGlass_ActivateEvent_mopretyy";

    [STAThread]
    static void Main(string[] args)
    {
        if (!IsAdministrator())
        {
            var info = new ProcessStartInfo
            {
                FileName = Environment.ProcessPath ?? Application.ExecutablePath,
                UseShellExecute = true,
                Verb = "runas"
            };
            try { Process.Start(info); }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { }
            return;
        }

        using var mutex = new Mutex(true, SingleInstanceMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(ActivateEventName);
                ev.Set();
            }
            catch { }
            return;
        }

        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);

        using var activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        string? captureOutput = args.Length == 2 && args[0] == "--capture" ? System.IO.Path.GetFullPath(args[1]) : null;
        using var ctx = new TrayApplicationContext(activateEvent, captureOutput);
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
    readonly DesktopWidgetForm _widgetForm;
    readonly TrayManager _trayManager;
    readonly RegisteredWaitHandle _activateWait;
    readonly SynchronizationContext _uiContext;
    bool _exiting;

    public TrayApplicationContext(EventWaitHandle activateEvent, string? captureOutput = null)
    {
        var winFormsContext = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(winFormsContext);
        _uiContext = winFormsContext;

        var settings = captureOutput == null ? AppSettings.Load() : WindowsCapture.CreateSettings(captureOutput);
        _controller = new RyzenController(settings);
        if (captureOutput == null) _controller.RestoreActiveProfile();

        _mainWindow = new GlassWindow(_controller, ResetWidgetPosition, ExitApplication);
        _widgetForm = new DesktopWidgetForm(_controller, () => { ShowMainWindow(); _mainWindow.OpenAppearance(); }, ExitApplication);
        _trayManager = new TrayManager(_controller, ShowMainWindow, ExitApplication);

        _ = _mainWindow.Handle;

        _activateWait = ThreadPool.RegisterWaitForSingleObject(
            activateEvent,
            (_, _) => _uiContext.Post(_ => ShowMainWindow(), null),
            null,
            Timeout.Infinite,
            false);

        _mainWindow.Show();
        if (settings.WidgetEnabled)
            _widgetForm.Show();
        if (captureOutput != null)
            WindowsCapture.Run(captureOutput, _mainWindow, _widgetForm, _trayManager, _controller, ExitApplication);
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
            s.WidgetX = null;
            s.WidgetY = null;
            s.WidgetEnabled = true;
        });
        _widgetForm.SyncPositionFromSettings();
    }

    void ExitApplication()
    {
        if (_exiting) return;
        _exiting = true;

        _activateWait.Unregister(null);
        _trayManager.Dispose();

        _widgetForm.AllowRealClose = true;
        _widgetForm.Close();
        _widgetForm.Dispose();

        _mainWindow.AllowRealClose = true;
        _mainWindow.Close();
        _mainWindow.Dispose();

        ExitThread();
    }
}
