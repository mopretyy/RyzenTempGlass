using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace RyzenTempGlass;

sealed class GlassWindow : Form
{
    const int CornerRadius = 8;

    readonly RyzenController _controller;
    readonly Action _resetWidgetPos;
    readonly Action _exitApp;
    readonly WebView2 _wv;
    readonly bool _settingsSurface;
    readonly Action? _openSettings;
    readonly Action? _openMain;
    readonly System.Windows.Forms.Timer _wallpaperTimer = new() { Interval = 5000 };
    readonly System.Windows.Forms.Timer _monitorTimer = new() { Interval = 1000 };
    internal string? InitializationError;
    internal string? RequestedSection;
    internal Func<Rectangle>? WidgetBounds;
    string? _sectionToOpen;

    internal void RepositionMenu()
    {
        if (_settingsSurface || !Visible) return;
        var area = Screen.FromRectangle(Bounds).WorkingArea;
        if (!PlaceMenu(area)) Hide(); // No available space is safer than covering the capsule.
    }

    bool PlaceMenu(Rectangle area)
    {
        var preferred = new Size(LogicalToDeviceUnits(380), LogicalToDeviceUnits(690));
        if (SurfacePlacement.MenuBounds(area, preferred, WidgetBounds?.Invoke() ?? Rectangle.Empty) is not Rectangle bounds)
            return false;
        Bounds = bounds;
        return true;
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        // WinForms applies the suggested DPI bounds first. Re-evaluate with the
        // new DPI afterwards, rather than scaling an already constrained size.
        if (!_settingsSurface && IsHandleCreated)
            BeginInvoke(new Action(() => { if (!IsDisposed) RepositionMenu(); }));
    }

    bool _ready;
    bool _surfaceReady;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AllowRealClose { get; set; }

