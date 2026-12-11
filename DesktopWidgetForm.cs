using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace RyzenTempGlass;

sealed class DesktopWidgetForm : Form
{
    readonly RyzenController _controller;
    internal event Action? DesktopBoundsChanged;
    readonly Timer _timer;
    Point _screenPosition, _mouseDown, _dragOrigin;
    int _hover = -1, _pressed = -1;
    bool _dragging;
    readonly WidgetResourcePolicy _resourcePolicy = new();
    readonly DesktopLoadMonitor _loadMonitor = new();
    bool _resourcePaused, _wasDesktop;
    int _wallpaperGeneration = -1;
    internal int PresentCount { get; private set; }
    internal bool ResourcePaused => _resourcePaused;
    const int WidgetWidth = 324, WidgetHeight = 60;
    float ScaleFactor => _controller.Settings.WidgetScale switch { 80 => .8f, 120 => 1.2f, _ => 1f };

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AllowRealClose { get; set; }
    internal int LastPresentError { get; private set; }
    internal int InitialPresentError { get; private set; }
    internal string? RenderDiagnosticPath;

    public DesktopWidgetForm(RyzenController controller)
    {
        _controller = controller;
        Text = "Ryzen Temp — Виджет рабочего стола";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ApplySize();
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        _screenPosition = controller.Settings.GetSafeWidgetLocation(Size);
        _controller.StateChanged += RefreshGlass;
        _controller.SettingsChanged += SyncSettings;
        _timer = new Timer { Interval = 2000 };
        _timer.Tick += (_, _) =>
        {
            if (_dragging) return; // Never swap the wallpaper crop beneath a held pointer.
            SetResourcePause(_resourcePolicy.Update(_loadMonitor.ReadCpuPercent(),
                DesktopLoadMonitor.IsFullscreen, controller.Settings.PauseWidgetUnderLoad));
            if (_resourcePaused) return;
            if (!controller.Settings.WidgetEnabled) return;
            if (!Visible) Show();
            else if (!DesktopHost.Attach(Handle)) Hide();
            // Re-resolve pinned positions after taskbar/resolution/monitor changes.
            var safe = controller.Settings.GetSafeWidgetLocation(Size);
            if (safe != _screenPosition) { SetDesktopPosition(safe); RefreshGlass(); }
            bool desktop = DesktopLoadMonitor.IsDesktopForeground;
            int generation = WallpaperGlass.Generation;
            if (generation != _wallpaperGeneration || (desktop && !_wasDesktop)) RefreshGlass();
            _wasDesktop = desktop;
        };
        _timer.Start();
    }

    protected override void WndProc(ref Message m)
    {
        // DefWindowProc forwards WM_CONTEXTMENU from child windows to Explorer.
        // Consume it too: removing our own menu alone opens the desktop menu instead.
        if (m.Msg == 0x007B) { m.Result = IntPtr.Zero; return; }
        base.WndProc(ref m);
    }

