using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace RyzenTempGlass;

// Explicit --capture <dir> only. Exercises real controls and a fixture PowerShell,
// never RyzenAdj or the user's settings. No capture switch is used in ordinary startup.
internal static class WindowsCapture
{
    internal static AppSettings CreateSettings(string output)
    {
        Directory.CreateDirectory(output);
        var root = Path.Combine(output, "fixture");
        var classic = Path.Combine(root, "Ryzen Control Classic");
        Directory.CreateDirectory(classic);
        File.WriteAllText(Path.Combine(classic, "Ryzen Temp Menu.ps1"), """
            param([string]$ApplyProfile,[string]$ResultPath)
            Start-Sleep -Milliseconds 700
            $status = if ($ApplyProfile -eq 'R') { 'RESTORED' } else { 'ACTIVE' }
            @{Status=$status;Detail='CI fixture only';BrightnessWarning=$false} | ConvertTo-Json | Set-Content -LiteralPath $ResultPath -Encoding UTF8
            """);
        var area = Screen.PrimaryScreen!.WorkingArea;
        return new AppSettings
        {
            StoragePath = Path.Combine(output, "fixture-settings.json"),
            RyzenAdjPath = root, WidgetEnabled = true,
            WidgetX = area.Left + 32, WidgetY = area.Bottom - 150
        };
    }