    public GlassWindow(RyzenController controller, Action resetWidgetPos, Action exitApp,
        bool settingsSurface = false, Action? openSettings = null, Action? openMain = null)
    {
        _controller = controller;
        _resetWidgetPos = resetWidgetPos;
        _exitApp = exitApp;
        _settingsSurface = settingsSurface;
        _openSettings = openSettings;
        _openMain = openMain;

        Text = settingsSurface ? "Настройки — Ryzen Control" : "Ryzen Control";
        FormBorderStyle = FormBorderStyle.None;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = settingsSurface ? new Size(640, 780) : new Size(380, 690);
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.Black;
        MaximizeBox = false;
        ShowInTaskbar = settingsSurface;

        Icon = IconHelper.LoadAppIcon(_controller.Settings.ResolvePaths().ClassicRoot);

        _wv = new WebView2 { Dock = DockStyle.Fill, BackColor = Color.Black, DefaultBackgroundColor = Color.Transparent };
        Controls.Add(_wv);

        _controller.StateChanged += PushStateToUi;
        _controller.SettingsChanged += PushStateToUi;
        _controller.ProfileApplied += OnProfileApplied;
        _wallpaperTimer.Tick += (_, _) => { if (Visible) { WallpaperGlass.Refresh(); PushStateToUi(); } };
        _wallpaperTimer.Start();
        _monitorTimer.Tick += (_, _) => { if (Visible && _ready) PushStateToUi(); };
        Deactivate += (_, _) => { if (!_settingsSurface && !CaptureMode) Hide(); };
        VisibleChanged += async (_, _) =>
        {
            if (!_ready || _wv.CoreWebView2 == null) return;
            try
            {
                if (Visible) { _wv.CoreWebView2.Resume(); _monitorTimer.Start(); PushStateToUi(); }
                else { _monitorTimer.Stop(); await _wv.CoreWebView2.TrySuspendAsync(); }
            }
            catch (InvalidOperationException) { /* Runtime may still be changing visibility. */ }
            catch (COMException) { /* Suspending is a resource optimization, not a prerequisite. */ }
        };

        Shown += async (_, _) =>
        {
            ApplyRoundedWindow();
            try
            {
                await InitWebViewAsync();
                await ExecuteUiAsync(_settingsSurface ? "navigate('settings')" : "navigate('home')");
                if (_sectionToOpen != null) await ExecuteUiAsync($"selectTab({JsonSerializer.Serialize(_sectionToOpen)})");
                PushStateToUi();
                _surfaceReady = true;
                if (Visible) _monitorTimer.Start();
            }
            catch (Exception ex)
            {
                InitializationError = ex.ToString();
                if (CaptureMode) return;
                MessageBox.Show(
                    this,
                    $"Не удалось запустить WebView2 (проверьте наличие Microsoft Edge WebView2 Runtime):\n\n{ex.Message}",
                    "Ryzen Control — Ошибка WebView2",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };
    }

    public void ShowAndActivate()
    {
        var area = Screen.FromPoint(Cursor.Position).WorkingArea;
        if (_settingsSurface)
        {
            ClientSize = new Size(Math.Min(LogicalToDeviceUnits(640), area.Width - LogicalToDeviceUnits(24)),
                Math.Min(LogicalToDeviceUnits(780), area.Height - LogicalToDeviceUnits(32)));
            if (!Visible) Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        }
        else
        {
            if (!PlaceMenu(area)) { Hide(); return; }
        }
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
        BringToFront();
        SetForegroundWindow(Handle);
        PushStateToUi();
    }

    async Task InitWebViewAsync()
    {
        var udf = Path.Combine(Path.GetTempPath(), "RyzenTempGlass_WebView2" +
            (_controller.PreviewOnly ? "_Preview" : CaptureMode ? "_Capture" : "") +
            (_settingsSurface ? "_Settings" : "_Menu"));
        // Separate browser profiles/processes keep the second controller isolated
        // from a runtime rejecting shared-profile creation (0x8007139F).
        var env = await CoreWebView2Environment.CreateAsync(null, udf);
        await _wv.EnsureCoreWebView2Async(env);

        _wv.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
        _wv.CoreWebView2.Settings.AreDevToolsEnabled = false;
        _wv.CoreWebView2.Settings.IsStatusBarEnabled = false;
        _wv.CoreWebView2.Settings.IsZoomControlEnabled = false;
        _wv.CoreWebView2.Settings.IsPinchZoomEnabled = false;
        _wv.CoreWebView2.Settings.IsSwipeNavigationEnabled = false;
        _wv.DefaultBackgroundColor = Color.Transparent;

        _wv.CoreWebView2.WebMessageReceived += OnWebMessage;
        _wv.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;

        var loaded = new TaskCompletionSource<bool>();
        _wv.CoreWebView2.NavigationCompleted += (_, e) =>
        {
            _ready = e.IsSuccess;
            loaded.TrySetResult(e.IsSuccess);
        };

        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("RyzenTempGlass.ui.index.html")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        _wv.CoreWebView2.NavigateToString(reader.ReadToEnd());

        await loaded.Task;
    }

    void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        var raw = e.TryGetWebMessageAsString();
        try
        {
            var node = JsonNode.Parse(raw);
            var cmd = node?["cmd"]?.GetValue<string>() ?? "";
            switch (cmd)
            {
                case "ready":
                    _ready = true;
                    PushStateToUi();
                    break;
                case "applyProfile":
                    var key = node?["key"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(key))
                        _ = _controller.ApplyProfileAsync(key);
                    break;
                case "setWidgetEnabled":
                    var enabled = node?["enabled"]?.GetValue<bool>() ?? true;
                    _controller.UpdateSettings(s => s.WidgetEnabled = enabled);
                    break;
                case "setAppearance":
                    _controller.UpdateSettings(s =>
                    {
                        if (node?["widgetOpacity"] is JsonNode opacity)
                            s.WidgetOpacity = opacity.GetValue<int>();
                        if (node?["widgetMaterial"] is JsonNode material)
                            s.WidgetMaterial = material.GetValue<string>();
                        if (node?["widgetStyle"] is JsonNode style) s.WidgetStyle = style.GetValue<string>();
                        if (node?["smartTransparency"] is JsonNode smart) s.SmartTransparency = smart.GetValue<bool>();
                        if (node?["widgetLabel"] is JsonNode label) s.WidgetLabel = label.GetValue<bool>();
                        if (node?["widgetLocked"] is JsonNode locked) s.WidgetLocked = locked.GetValue<bool>();
                        if (node?["widgetCorner"] is JsonNode corner)
                        {
                            var bounds = WidgetBounds?.Invoke() ?? Rectangle.Empty;
                            // Resolve the current monitor before changing the anchor.
                            var point = bounds.IsEmpty ? s.GetSafeWidgetLocation(Size.Empty) : bounds.Location;
                            s.WidgetScreen = Screen.FromPoint(point).DeviceName;
                            s.WidgetCorner = corner.GetValue<string>();
                        }
                        if (node?["widgetScale"] is JsonNode scale) s.WidgetScale = scale.GetValue<int>();
                        if (node?["wallpaperColor"] is JsonNode autoColor) s.WallpaperColor = autoColor.GetValue<bool>();
                        if (node?["customColor"] is JsonNode color) s.CustomColor = color.GetValue<string>();
                        if (node?["menuTint"] is JsonNode tint) s.MenuTint = tint.GetValue<string>();
                        if (node?["rightClickMenu"] is JsonNode rightClick) s.RightClickMenu = rightClick.GetValue<bool>();
                        if (node?["pauseWidgetUnderLoad"] is JsonNode pause) s.PauseWidgetUnderLoad = pause.GetValue<bool>();
                        s.NormalizeAppearance();
                    });
                    break;
                case "setModeConfig":
                    var configPath = node?["path"]?.GetValue<string>();
                    if (!string.IsNullOrEmpty(configPath))
                    {
                        var previousError = _controller.LastMessageIsError;
                        var previousMessage = _controller.LastMessage;
                        _controller.SetModeConfigValue(configPath, node?["value"]?.DeepClone());
                        var failed = _controller.LastMessageIsError && (!previousError || _controller.LastMessage != previousMessage);
                        _ = SendAsync(new { type = "toast", detail = failed
                            ? $"Не удалось сохранить параметр: {_controller.LastMessage}" : "Параметр сохранён", bad = failed });
                    }
                    break;
                case "killProcess":
                    var killPid = node?["pid"]?.GetValue<int>() ?? 0;
                    _ = KillProcessFromUiAsync(killPid);
                    break;
                case "openSettings":
                    RequestedSection = node?["tab"]?.GetValue<string>();
                    // A new controller/modal dialog cannot be created re-entrantly
                    // inside WebView2's COM WebMessageReceived callback.
                    BeginInvoke(new Action(() => _openSettings?.Invoke()));
                    if (!_settingsSurface && !CaptureMode) Hide();
                    break;
                case "openMain":
                    if (_openMain != null) { BeginInvoke(new Action(_openMain)); Hide(); }
                    else if (!_settingsSurface) ShowAndActivate();
                    break;
                case "resetWidgetPos":
                    _resetWidgetPos();
                    _ = SendAsync(new { type = "toast", detail = "Позиция виджета сброшена", bad = false });
                    break;
                case "dragStart":
                    StartDrag();
                    break;
                case "minimize":
                    WindowState = FormWindowState.Minimized;
                    break;
                case "closeToTray":
                    Hide();
                    break;
                case "exitApp":
                    _exitApp();
                    break;
            }
        }
        catch (Exception ex)
        {
            _ = SendAsync(new { type = "toast", detail = $"Не удалось сохранить изменение: {ex.Message}", bad = true });
        }
    }

    async Task KillProcessFromUiAsync(int pid)
    {
        ProcessKillResult result;
        try
        {
            result = await _controller.KillProcessAsync(pid);
        }
        catch (Exception ex)
        {
            result = new ProcessKillResult(false, $"Не удалось завершить: {ex.Message}");
        }
        await SendAsync(new { type = "toast", detail = result.Detail, bad = !result.Success, source = "kill", pid });
        PushStateToUi();
    }

    void OnProfileApplied(ApplyResult result)
    {
        if (!result.Success)
        {
            _ = SendAsync(new { type = "toast", source = "profile", detail = result.Detail, bad = true });
        }
        else if (result.BrightnessWarning ||
                 System.Text.RegularExpressions.Regex.IsMatch(result.Detail, "не подтвержд", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            _ = SendAsync(new { type = "toast", detail = result.Detail, bad = false });
        }
    }

    void PushStateToUi()
    {
        _ = SendAsync(new
        {
            type = "state",
            activeKey = _controller.ActiveProfile,
            busy = _controller.IsBusy,
            busyKey = _controller.BusyKey,
            profileError = _controller.LastMessageIsError,
            widgetEnabled = _controller.Settings.WidgetEnabled,
            widgetOpacity = _controller.Settings.WidgetOpacity,
            widgetMaterial = _controller.Settings.WidgetMaterial,
            widgetStyle = _controller.Settings.WidgetStyle,
            smartTransparency = _controller.Settings.SmartTransparency,
            widgetLabel = _controller.Settings.WidgetLabel,
            widgetLocked = _controller.Settings.WidgetLocked,
            widgetScale = _controller.Settings.WidgetScale,
            widgetCorner = _controller.Settings.WidgetCorner,
            wallpaperColor = _controller.Settings.WallpaperColor,
            customColor = _controller.Settings.CustomColor,
            menuTint = _controller.Settings.MenuTint,
            rightClickMenu = _controller.Settings.RightClickMenu,
            pauseWidgetUnderLoad = _controller.Settings.PauseWidgetUnderLoad,
            lastApplyMilliseconds = _controller.LastApplyMilliseconds,
            wallpaperColors = WallpaperGlass.Palette,
            previewOnly = _controller.PreviewOnly,
            monitor = _controller.MonitorJson,
            modeConfig = _controller.ModeConfigJson,
            modeSchema = _controller.ModeSchemaJson,
            scriptExists = _controller.Settings.ScriptExists()
        });
    }

    internal bool IsUiReady => _surfaceReady;
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool CaptureMode { get; set; }
    internal Task<string> ExecuteUiAsync(string script) => _wv.CoreWebView2.ExecuteScriptAsync(script);
    internal void OpenSection(string section)
    {
        _sectionToOpen = section is "engine" or "connection" ? "engine" : "appearance";
        if (_ready) _ = ExecuteUiAsync($"selectTab({JsonSerializer.Serialize(_sectionToOpen)})");
    }
    internal async void OpenAppearance()
    {
        if (_openSettings != null) _openSettings();
        else if (_ready) await ExecuteUiAsync("navigate('settings');selectTab('appearance')");
    }

    async Task SendAsync(object payload)
    {
        if (!IsHandleCreated || !_ready || IsDisposed || (!Visible && _surfaceReady)) return;
        var json = JsonSerializer.Serialize(payload);
        try
        {
            await _wv.CoreWebView2.ExecuteScriptAsync($"window.__host && window.__host({json})");
        }
        catch { }
    }

    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref Margins margins);
    [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref CompositionData data);
    [StructLayout(LayoutKind.Sequential)] struct Margins { public int Left, Right, Top, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct AccentPolicy { public int State, Flags, GradientColor, Animation; }
    [StructLayout(LayoutKind.Sequential)] struct CompositionData { public int Attribute; public IntPtr Data; public int Size; }
    const int WM_NCLBUTTONDOWN = 0xA1;
    const int HT_CAPTION = 2;
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    const int DWMWCP_ROUND = 2;

    void StartDrag()
    {
        if (!_settingsSurface) return; // Main menu is auto-placed; it cannot be dragged over the widget.
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
    }

    void ApplyRoundedWindow()
    {
        try
        {
            // Windows acrylic. WebView stays transparent; CSS supplies the tint.
            // This blurs windows but does not refract their edges.
            int dark = 1;
            DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int));
            // One native rounded edge, no Windows accent-colour border competing
            // with a differently rounded CSS frame.
            int noBorder = unchecked((int)0xFFFFFFFE);
            DwmSetWindowAttribute(Handle, 34, ref noBorder, sizeof(int));
            var margins = new Margins { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(Handle, ref margins);
            // System acrylic adds its own almost-opaque tint, then CSS would tint
            // twice. Accent acrylic uses only 1/255 native tint; CSS supplies the
            // approved .54 neutral glass. State3 (legacy blur) is a black no-op on
            // newer Windows 11 even when the API returns success.
            int none = 1;
            DwmSetWindowAttribute(Handle, 38, ref none, sizeof(int));
            bool blurred = false;
            var policy = new AccentPolicy { State = 4, Flags = 2, GradientColor = 0x011c1516 };
            var memory = Marshal.AllocHGlobal(Marshal.SizeOf<AccentPolicy>());
            try
            {
                Marshal.StructureToPtr(policy, memory, false);
                var data = new CompositionData { Attribute = 19, Data = memory, Size = Marshal.SizeOf<AccentPolicy>() };
                blurred = SetWindowCompositionAttribute(Handle, ref data) != 0;
            }
            finally { Marshal.FreeHGlobal(memory); }
            if (!blurred)
            {
                int acrylic = 3;
                DwmSetWindowAttribute(Handle, 38, ref acrylic, sizeof(int));
            }
        }
        catch { /* Older Windows keeps the readable CSS dark-material fallback. */ }
        if (Environment.OSVersion.Version.Build >= 22000)
        {
            int pref = DWMWCP_ROUND;
            try
            {
                if (DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref pref, sizeof(int)) == 0)
                    return;
            }
            catch { }
        }
        int diameter = LogicalToDeviceUnits(CornerRadius * 2);
        var hrgn = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, diameter, diameter);
        Region?.Dispose();
        Region = Region.FromHrgn(hrgn);
        DeleteObject(hrgn);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated) ApplyRoundedWindow();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowRealClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _controller.StateChanged -= PushStateToUi;
            _controller.SettingsChanged -= PushStateToUi;
            _controller.ProfileApplied -= OnProfileApplied;
            _wv.Dispose();
            _wallpaperTimer.Dispose();
            _monitorTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
