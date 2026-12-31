using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace RyzenTempGlass;

// Explicit CI switches only. The normal preview never launches a fixture or RyzenAdj.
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
            Start-Sleep -Milliseconds 400
            $status = if ($ApplyProfile -eq 'R') { 'RESTORED' } else { 'ACTIVE' }
            @{Status=$status;Detail='CI fixture only';BrightnessWarning=$false} | ConvertTo-Json | Set-Content -LiteralPath $ResultPath -Encoding UTF8
            """);
        var area = Screen.PrimaryScreen!.WorkingArea;
        return new AppSettings
        {
            StoragePath = Path.Combine(output, "fixture-settings.json"),
            RyzenAdjPath = root, WidgetEnabled = true,
            WidgetX = area.Left + 80, WidgetY = area.Top + area.Height / 2 + 12
        };
    }

    internal static async void Run(string output, GlassWindow menu, GlassWindow settings,
        DesktopWidgetForm widget, TrayManager tray, RyzenController controller, Action exit)
    {
        var checks = new List<string>();
        void Check(bool condition, string message)
        {
            checks.Add((condition ? "PASS " : "FAIL ") + message);
            File.WriteAllLines(Path.Combine(output, "smoke-checks.txt"), checks);
            if (!condition) throw new InvalidOperationException(message);
        }
        async Task Wait(Func<bool> condition, string message)
        {
            var sw = Stopwatch.StartNew();
            while (!condition() && sw.Elapsed < TimeSpan.FromSeconds(35)) await Task.Delay(100);
            Check(condition(), message);
        }
        async Task Ui(GlassWindow w, string script) { await w.ExecuteUiAsync(script); await Task.Delay(300); }
        async Task Click(GlassWindow w, string id) => await Ui(w, $"document.getElementById({JsonSerializer.Serialize(id)}).click()");
        void Shot(string name, Rectangle bounds) => Screenshot(Path.Combine(output, name + ".png"), bounds);
        async Task CheckRestoreHover(string style)
        {
            var center = JsonSerializer.Deserialize<int[]>(await menu.ExecuteUiAsync(
                "(() => {const r=document.querySelector('#restore').getBoundingClientRect(); return [Math.round(r.x+r.width/2),Math.round(r.y+r.height/2)]})()"))!;
            var point = menu.PointToScreen(new Point(menu.LogicalToDeviceUnits(center[0]), menu.LogicalToDeviceUnits(center[1])));
            SetCursorPos(point.X, point.Y);
            await Task.Delay(300);
            Check(await menu.ExecuteUiAsync("""
                (() => {
                  const row=document.querySelector('#restore'), group=row.parentElement;
                  return row.matches(':hover') && row.getBoundingClientRect().bottom===group.getBoundingClientRect().bottom &&
                    getComputedStyle(row).borderBottomLeftRadius===getComputedStyle(group).borderBottomLeftRadius &&
                    getComputedStyle(group).overflow==='hidden';
                })()
                """) == "true", "Restore highlight follows rounded group: " + style);
            Shot("rc5-hover-" + style, menu.Bounds);
            SetCursorPos(0, 0);
            await Task.Delay(200);
        }
        var screen = Screen.PrimaryScreen!.Bounds;
        try
        {
            await Wait(() => menu.IsUiReady, "Published exe main menu WebView2 initialized");
            menu.ShowAndActivate();
            await Wait(() => widget.Visible, "Desktop widget attached");
            // Deterministic fixture: exercise pause explicitly below, not runner CPU contention.
            controller.UpdateSettings(s => s.PauseWidgetUnderLoad = false);
            controller.UpdateSettings(s => {
                var area = Screen.PrimaryScreen!.WorkingArea;
                s.WidgetX = area.Right - 324 - 12; s.WidgetY = area.Bottom - 60 - 30;
            });
            menu.ShowAndActivate(); await Task.Delay(300);
            Check(!menu.Bounds.IntersectsWith(new Rectangle(widget.DesktopScreenPosition, widget.Size)), "Main menu avoids bottom-right widget");
            Shot("rc3-menu-desktop", screen);
            // Restore the normal fixture location for the existing native drag checks.
            controller.UpdateSettings(s => { s.WidgetX = Screen.PrimaryScreen!.WorkingArea.Left + 80; s.WidgetY = Screen.PrimaryScreen!.WorkingArea.Top + Screen.PrimaryScreen!.WorkingArea.Height / 2 + 12; });
            Check(DesktopHost.GetParent(widget.Handle) == DesktopHost.Find(), "Widget remains a real desktop child");
            foreach (string key in new[] { "2", "0", "1", "3" })
            {
                await Click(menu, "mode-" + key);
                if (controller.IsBusy) Shot("after-pending-widget-" + key, new Rectangle(widget.DesktopScreenPosition, widget.Size));
                await Wait(() => !controller.IsBusy && controller.ActiveProfile == key, $"Main menu {key} → PowerShell fixture → state");
                Shot("after-mode-" + key, menu.Bounds);
                Shot("after-mode-widget-" + key, new Rectangle(widget.DesktopScreenPosition, widget.Size));
            }
            await Click(menu, "restore");
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == null, "R restore through main menu");
            await Click(menu, "mode-2");
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == "2", "Balance selected for review");
            Shot("after-main-menu", menu.Bounds);
            await CheckRestoreHover("glass");
            Shot("after-three-surfaces-desktop", screen);
            await Click(menu, "nav-settings");
            await Wait(() => settings.Visible && (settings.IsUiReady || settings.InitializationError != null), "Main menu opens separate settings window");
            Check(settings.InitializationError == null, "Settings initialized: " + settings.InitializationError);
            Shot("after-settings", settings.Bounds);
            await Click(settings, "style-trigger");
            Check(await settings.ExecuteUiAsync("!document.getElementById('style-options').hidden") == "true", "Custom glass style picker opens");
            Shot("after-style-picker", settings.Bounds);
            await Click(settings, "style-option-4");
            Check(controller.Settings.WidgetStyle == "frost", "Custom picker selects and saves frosted glass");
            await Click(settings, "sw-pause");
            Check(controller.Settings.PauseWidgetUnderLoad, "Load pause setting saved through UI");
            await Click(settings, "sw-pause");
            foreach (var style in new[] { "wallpaper-glass", "clear-glass", "revera-glass", "frost", "black", "black-tint", "buttons", "windows11" })
            {
                await Ui(settings, $"document.getElementById('widget-style').value='{style}';document.getElementById('widget-style').dispatchEvent(new Event('change'))");
                Check(controller.Settings.WidgetStyle == style, "Style saved through settings: " + style);
                Check(AppSettings.Load(controller.Settings.StoragePath).WidgetStyle == style, "Style persisted: " + style);
                bool fixedColour = style is "black" or "clear-glass" or "revera-glass" or "windows11";
                Check(await settings.ExecuteUiAsync("Array.from(document.querySelectorAll('.swatch,#custom-color')).every(el=>el.disabled===" +
                    JsonSerializer.Serialize(fixedColour) + ")") == "true", "Palette availability matches material: " + style);
                Shot("after-settings-" + style, settings.Bounds);
                if (style == "windows11")
                {
                    Check(await settings.ExecuteUiAsync("document.body.classList.contains('windows11')") == "true", "Windows 11 settings theme selected");
                    await Click(settings, "nav-home");
                    await Task.Delay(350);
                    Check(await menu.ExecuteUiAsync("document.body.classList.contains('windows11')") == "true", "Windows 11 main menu theme synchronized");
                    Shot("rc4-windows11-menu", menu.Bounds);
                    await CheckRestoreHover("windows11");
                    Shot("rc4-windows11-desktop", screen);
                    await Click(menu, "nav-settings");
                    await Task.Delay(350);
                    await Click(settings, "style-trigger");
                    Shot("rc4-windows11-picker", settings.Bounds);
                    await Click(settings, "style-trigger");
                }
            }
            await Ui(settings, "document.getElementById('widget-style').value='wallpaper-glass';document.getElementById('widget-style').dispatchEvent(new Event('change'))");
            Check(await settings.ExecuteUiAsync("!document.body.classList.contains('windows11')") == "true", "Glass settings restored after Windows 11");
            await Click(settings, "sw-smart");
            Check(!controller.Settings.SmartTransparency, "Manual transparency enabled through UI");
            await Ui(settings, "document.getElementById('opacity').value=62;document.getElementById('opacity').dispatchEvent(new Event('change'))");
            Check(controller.Settings.WidgetOpacity == 38, "Transparency slider maps to backing opacity");
            await Click(settings, "sw-label");
            Check(!controller.Settings.WidgetLabel, "Label can be hidden");
            Check(widget.Width == 216, "Unlabelled capsule width 216");
            await Click(settings, "sw-label");
            await Click(settings, "sw-locked");
            Check(controller.Settings.WidgetLocked, "Position lock saved");
            await Click(settings, "sw-locked");
            await Click(settings, "scale-120");
            Check(widget.Width == (int)Math.Round(324 * 1.2f), "Large capsule scaled");
            await Click(settings, "scale-100");
            await Ui(settings, "document.getElementById('widget-corner').value='top-right';document.getElementById('widget-corner').dispatchEvent(new Event('change'))");
            var pinArea = Screen.FromPoint(widget.DesktopScreenPosition).WorkingArea;
            Check(widget.DesktopScreenPosition == new Point(pinArea.Right - widget.Width, pinArea.Top), "Settings pins exactly top-right");
            menu.ShowAndActivate();
            Check(!menu.Bounds.IntersectsWith(new Rectangle(widget.DesktopScreenPosition, widget.Size)), "Main menu avoids pinned top-right widget");
            Shot("rc3-pinned-menu-desktop", screen);
            settings.Hide(); menu.Hide(); MinimizeAllApps(); await Task.Delay(300);
            var pinnedPoint = widget.DesktopScreenPosition;
            SetCursorPos(pinnedPoint.X + 270, pinnedPoint.Y + 30);
            mouse_event(2, 0, 0, 0, UIntPtr.Zero); await Task.Delay(100);
            SetCursorPos(pinnedPoint.X + 240, pinnedPoint.Y + 50); await Task.Delay(100);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero); await Task.Delay(100);
            Check(widget.DesktopScreenPosition == pinnedPoint, "Pinned widget cannot be dragged away from exact corner");
            settings.ShowAndActivate();
            await Click(settings, "scale-120");
            Check(widget.DesktopScreenPosition.X == pinArea.Right - widget.Width, "Pinned corner follows actual scaled width");
            await Click(settings, "scale-100");
            await Ui(settings, "document.getElementById('widget-corner').value='free';document.getElementById('widget-corner').dispatchEvent(new Event('change'))");
            Check(controller.Settings.WidgetCorner == "free", "Free placement remains available");
            await Click(settings, "sw-widget-settings");
            Check(!widget.Visible && !controller.Settings.WidgetEnabled, "Widget toggle hides desktop child");
            await Click(settings, "sw-widget-settings");
            Check(widget.Visible, "Widget toggle reattaches desktop child");
            await Click(settings, "tint-neutral");
            Check(controller.Settings.MenuTint == "neutral", "Neutral menu tone saved");
            await Click(settings, "tint-wallpaper");
            await Click(settings, "click-left");
            Check(!controller.Settings.RightClickMenu, "Left-only tray setting saved");
            await Click(settings, "click-both");
            await Ui(settings, "document.getElementById('custom-color').value='#327a68';document.getElementById('custom-color').dispatchEvent(new Event('change'))");
            Check(!controller.Settings.WallpaperColor && controller.Settings.CustomColor == "#327a68", "Custom color saved without wallpaper override");
            var original = controller.Settings.RyzenAdjPath;
            string missingPath = JsonSerializer.Serialize(Path.Combine(output, "missing"));
            await Ui(settings, $$"""
                (() => {
                  selectTab('connection');
                  const field=document.getElementById('inp-path');
                  field.focus();field.value={{missingPath}};field.dispatchEvent(new Event('input'));
                  document.getElementById('save-path').focus();
                })()
                """);
            await Task.Delay(5500); // Cover the 5-second state refresh in the actual WebView.
            Check(await settings.ExecuteUiAsync($"document.getElementById('inp-path').value==={missingPath}") == "true",
                "Unsaved RyzenAdj path survives focus change and a timer tick");
            Shot("rc5-path-draft", settings.Bounds);
            await Click(settings, "save-path");
            Check(controller.Settings.RyzenAdjPath == Path.Combine(output, "missing"), "Save received the typed path");
            Check(!controller.Settings.ScriptExists(), "Invalid engine path detected");
            menu.ShowAndActivate();
            await Click(menu, "connect-main");
            Check(await settings.ExecuteUiAsync("document.getElementById('settings-scroll').scrollTop>0") == "true", "Connect link opens connection section in settings");
            menu.ShowAndActivate();
            var activeBeforeMissingScript = controller.ActiveProfile;
            await Click(menu, "mode-1");
            Check(controller.LastMessageIsError && controller.ActiveProfile == activeBeforeMissingScript, "Missing script cannot change active profile");
            Check(await menu.ExecuteUiAsync("""
                !document.getElementById('toast').hidden &&
                ['nav-settings','exit-main','connect-main','restore','mode-1','toast-close'].every(id=>{
                  const el=document.getElementById(id),r=el.getBoundingClientRect();
                  return r.top>=0 && r.bottom<=innerHeight && el.contains(document.elementFromPoint(r.x+r.width/2,r.y+r.height/2));
                })
                """) == "true", "Error leaves settings, exit, connection, modes, restore and close accessible");
            Shot("after-error", menu.Bounds);
            await Ui(settings, $"document.getElementById('inp-path').value={JsonSerializer.Serialize(original)};document.getElementById('save-path').click()");
            Check(controller.Settings.ScriptExists(), "Engine fixture path restored");
            await Click(menu, "mode-3");
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == "3", "Retry after fixing path reaches fixture");
            await Task.Delay(300);
            Check(await menu.ExecuteUiAsync("document.getElementById('toast').hidden") == "true",
                "No stale error after successful retry");
            Shot("rc5-retry", menu.Bounds);
            controller.UpdateSettings(s => { s.WidgetStyle = "wallpaper-glass"; s.WidgetOpacity = 62; s.SmartTransparency = true; s.WallpaperColor = true; });
            settings.ShowAndActivate();
            await Ui(settings, "document.getElementById('toast').hidden=true;document.getElementById('settings-scroll').scrollTop=0");
            Shot("after-settings-final", settings.Bounds);
            settings.Hide(); menu.Hide();
            MinimizeAllApps();
            await Task.Delay(500);
            var position = widget.DesktopScreenPosition;
            var point = new Point(position.X + 134, position.Y + 30);
            Check(widget.LastPresentError == 0, $"Native layered present error={widget.LastPresentError}");
            Shot("diagnostic-desktop-widget", new Rectangle(position, widget.Size));
            using (var pixels = new Bitmap(Path.Combine(output, "diagnostic-desktop-widget.png")))
            {
                int bright = 0;
                for (int y = 4; y < pixels.Height - 4; y++)
                    for (int x = 4; x < pixels.Width - 4; x++)
                    {
                        var c = pixels.GetPixel(x, y);
                        if (c.R > 170 && c.G > 170 && c.B > 170) bright++;
                    }
                Check(bright > 50, "Widget visible pixels composited on actual desktop: " + bright);
            }
            Check(WindowFromPoint(point) == widget.Handle, "Widget receives desktop mouse input");
            ClickMouse(position.X + 82, position.Y + 30);
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == "1", "Native Quiet circle applies fixture");
            ClickMouse(position.X + 134, position.Y + 30);
            await Wait(() => !controller.IsBusy && controller.ActiveProfile == "2", "Native Balance circle applies fixture");
            var clickProfile = controller.ActiveProfile;
            ClickMouse(position.X + 270, position.Y + 30);
            ClickMouse(position.X + 270, position.Y + 30); // Double left click on label.
            SetCursorPos(position.X + 270, position.Y + 30);
            mouse_event(8, 0, 0, 0, UIntPtr.Zero); mouse_event(16, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(250);
            Check(!menu.Visible && !settings.Visible && controller.Settings.WidgetEnabled &&
                controller.ActiveProfile == clickProfile && Application.OpenForms.Count == 3 &&
                WindowFromPoint(new Point(position.X + 280, position.Y + 45)) == widget.Handle,
                "Left/double-left/right widget label clicks open no menu and cannot hide or exit");
            Shot("rc3-widget-clicks", screen);
            SetCursorPos(position.X + 268, position.Y + 30);
            var dragBounds = new Rectangle(position.X - 10, position.Y - 10, widget.Width + 44, widget.Height + 40);
            Shot("after-drag-000", dragBounds);
            mouse_event(2, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(100);
            for (int frame = 1; frame <= 16; frame++)
            {
                SetCursorPos(position.X + 268 + (int)Math.Round(24 * frame / 16d),
                    position.Y + 30 + (int)Math.Round(20 * frame / 16d));
                await Task.Delay(100);
                Shot("after-drag-" + frame.ToString("000"), dragBounds);
            }
            int heldPresents = widget.PresentCount;
            await Task.Delay(2400); // Cross a maintenance tick with the mouse still held.
            Check(widget.PresentCount == heldPresents, "Held drag never swaps the wallpaper surface on a timer");
            Shot("after-drag-held", dragBounds);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(300);
            Shot("after-drag-dropped", dragBounds);
            Check(widget.DesktopScreenPosition == new Point(position.X + 24, position.Y + 20), "Capsule label drag moves widget");
            Check(controller.Settings.WidgetX == widget.DesktopScreenPosition.X && controller.Settings.WidgetY == widget.DesktopScreenPosition.Y, "Drag coordinates persisted");
            Check(widget.LastPresentError == 0, "No native present errors after drag");
            // Drop with only the first 40 pixels on the desktop. Clamp on release,
            // not during movement, so crossing monitors remains possible.
            var savedDrop = widget.DesktopScreenPosition;
            var work = Screen.PrimaryScreen!.WorkingArea;
            SetCursorPos(savedDrop.X + 30, savedDrop.Y + 30);
            mouse_event(2, 0, 0, 0, UIntPtr.Zero); await Task.Delay(120);
            SetCursorPos(work.Right - 10, savedDrop.Y + 30); await Task.Delay(220);
            mouse_event(4, 0, 0, 0, UIntPtr.Zero); await Task.Delay(300);
            var dropSettings = AppSettings.Load(controller.Settings.StoragePath);
            Check(widget.DesktopScreenPosition == new Point(work.Right - widget.Width, savedDrop.Y) &&
                dropSettings.WidgetX == widget.DesktopScreenPosition.X && dropSettings.WidgetY == savedDrop.Y,
                "Right-edge drag returns the entire capsule and persists the corrected position");
            Shot("rc5-edge-drop", screen);
            controller.UpdateSettings(s => { s.WidgetX = savedDrop.X; s.WidgetY = savedDrop.Y; });
            var beforePauseProfile = controller.ActiveProfile;
            widget.SetResourcePause(true);
            Check(!widget.Visible && controller.Settings.WidgetEnabled, "Resource pause hides visuals without disabling saved widget");
            Check(controller.ActiveProfile == beforePauseProfile, "Resource pause never changes CPU profile");
            widget.SetResourcePause(false);
            Check(widget.Visible, "Resource resume shows enabled widget");
            using (var fullscreen = new Form { FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.Manual, Bounds = screen, ShowInTaskbar = false,
                BackColor = Color.FromArgb(28, 27, 33) })
            {
                fullscreen.Show(); fullscreen.Activate();
                await Task.Delay(200);
                Check(DesktopLoadMonitor.IsFullscreen, "Real borderless foreground window detected as fullscreen");
                controller.UpdateSettings(s => s.PauseWidgetUnderLoad = true);
                await Wait(() => widget.ResourcePaused && !widget.Visible, "Fullscreen automatically pauses widget");
                Check(controller.ActiveProfile == beforePauseProfile, "Automatic fullscreen pause preserves CPU profile");
                controller.UpdateSettings(s => s.PauseWidgetUnderLoad = false);
                Check(widget.Visible && !widget.ResourcePaused, "Opting out resumes widget immediately");
            }
            position = widget.DesktopScreenPosition;
            point = new Point(position.X + 134, position.Y + 30);
            SetCursorPos(0, 0);
            foreach (var style in new[] { "wallpaper-glass", "clear-glass", "revera-glass", "frost", "black", "black-tint", "buttons", "windows11" })
            {
                controller.UpdateSettings(s => s.WidgetStyle = style);
                await Task.Delay(350);
                Shot("after-widget-" + style, new Rectangle(position, widget.Size));
            }
            controller.UpdateSettings(s => s.WidgetStyle = "wallpaper-glass");
            await Task.Delay(300);
            Shot("after-desktop", screen);
            using (var specimen = new Form { Text = "Иконка C · 16 / 24 / 32", ClientSize = new Size(360, 120),
                BackColor = Color.FromArgb(36, 35, 41), StartPosition = FormStartPosition.CenterScreen,
                FormBorderStyle = FormBorderStyle.FixedToolWindow })
            {
                specimen.Paint += (_, e) => {
                    using var ink = new SolidBrush(Color.White);
                    using var font = new Font("Segoe UI", 11, FontStyle.Regular, GraphicsUnit.Pixel);
                    int x = 35;
                    foreach (int size in new[] { 16, 24, 32 })
                    {
                        using var icon = IconHelper.LoadAppIcon(size: new Size(size, size));
                        e.Graphics.DrawIconUnstretched(icon, new Rectangle(x, 24, size, size));
                        e.Graphics.DrawString(size + " × " + size, font, ink, x, 70);
                        x += 110;
                    }
                };
                specimen.Show(); await Task.Delay(350);
                Shot("rc4-icon-native-sizes", specimen.Bounds);
                specimen.Close();
            }
            for (int i = 0; i < 4; i++)
            {
                tray.ShowForCapture(new Point(screen.Right - 335, screen.Bottom - 430));
                await Task.Delay(150);
                if (i == 0) Shot("after-tray-quick-menu", screen);
                tray.ApplyForCapture(i.ToString());
                await Wait(() => !controller.IsBusy && controller.ActiveProfile == i.ToString(), "Tray quick mode " + i + " → fixture");
                tray.CloseForCapture();
            }
            // No periodic GDI drawing/optics work while the desktop is unchanged.
            await Task.Delay(2200);
            int presents = widget.PresentCount;
            await Task.Delay(4200);
            Check(widget.PresentCount == presents, "Idle widget performs zero periodic layered repaints");
            using (var cover = new Form { Text = "Проверка слоя", StartPosition = FormStartPosition.Manual,
                Location = new Point(position.X + 100, position.Y - 10), Size = new Size(380, 170), BackColor = Color.FromArgb(46, 62, 84) })
            {
                cover.Show(); cover.Activate(); await Task.Delay(400);
                Check(WindowFromPoint(point) != widget.Handle, "Ordinary app covers desktop widget");
                Shot("after-widget-under-app", screen);
                Key(0x5B, false); Key(0x44, false); Key(0x44, true); Key(0x5B, true);
                await Task.Delay(2500);
                Check(widget.Visible && WindowFromPoint(point) == widget.Handle, "Win+D keeps desktop capsule visible and clickable");
                Shot("after-win-d", screen);
            }
            File.WriteAllText(Path.Combine(output, "capture-success.txt"), "v4 Windows GUI smoke passed; PowerShell fixture only.");
        }
        catch (Exception ex)
        {
            File.WriteAllText(Path.Combine(output, "capture-failure.txt"), ex.ToString());
            try { Shot("failure-desktop", screen); } catch { }
        }
        finally { exit(); }
    }

    internal static async void RunPreview(string output, GlassWindow menu, GlassWindow settings,
        DesktopWidgetForm widget, RyzenController controller, Action exit)
    {
        Directory.CreateDirectory(output);
        try
        {
            var timer = Stopwatch.StartNew();
            while (!menu.IsUiReady && timer.Elapsed < TimeSpan.FromSeconds(40)) await Task.Delay(100);
            if (!menu.IsUiReady || !controller.PreviewOnly) throw new InvalidOperationException("Preview not ready/safe");
            controller.UpdateSettings(s => s.PauseWidgetUnderLoad = false); // Deterministic CI screenshots, not a game.
            foreach (var key in new[] { "0", "1", "2", "3", "R" })
            {
                var r = await controller.ApplyProfileAsync(key);
                if (r.Success || r.Status != "PREVIEW" || controller.ActiveProfile != null)
                    throw new InvalidOperationException("Preview hardware guard failed: " + key);
            }
            await menu.ExecuteUiAsync("document.getElementById('toast').hidden=true");
            Screenshot(Path.Combine(output, "preview-main.png"), menu.Bounds);
            await menu.ExecuteUiAsync("document.getElementById('nav-settings').click()");
            while (!settings.IsUiReady && timer.Elapsed < TimeSpan.FromSeconds(60)) await Task.Delay(100);
            if (!settings.IsUiReady) throw new InvalidOperationException("Preview settings unavailable");
            await Task.Delay(400);
            Screenshot(Path.Combine(output, "preview-settings.png"), settings.Bounds);
            menu.Hide(); settings.Hide();
            MinimizeAllApps(); await Task.Delay(400);
            Screenshot(Path.Combine(output, "preview-widget.png"), new Rectangle(widget.DesktopScreenPosition, widget.Size));
            File.WriteAllText(Path.Combine(output, "preview-success.txt"),
                "PASS Preview name/flag: no UAC; all five controller commands blocked; no powercfg; separate preview-settings.json; actual screen captures.");
        }
        catch (Exception ex) { File.WriteAllText(Path.Combine(output, "preview-failure.txt"), ex.ToString()); }
        finally { exit(); }
    }

    static void ClickMouse(int x, int y)
    {
        SetCursorPos(x, y); mouse_event(2, 0, 0, 0, UIntPtr.Zero); mouse_event(4, 0, 0, 0, UIntPtr.Zero);
    }
    internal static void Screenshot(string file, Rectangle bounds)
    {
        using var image = new Bitmap(bounds.Width, bounds.Height);
        using var g = Graphics.FromImage(image);
        var source = GetDC(IntPtr.Zero); var target = g.GetHdc();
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