    protected override bool ShowWithoutActivation => true;
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00080000 | 0x00000080 | 0x08000000; // LAYERED | TOOLWINDOW | NOACTIVATE
            return cp;
        }
    }

    protected override void SetVisibleCore(bool value)
    {
        if (value)
        {
            _ = Handle;
            if (!DesktopHost.Attach(Handle)) { base.SetVisibleCore(false); return; }
            SetDesktopPosition(_screenPosition);
        }
        base.SetVisibleCore(value);
        if (value) RefreshGlass();
    }

    internal Point DesktopScreenPosition => _screenPosition;
    internal void SetResourcePause(bool paused)
    {
        if (_resourcePaused == paused) return;
        _resourcePaused = paused;
        if (paused) Hide();
        else if (_controller.Settings.WidgetEnabled) Show();
    }

    void SetDesktopPosition(Point screen)
    {
        bool moved = _screenPosition != screen;
        _screenPosition = screen;
        var client = screen;
        var parent = DesktopHost.GetParent(Handle);
        if (parent != IntPtr.Zero) DesktopHost.ScreenToClient(parent, ref client);
        // NOREDRAW preserves the layered surface while moving; WinForms must not erase it.
        DesktopHost.SetWindowPos(Handle, IntPtr.Zero, client.X, client.Y, Width, Height, 0x0010 | 0x0008);
        if (moved) DesktopBoundsChanged?.Invoke();
    }

    public void SyncPositionFromSettings() => SetDesktopPosition(_controller.Settings.GetSafeWidgetLocation(Size));

    void ApplySize()
    {
        ClientSize = new Size((int)Math.Round((_controller.Settings.WidgetLabel ? WidgetWidth : 216) * ScaleFactor),
            (int)Math.Round(WidgetHeight * ScaleFactor));
    }

    void SyncSettings()
    {
        if (IsDisposed) return;
        ApplySize();
        SyncPositionFromSettings();
        DesktopBoundsChanged?.Invoke();
        if (!_controller.Settings.PauseWidgetUnderLoad) SetResourcePause(false);
        if (_controller.Settings.WidgetEnabled && !_resourcePaused)
        {
            if (!Visible) Show();
        }
        else Hide();
        RefreshGlass();
    }

    internal RectangleF ButtonRect(int i) => new((8 + i * 52) * ScaleFactor, 8 * ScaleFactor, 44 * ScaleFactor, 44 * ScaleFactor);
    int HitButton(Point point)
    {
        for (int i = 0; i < 4; i++)
        {
            var r = ButtonRect(i);
            float dx = point.X - r.X - r.Width / 2, dy = point.Y - r.Y - r.Height / 2;
            if (dx * dx + dy * dy <= r.Width * r.Width / 4) return i;
        }
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Capture = true;
        _mouseDown = MousePosition; _dragOrigin = _screenPosition;
        _pressed = HitButton(e.Location); _dragging = false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left && Capture && !_controller.Settings.WidgetLocked && _controller.Settings.WidgetCorner == "free")
        {
            var delta = new Size(MousePosition.X - _mouseDown.X, MousePosition.Y - _mouseDown.Y);
            if (!_dragging && (Math.Abs(delta.Width) > 5 || Math.Abs(delta.Height) > 5))
            {
                _dragging = true;
                // A stable translucent material during drag, not a stale photograph
                // hopping to a new crop every 500ms. Restore the lens once on release.
                RefreshGlass();
            }
            if (_dragging) SetDesktopPosition(_dragOrigin + delta);
        }
        else
        {
            int hover = HitButton(e.Location);
            if (_hover != hover) { _hover = hover; RefreshGlass(); }
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
        if (e.Button != MouseButtons.Left) return;
        bool dragged = _dragging;
        _dragging = false;
        if (dragged)
        {
            // Clamp after dragging so unplugged displays cannot strand the widget.
            _controller.UpdateSettings(s => { s.WidgetX = _screenPosition.X; s.WidgetY = _screenPosition.Y; });
            SyncPositionFromSettings();
        }
        else if (_pressed >= 0 && _pressed == HitButton(e.Location) && !_controller.IsBusy)
            _ = _controller.ApplyProfileAsync(RyzenController.Profiles[_pressed].Key);
        _pressed = -1; _dragging = false;
        RefreshGlass();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; RefreshGlass(); }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _dragging)
            BeginInvoke(new Action(() =>
            {
                if (!_dragging || IsDisposed) return;
                _dragging = false; _pressed = -1;
                _controller.UpdateSettings(s => { s.WidgetX = _screenPosition.X; s.WidgetY = _screenPosition.Y; });
                RefreshGlass();
            }));
    }

    void RefreshGlass()
    {
        if (!IsHandleCreated || !Visible || IsDisposed || _resourcePaused) return;
        using var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var s = _controller.Settings;
            string style = s.WidgetStyle;
            if (style is not ("wallpaper-glass" or "clear-glass" or "frost" or "black" or "black-tint" or "buttons" or "windows11"))
                style = "wallpaper-glass";
            Color tint;
            try { tint = ColorTranslator.FromHtml(s.CustomColor); }
            catch (Exception e) when (e is ArgumentException or FormatException) { tint = Color.FromArgb(152, 46, 216); }
            if (_dragging)
            {
                using var path = Rounded(new RectangleF(0, 0, Width, Height), 30 * ScaleFactor);
                using var fill = new SolidBrush(Color.FromArgb(185, 22, 21, 28));
                if (style != "buttons") g.FillPath(fill, path);
            }
            else
            {
                using var backing = WallpaperGlass.RenderRegion(new Rectangle(_screenPosition, Size),
                    30 * ScaleFactor, style, s.SmartTransparency, tint, s.WallpaperColor, s.WidgetOpacity);
                g.DrawImageUnscaled(backing, 0, 0);
                _wallpaperGeneration = WallpaperGlass.Generation;
            }
            g.ScaleTransform(ScaleFactor, ScaleFactor);
            float logicalWidth = Width / ScaleFactor;
            bool fluent = style == "windows11";
            bool black = style is "black" or "black-tint";
            if (style != "buttons")
            {
                using var path = Rounded(new RectangleF(.7f, .7f, logicalWidth - 1.4f, 58.6f), 29.3f);
                if (fluent)
                {
                    using var border = new Pen(Color.FromArgb(110, 83, 81, 92), .7f);
                    g.DrawPath(border, path);
                }
                else DrawRim(g, path, new RectangleF(0, 0, logicalWidth, 60), black ? .35f : 1);
                if (!black && !fluent)
                {
                    using var sheen = new LinearGradientBrush(new RectangleF(0, 0, logicalWidth, 60),
                        Color.FromArgb(36, Color.White), Color.Transparent, 90);
                    g.FillPath(sheen, path);
                }
            }
            for (int i = 0; i < 4; i++)
            {
                var p = RyzenController.Profiles[i];
                var r = new RectangleF(8 + i * 52, 8, 44, 44);
                bool selected = _controller.ActiveProfile == p.Key;
                using var circle = new GraphicsPath();
                circle.AddEllipse(r);
                using var cardFill = new LinearGradientBrush(r,
                    selected ? Color.FromArgb(250, 255, 255, 255) : Color.FromArgb(_hover == i ? 65 : black ? 36 : 18, Color.White),
                    selected ? Color.FromArgb(232, 236, 234, 244) : Color.FromArgb(_hover == i ? 35 : 10, Color.White), 90);
                if (fluent)
                {
                    using var fill = new SolidBrush(selected ? Color.FromArgb(194, 184, 222) : Color.FromArgb(_hover == i ? 88 : 69, _hover == i ? 83 : 65, _hover == i ? 102 : 78));
                    g.FillPath(fill, circle);
                    using var border = new Pen(Color.FromArgb(101, 95, 116), .6f);
                    g.DrawPath(border, circle);
                }
                else g.FillPath(cardFill, circle);
                if (!fluent) DrawRim(g, circle, r, selected ? .7f : black ? .2f : .55f);
                if (!selected && !fluent)
                {
                    var shadow = g.Save();
                    g.TranslateTransform(0, 1);
                    DrawGlyph(g, i, r, Color.FromArgb(110, Color.Black));
                    g.Restore(shadow);
                }
                if (fluent && i != 2)
                {
                    using var candidate = new Font("Segoe Fluent Icons", 22, FontStyle.Regular, GraphicsUnit.Pixel);
                    using var icons = candidate.Name == "Segoe Fluent Icons" ? (Font)candidate.Clone() : new Font("Segoe MDL2 Assets", 22, FontStyle.Regular, GraphicsUnit.Pixel);
                    using var ink = new SolidBrush(selected ? Color.FromArgb(39, 35, 46) : Color.FromArgb(245, 245, 247));
                    using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                    // Installed Windows font only; no font files redistributed.
                    g.DrawString(new[] { "\uE859", "\uE708", "\uE793", "\uE945" }[i], icons, ink, r, centered);
                }
                else DrawGlyph(g, i, r, selected ? (fluent ? Color.FromArgb(39, 35, 46) : Color.FromArgb(23, 22, 28)) : Color.FromArgb(250, Color.White));
                if (_controller.IsBusy && _controller.BusyKey == p.Key)
                {
                    using var pen = new Pen(selected ? Color.FromArgb(90, 23, 22, 28) : Color.FromArgb(190, Color.White), 1.5f);
                    // Deliberately stationary: no 2fps spinner and no continuous repaint.
                    g.DrawEllipse(pen, r.X + 3, r.Y + 3, 38, 38);
                }
            }
            if (s.WidgetLabel)
            {
                var active = RyzenController.FindProfile(_controller.ActiveProfile);
                string? key = _controller.IsBusy ? _controller.BusyKey : active?.Key;
                string status = WidgetModeLabel(key);
                using var title = new Font(fluent ? "Segoe UI Variable Text" : "Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel);
                using var small = new Font(fluent ? "Segoe UI Variable Text" : "Segoe UI", fluent ? 12 : 13, FontStyle.Bold, GraphicsUnit.Pixel);
                using var text = new SolidBrush(Color.FromArgb(240, Color.White));
                using var muted = new SolidBrush(Color.FromArgb(210, Color.White));
                using var shadow = new SolidBrush(Color.FromArgb(140, Color.Black));
                using var format = new StringFormat { Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap };
                var label = new RectangleF(218, 12, logicalWidth - 224, 23);
                g.DrawString(status, title, shadow, new RectangleF(label.X, label.Y + 1, label.Width, label.Height), format);
                g.DrawString(status, title, text, label, format);
                g.DrawString(_controller.IsBusy ? "Применяем" : "Ryzen Temp", small, muted, new RectangleF(218, 33, logicalWidth - 224, 20), format);
            }
        }
        if (RenderDiagnosticPath != null) bitmap.Save(RenderDiagnosticPath, ImageFormat.Png);
        Present(bitmap);
    }

    internal static string WidgetModeLabel(string? key) => key switch
    {
        "0" => "Автономия", "1" => "Тихий", "2" => "Баланс", "3" => "Мощность", "R" => "Возврат", _ => "Режим"
    };

    // All pixels are owned by UpdateLayeredWindow, never by a WinForms erase/paint.
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    static void DrawRim(Graphics g, GraphicsPath path, RectangleF bounds, float opacity)
    {
        using var rim = new LinearGradientBrush(bounds, Color.White, Color.White, 140);
        rim.InterpolationColors = new ColorBlend
        {
            Positions = [0, .28f, .52f, .78f, 1],
            Colors = new[] { .85f, .18f, .03f, .12f, .55f }.Select(a => Color.FromArgb((int)(255 * a * opacity), Color.White)).ToArray()
        };
        using var pen = new Pen(rim, 1.2f);
        g.DrawPath(pen, path);
    }

    // Geometry follows the approved 20×20 SVG glyphs, not font/emoji substitutes.
    static void DrawGlyph(Graphics g, int index, RectangleF button, Color color)
    {
        var state = g.Save();
        float width = index == 0 ? 23 : 19, height = index == 0 ? 14 : 19;
        g.TranslateTransform(button.X + (44 - width) / 2, button.Y + (44 - height) / 2);
        g.ScaleTransform(width / (index == 0 ? 28 : 20), height / (index == 0 ? 16 : 20));
        using var pen = new Pen(color, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(color);
        if (index == 0)
        {
            using var battery = Rounded(new RectangleF(1, 1.5f, 22, 13), 3.6f);
            using var outline = new Pen(Color.FromArgb((int)(color.A * .55), color), 1.6f);
            using var terminal = new SolidBrush(Color.FromArgb((int)(color.A * .55), color));
            g.DrawPath(outline, battery);
            using var charge = Rounded(new RectangleF(3.4f, 3.9f, 17.2f, 8.2f), 1.8f);
            g.FillPath(fill, charge);
            using var end = new GraphicsPath();
            end.AddBezier(25, 5.6f, 27.4f, 6.2f, 27.4f, 9.8f, 25, 10.4f);
            end.CloseFigure();
            g.FillPath(terminal, end);
        }
        else if (index == 1)
        {
            using var moon = new GraphicsPath();
            moon.AddBezier(16.8f, 12.5f, 12, 14.5f, 6, 8.5f, 8, 3.2f);
            moon.AddBezier(8, 3.2f, 1, 5, 1.5f, 15.2f, 8, 17);
            moon.AddBezier(8, 17, 12, 18.2f, 15.5f, 16, 16.8f, 12.5f);
            g.FillPath(fill, moon);
        }
        else if (index == 2)
        {
            g.DrawEllipse(pen, 2.4f, 2.4f, 15.2f, 15.2f);
            g.FillPie(fill, 2.4f, 2.4f, 15.2f, 15.2f, 90, 180);
        }
        else
        {
            PointF[] bolt = [new(11.8f, 1.4f), new(10.6f, 7.8f), new(15.5f, 7.8f),
                new(7.7f, 18.6f), new(8.9f, 12.2f), new(4, 12.2f)];
            g.FillPolygon(fill, bolt);
        }
        g.Restore(state);
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath(); float d = radius * 2;
        p.AddArc(r.Left, r.Top, d, d, 180, 90); p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }

    void Present(Bitmap bitmap)
    {
        PresentCount++;
        var screen = GetDC(IntPtr.Zero); var dc = CreateCompatibleDC(screen);
        var hb = bitmap.GetHbitmap(Color.FromArgb(0)); var old = SelectObject(dc, hb);
        try
        {
            var size = new Size(bitmap.Width, bitmap.Height); var source = Point.Empty;
            var blend = new Blend { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
            bool ok = UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, dc, ref source, 0, ref blend, 2);
            if (!ok)
            {
                InitialPresentError = Marshal.GetLastWin32Error();
                // WinForms can initialize a layered Form with SetLayeredWindowAttributes.
                // MSDN: ULW cannot be used again until WS_EX_LAYERED is cleared and reset.
                var ex = GetWindowLongPtr(Handle, -20).ToInt64();
                SetWindowLongPtr(Handle, -20, new IntPtr(ex & ~0x80000L));
                SetWindowLongPtr(Handle, -20, new IntPtr(ex | 0x80000L));
                ok = UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, dc, ref source, 0, ref blend, 2);
            }
            LastPresentError = ok ? 0 : Marshal.GetLastWin32Error();
        }
        finally { SelectObject(dc, old); DeleteObject(hb); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDC, IntPtr dst, ref Size size, IntPtr srcDC, ref Point src, int key, ref Blend blend, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowRealClose && e.CloseReason == CloseReason.UserClosing)
        { e.Cancel = true; _controller.UpdateSettings(s => s.WidgetEnabled = false); return; }
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing) { _controller.StateChanged -= RefreshGlass; _controller.SettingsChanged -= SyncSettings; _timer.Dispose(); }
        base.Dispose(disposing);
    }
}
