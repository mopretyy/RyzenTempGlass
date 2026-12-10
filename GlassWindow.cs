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
    const int CornerRadius = 18;

    readonly RyzenController _controller;
    readonly Action _resetWidgetPos;
    readonly Action _exitApp;
    readonly WebView2 _wv;
    bool _ready;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AllowRealClose { get; set; }

    public GlassWindow(RyzenController controller, Action resetWidgetPos, Action exitApp)
    {
        _controller = controller;
        _resetWidgetPos = resetWidgetPos;
        _exitApp = exitApp;

        Text = "Ryzen Temp";
        FormBorderStyle = FormBorderStyle.None;
        ClientSize = new Size(780, 650);
        MinimumSize = MaximumSize = Size;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(16, 23, 35);
        MaximizeBox = false;
        ShowInTaskbar = true;

        Icon = IconHelper.LoadAppIcon(_controller.Settings.ResolvePaths().ClassicRoot);

        _wv = new WebView2 { Dock = DockStyle.Fill };
        Controls.Add(_wv);

        _controller.StateChanged += PushStateToUi;
        _controller.SettingsChanged += PushStateToUi;
        _controller.ProfileApplied += OnProfileApplied;

        Load += async (_, _) =>
        {
            ApplyRoundedWindow();
            try
            {
                await InitWebViewAsync();
                PushStateToUi();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    this,
                    $"Не удалось запустить WebView2 (проверьте наличие Microsoft Edge WebView2 Runtime):\n\n{ex.Message}",
                    "Ryzen Temp — Ошибка WebView2",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        };
    }

    public void ShowAndActivate()
    {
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
        var udf = Path.Combine(Path.GetTempPath(), "RyzenTempGlass_WebView2");
        var env = await CoreWebView2Environment.CreateAsync(null, udf);
        await _wv.EnsureCoreWebView2Async(env);

        _wv.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
        _wv.CoreWebView2.Settings.AreDevToolsEnabled = false;
        _wv.CoreWebView2.Settings.IsStatusBarEnabled = false;
        _wv.CoreWebView2.Settings.IsZoomControlEnabled = false;
        _wv.CoreWebView2.Settings.IsPinchZoomEnabled = false;
        _wv.CoreWebView2.Settings.IsSwipeNavigationEnabled = false;
        _wv.DefaultBackgroundColor = Color.FromArgb(16, 23, 35);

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
                        s.NormalizeAppearance();
                    });
                    break;
                case "setRyzenAdjPath":
                    var path = node?["path"]?.GetValue<string>() ?? "";
                    if (!string.IsNullOrWhiteSpace(path))
                    {
                        _controller.UpdateSettings(s => s.RyzenAdjPath = path.Trim(), refreshProfile: true);
                        _ = SendAsync(new { type = "toast", detail = _controller.Settings.ScriptExists()
                            ? "Путь сохранён. Скрипт найден." : "Путь сохранён, но скрипт не найден. Проверь папку.", bad = !_controller.Settings.ScriptExists() });
                    }
                    break;
                case "browseFolder":
                    PickRyzenAdjFolder();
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

    void PickRyzenAdjFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Выберите папку RyzenAdj (где находится Ryzen Control Classic)",
            InitialDirectory = Directory.Exists(_controller.Settings.RyzenAdjPath)
                ? _controller.Settings.RyzenAdjPath
                : @"D:\",
            UseDescriptionForTitle = true
        };

        if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.SelectedPath))
        {
            _controller.UpdateSettings(s => s.RyzenAdjPath = dlg.SelectedPath, refreshProfile: true);
            _ = SendAsync(new
            {
                type = "folderPicked",
                path = _controller.Settings.RyzenAdjPath,
                scriptExists = _controller.Settings.ScriptExists()
            });
        }
    }

    void OnProfileApplied(ApplyResult result)
    {
        if (!result.Success)
        {
            _ = SendAsync(new { type = "toast", detail = result.Detail, bad = true });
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
            widgetEnabled = _controller.Settings.WidgetEnabled,
            widgetOpacity = _controller.Settings.WidgetOpacity,
            widgetMaterial = _controller.Settings.WidgetMaterial,
            ryzenAdjPath = _controller.Settings.RyzenAdjPath,
            scriptExists = _controller.Settings.ScriptExists()
        });
    }

    internal bool IsUiReady => _ready;
    internal Task<string> ExecuteUiAsync(string script) => _wv.CoreWebView2.ExecuteScriptAsync(script);
    internal async void OpenAppearance()
    {
        if (_ready) await ExecuteUiAsync("navigate('settings');selectTab('appearance')");
    }

    async Task SendAsync(object payload)
    {
        if (!IsHandleCreated || !_ready || IsDisposed) return;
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
    const int WM_NCLBUTTONDOWN = 0xA1;
    const int HT_CAPTION = 2;
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    const int DWMWCP_ROUND = 2;

    void StartDrag()
    {
        ReleaseCapture();
        SendMessage(Handle, WM_NCLBUTTONDOWN, HT_CAPTION, 0);
    }

    void ApplyRoundedWindow()
    {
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
        var hrgn = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, CornerRadius, CornerRadius);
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
        }
        base.Dispose(disposing);
    }
}
