using System;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: System.Runtime.Versioning.SupportedOSPlatform("windows")]

namespace RyzenTempGlass;

static class Program
{
    [STAThread]
    static void Main()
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

        ApplicationConfiguration.Initialize();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        using var form = new GlassWindow();
        Application.Run(form);
    }

    static bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }
}

sealed class GlassWindow : Form
{
    static readonly string AppRoot = Path.Combine(@"D:\App\RyzenAdj");
    static readonly string ClassicRoot = Path.Combine(AppRoot, "Ryzen Control Classic");
    static readonly string PowerShell = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        @"WindowsPowerShell\v1.0\powershell.exe");

    WebView2 _wv = null!;
    string? _activeProfile;
    bool _busy;
    bool _ready;
    const int CornerRadius = 22;

    public GlassWindow()
    {
        Text = "Ryzen Temp";
        ClientSize = new System.Drawing.Size(476, 396);
        MinimumSize = MaximumSize = Size;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = System.Drawing.Color.FromArgb(14, 14, 17);
        MaximizeBox = false;
        ShowInTaskbar = true;

        // Load icon from existing CPU.ico if present
        var icoPath = Path.Combine(ClassicRoot, "CPU.ico");
        if (File.Exists(icoPath))
        {
            try { Icon = new System.Drawing.Icon(icoPath); }
            catch { }
        }

        _wv = new WebView2 { Dock = DockStyle.Fill };
        Controls.Add(_wv);

        Load += async (_, _) =>
        {
            ApplyRoundedWindow();
            await InitWebViewAsync();
            RestoreActiveProfile();
        };
    }

    // ── region: WebView2 init ──────────────────────────────────────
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
        _wv.DefaultBackgroundColor = System.Drawing.Color.FromArgb(14, 14, 17);

        _wv.CoreWebView2.WebMessageReceived += OnWebMessage;
        _wv.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;

        var loaded = new TaskCompletionSource<bool>();
        _wv.CoreWebView2.NavigationCompleted += (_, e) =>
        {
            _ready = e.IsSuccess;
            if (!e.IsSuccess)
                Debug.WriteLine($"WebView2 navigation failed: {e.WebErrorStatus}");
            loaded.TrySetResult(e.IsSuccess);
        };

        // WebResourceRequested does not work for custom schemes (only http/https),
        // so serve the embedded page directly instead of via rtg://.
        var asm = Assembly.GetExecutingAssembly();
        using var stream = asm.GetManifestResourceStream("RyzenTempGlass.ui.index.html")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        _wv.CoreWebView2.NavigateToString(reader.ReadToEnd());

        await loaded.Task; // wait until the page (and window.__host) is live
    }

    // ── region: Web-to-host messages ──────────────────────────────
    void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string raw = e.TryGetWebMessageAsString();
        try
        {
            var node = JsonNode.Parse(raw);
            var cmd = node?["cmd"]?.GetValue<string>() ?? "";
            switch (cmd)
            {
                case "applyProfile":
                    var key = node!["key"]!.GetValue<string>();
                    _ = ApplyProfileAsync(key);
                    break;
                case "dragStart":
                    StartDrag();
                    break;
                case "close":
                    Close();
                    break;
                case "minimize":
                    WindowState = FormWindowState.Minimized;
                    break;

            }
        }
        catch { }
    }

    // ── region: Profile application ───────────────────────────────
    async Task ApplyProfileAsync(string key)
    {
        if (_busy || key is not ("0" or "1" or "2" or "3" or "R")) return;
        _busy = true;

        await SendAsync(new { type = "busy", key });

        string? resultJson = null;
        int exitCode = -1;

        try
        {
            var resultFile = Path.Combine(Path.GetTempPath(),
                $"RyzenTempGlass-{Guid.NewGuid():N}.json");

            var menuScript = Path.Combine(ClassicRoot, "Ryzen Temp Menu.ps1");
            var args = $"-NoLogo -NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass" +
                       $" -File \"{menuScript}\"" +
                       $" -ApplyProfile {key}" +
                       $" -ResultPath \"{resultFile}\"";

            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = PowerShell,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            proc.Start();
            await Task.Run(() => proc.WaitForExit(60_000));
            exitCode = proc.ExitCode;

            if (File.Exists(resultFile))
            {
                resultJson = await File.ReadAllTextAsync(resultFile, Encoding.UTF8);
                File.Delete(resultFile);
            }

            if (resultJson != null)
            {
                var result = JsonNode.Parse(resultJson);
                var status = result?["Status"]?.GetValue<string>() ?? "ERROR";
                var detail = result?["Detail"]?.GetValue<string>() ?? "";
                var brightnessWarn = result?["BrightnessWarning"]?.GetValue<bool>() ?? false;

                if (status is "ACTIVE" or "RESTORED")
                {
                    _activeProfile = status == "RESTORED" ? null : key;
                    await SendAsync(new { type = "result", status, detail, key, brightnessWarn });
                }
                else
                {
                    await SendAsync(new { type = "result", status = "ERROR", detail, key = (string?)null, brightnessWarn = false });
                }
            }
            else
            {
                await SendAsync(new
                {
                    type = "result", status = "ERROR",
                    detail = "Нет ответа от скрипта (exitCode=" + exitCode + ")", key = (string?)null,
                    brightnessWarn = false
                });
            }
        }
        catch (Exception ex)
        {
            await SendAsync(new { type = "result", status = "ERROR", detail = ex.Message, key = (string?)null, brightnessWarn = false });
        }
        finally
        {
            _busy = false;
        }
    }

    // ── region: Restore active profile from log ───────────────────
    void RestoreActiveProfile()
    {
        // Read RyzenBattery.state.json and log to guess current mode
        try
        {
            var battState = Path.Combine(AppRoot, "RyzenBattery.state.json");
            if (File.Exists(battState))
            {
                // If battery plan exists and is active → profile 0
                var state = JsonNode.Parse(File.ReadAllText(battState));
                var bp = state?["BatteryPlan"]?.GetValue<string>();
                if (bp != null)
                {
                    var active = GetActivePowerPlan();
                    if (string.Equals(active, bp, StringComparison.OrdinalIgnoreCase))
                    {
                        _activeProfile = "0";
                        _ = SendAsync(new { type = "restoreProfile", key = "0" });
                        return;
                    }
                }
            }

            var log = Path.Combine(ClassicRoot, "Ryzen Last Result.log");
            if (!File.Exists(log)) return;
            var lines = File.ReadAllLines(log);
            var active2 = GetActivePowerPlan() ?? "";
            foreach (var l in Enumerable.Reverse(lines))
            {
                var m = System.Text.RegularExpressions.Regex.Match(l,
                    @"^Profile key=([123]); scheme=([0-9a-fA-F\-]+)$");
                if (m.Success && string.Equals(m.Groups[2].Value, active2, StringComparison.OrdinalIgnoreCase))
                {
                    _activeProfile = m.Groups[1].Value;
                    _ = SendAsync(new { type = "restoreProfile", key = _activeProfile });
                    return;
                }
            }
        }
        catch { }
    }

    static string? GetActivePowerPlan()
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "powercfg.exe"),
                    Arguments = "/getactivescheme",
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true
                }
            };
            proc.Start();
            var out_ = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            var m = System.Text.RegularExpressions.Regex.Match(out_,
                @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
            return m.Success ? m.Value : null;
        }
        catch { return null; }
    }

    // ── region: Send message to JS ─────────────────────────────────
    async Task SendAsync(object payload)
    {
        if (!IsHandleCreated || !_ready) return;
        var json = JsonSerializer.Serialize(payload);
        try
        {
            await _wv.CoreWebView2.ExecuteScriptAsync($"window.__host && window.__host({json})");
        }
        catch { /* page navigating/not ready — ignore */ }
    }

    // ── region: Borderless drag & rounded window ──────────────────
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, int w, int l);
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
        // Windows 11: DWM draws smooth antialiased corners plus the system shadow.
        if (Environment.OSVersion.Version.Build >= 22000)
        {
            var preference = DWMWCP_ROUND;
            try
            {
                if (DwmSetWindowAttribute(Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref preference, sizeof(int)) == 0)
                    return;
            }
            catch { }
        }
        // Fallback for Windows 10: clip the window region.
        var hrgn = CreateRoundRectRgn(0, 0, Width + 1, Height + 1, CornerRadius, CornerRadius);
        Region?.Dispose();
        Region = System.Drawing.Region.FromHrgn(hrgn);
        DeleteObject(hrgn);
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (IsHandleCreated) ApplyRoundedWindow();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_busy) { e.Cancel = true; return; }
        base.OnFormClosing(e);
    }
}