    internal static async void Run(string output, GlassWindow window, DesktopWidgetForm widget,
        TrayManager tray, RyzenController controller, Action exit)
    {
        var checks = new List<string>();
        void Check(bool condition, string message)
        {
            checks.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Path.Combine(output, "smoke-checks.txt"), checks);
            if (!condition) throw new InvalidOperationException(message);
        }
        async Task Ui(string script) { await window.ExecuteUiAsync(script); await Task.Delay(250); }
        async Task Wait(Func<bool> condition, string message)
        {
            var sw = Stopwatch.StartNew();
            while (!condition() && sw.Elapsed < TimeSpan.FromSeconds(40)) await Task.Delay(100);
            Check(condition(), message);
        }
        void Shot(string name, Rectangle bounds) => Screenshot(Path.Combine(output, name + ".png"), bounds);
        var screen = Screen.PrimaryScreen!.Bounds;
        try
        {
            await Wait(() => window.IsUiReady, "WebView2 initialized from published single-file exe");
            window.Location = new Point(screen.Left + (screen.Width - window.Width) / 2, screen.Top + 15);
            window.ShowAndActivate();
            await Wait(() => widget.Visible, "Desktop widget attached");
            Check(DesktopHost.GetParent(widget.Handle) == DesktopHost.Find(), "Widget is a child of the icon desktop");
            widget.RenderDiagnosticPath = Path.Combine(output, "diagnostic-widget-render-source.png");
            checks.Add("Desktop host: " + DesktopHost.ClassName(DesktopHost.GetParent(widget.Handle)));
            foreach (string key in new[] { "2", "0", "1", "3" })
            {
                await Ui($"document.querySelector('.mode[data-k=\"{key}\"]').click()");
                await Wait(() => !controller.IsBusy && controller.ActiveProfile == key, $"Mode {key}: real UI → PowerShell fixture → state");
                await Task.Delay(350);
                Shot("after-mode-" + key, window.Bounds);
            }
            await Ui("document.getElementById('restore').click()");
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == null, "Restore through UI clears active profile");
            await Ui("document.querySelector('.mode[data-k=\"2\"]').click()");
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == "2", "Balance restored for review");

            await Ui("document.getElementById('nav-settings').click()");
            foreach (var material in new[] { "crystal", "frost", "smoke" })
            {
                await Ui($"document.querySelector('[data-glass=\"{material}\"]').click()");
                Check(controller.Settings.WidgetMaterial == material, material + " material saved through UI");
                Shot("after-appearance-" + material, window.Bounds);
            }
            await Ui("document.getElementById('opacity').value=38;document.getElementById('opacity').dispatchEvent(new Event('input'));document.getElementById('opacity').dispatchEvent(new Event('change'))");
            Check(controller.Settings.WidgetOpacity == 38, "Opacity saved through slider");
            Check(AppSettings.Load(controller.Settings.StoragePath).WidgetOpacity == 38, "Appearance persisted to isolated settings JSON");
            await Ui("document.getElementById('sw-widget').click()");
            Check(!widget.Visible && !controller.Settings.WidgetEnabled, "Widget disabled through appearance switch");
            await Ui("document.getElementById('sw-widget').click()");
            Check(widget.Visible, "Widget re-enabled through appearance switch");
            await Ui("document.querySelector('[data-glass=\"crystal\"]').click();document.getElementById('opacity').value=62;document.getElementById('opacity').dispatchEvent(new Event('change'));document.getElementById('tab-connection').click()");
            Shot("after-connection", window.Bounds);
            var original = controller.Settings.RyzenAdjPath;
            string missing = Path.Combine(output, "missing-engine");
            await Ui($"document.getElementById('inp-path').value={JsonSerializer.Serialize(missing)};document.querySelector('#connection-panel .primary').click()");
            Check(!controller.Settings.ScriptExists(), "Invalid engine path detected after save");
            await Ui("document.getElementById('nav-modes').click();document.querySelector('.mode[data-k=\"1\"]').click()");
            Check(controller.LastMessageIsError && controller.ActiveProfile == "2", "Missing script shows error without changing active profile");
            Shot("after-error", window.Bounds);
            await Ui($"document.getElementById('nav-settings').click();document.getElementById('tab-connection').click();document.getElementById('inp-path').value={JsonSerializer.Serialize(original)};document.querySelector('#connection-panel .primary').click()");
            Check(controller.Settings.ScriptExists(), "Valid engine path restored");
            await Ui("document.getElementById('toast').className='';document.getElementById('nav-modes').click()");

            tray.ShowForCapture(new Point(screen.Right - 345, screen.Top + 80));
            await Task.Delay(400);
            Shot("after-tray", screen);
            tray.CloseForCapture();
            window.Hide();
            MinimizeAllApps();
            await Task.Delay(500);
            var position = widget.DesktopScreenPosition;
            var point = new Point(position.X + 210, position.Y + 76);
            Shot("diagnostic-desktop-widget", new Rectangle(position, widget.Size));
            Check(widget.LastPresentError == 0, $"UpdateLayeredWindow succeeds; error={widget.LastPresentError}; initial={widget.InitialPresentError}");
            using (var pixels = new Bitmap(Path.Combine(output, "diagnostic-desktop-widget.png")))
            {
                int bright = 0;
                for (int y = 10; y < 95; y++)
                    for (int x = 55; x < 420; x++)
                    {
                        var c = pixels.GetPixel(x, y);
                        if (c.R > 170 && c.G > 170 && c.B > 170) bright++;
                    }
                Check(bright > 50, "Widget text is actually composited on dark desktop; bright pixels=" + bright);
            }
            Check(WindowFromPoint(point) == widget.Handle, "Widget receives desktop clicks above wallpaper/icons; hit=" + DesktopHost.ClassName(WindowFromPoint(point)));
            SetCursorPos(position.X + 160, position.Y + 76);
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == "1", "Native desktop-widget click applies Quiet through PowerShell fixture");
            SetCursorPos(position.X + 260, position.Y + 76);
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == "2", "Native desktop-widget click restores Balance");
            // Header drag is actual mouse input, not setting Location directly.
            SetCursorPos(position.X + 75, position.Y + 25);
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(100);
            SetCursorPos(position.X + 99, position.Y + 5);
            await Task.Delay(150);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(200);
            Check(widget.DesktopScreenPosition == new Point(position.X + 24, position.Y - 20), "Widget header drag moves on desktop");
            Check(controller.Settings.WidgetX == widget.DesktopScreenPosition.X && controller.Settings.WidgetY == widget.DesktopScreenPosition.Y, "Dragged widget position saved");
            position = widget.DesktopScreenPosition;
            point = new Point(position.X + 210, position.Y + 76);
            SetCursorPos(0, 0);
            Shot("after-widget-crystal", new Rectangle(position, widget.Size));
            Shot("after-desktop", screen);
            foreach (var material in new[] { "frost", "smoke" })
            {
                controller.UpdateSettings(s => s.WidgetMaterial = material);
                await Task.Delay(200);
                Shot("after-widget-" + material, new Rectangle(position, widget.Size));
            }
            controller.UpdateSettings(s => s.WidgetMaterial = "crystal");
            widget.ShowMenuForCapture(new Point(position.X + 30, position.Y - 170));
            await Task.Delay(300);
            Shot("after-widget-menu", screen);
            // Dismiss context menu before desktop-layer assertions.
            SendKeys.SendWait("{ESC}");
            using (var cover = new Form
            {
                Text = "Проверка: обычное окно выше виджета",
                StartPosition = FormStartPosition.Manual,
                Location = new Point(position.X + 160, position.Y - 30),
                Size = new Size(380, 170), BackColor = Color.FromArgb(46, 62, 84)
            })
            {
                cover.Controls.Add(new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = Color.White, Font = new Font("Segoe UI", 12),
                    Text = "Обычное окно перекрывает виджет.\nЭто проверка слоя рабочего стола." });
                cover.Show(); cover.Activate();
                await Task.Delay(400);
                Check(WindowFromPoint(point) != widget.Handle, "Ordinary app window covers desktop widget");
                Shot("after-widget-under-app", screen);
                Key(0x5B, false); Key(0x44, false); Key(0x44, true); Key(0x5B, true); // Win+D
                await Task.Delay(1200);
                Check(widget.Visible && WindowFromPoint(point) == widget.Handle, "Widget remains visible and clickable after Win+D");
                Shot("after-win-d", screen);
            }
            File.WriteAllLines(Path.Combine(output, "smoke-checks.txt"), checks.Append("PASS Capture completed; no real RyzenAdj/hardware changes performed."));
            File.WriteAllText(Path.Combine(output, "capture-success.txt"), "Windows GUI smoke passed.");
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "capture-failure.txt"), ex.ToString());
            try { Shot("failure-desktop", screen); } catch { }
        }
        finally { exit(); }
    }

    internal static void Screenshot(string file, Rectangle bounds)
    {
        using var image = new Bitmap(bounds.Width, bounds.Height);
        using var g = Graphics.FromImage(image);
        // Graphics.CopyFromScreen rejects combined enum values on .NET 10.
        // Native BitBlt accepts SRCCOPY|CAPTUREBLT and includes layered windows.
        var source = GetDC(IntPtr.Zero);
        var target = g.GetHdc();
        try
        {
            DwmFlush();
            if (!BitBlt(target, 0, 0, bounds.Width, bounds.Height, source, bounds.X, bounds.Y, 0x40CC0020))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        }
        finally { g.ReleaseHdc(target); ReleaseDC(IntPtr.Zero, source); }
        image.Save(file, ImageFormat.Png);
    }

    static void Key(byte key, bool up) => keybd_event(key, 0, up ? 2u : 0u, UIntPtr.Zero);
    static void MinimizeAllApps()
    {
        object shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application")!)!;
        try { shell.GetType().InvokeMember("MinimizeAll", System.Reflection.BindingFlags.InvokeMethod, null, shell, null); }
        finally { Marshal.FinalReleaseComObject(shell); }
        // Some hosted runner images open these startup warnings. They are not our UI.
        foreach (string title in new[] { "System Properties", "Performance Options" })
        {
            var dialog = FindWindow(null, title);
            if (dialog != IntPtr.Zero) PostMessage(dialog, 0x0010, IntPtr.Zero, IntPtr.Zero);
        }
    }
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string? cls, string title);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll", SetLastError = true)] static extern bool BitBlt(IntPtr dst, int x, int y, int width, int height, IntPtr src, int sx, int sy, uint operation);
    [DllImport("dwmapi.dll")] static extern int DwmFlush();
}
