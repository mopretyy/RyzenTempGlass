using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using Timer = System.Windows.Forms.Timer;

namespace RyzenTempGlass;

sealed class DesktopWidgetForm : Form
{
    readonly RyzenController _controller;
    readonly Action _openMainWindow;
    readonly ContextMenuStrip _menu;
    readonly Timer _timer;
    Point _screenPosition, _mouseDown, _dragOrigin;
    int _hover = -1, _pressed = -1;
    bool _dragging;
    float _angle;
    const int WidgetWidth = 432, WidgetHeight = 112;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AllowRealClose { get; set; }
    internal int LastPresentError { get; private set; }
    internal int InitialPresentError { get; private set; }
    internal string? RenderDiagnosticPath;

    public DesktopWidgetForm(RyzenController controller, Action openMainWindow, Action exitApp)
    {
        _controller = controller;
        _openMainWindow = openMainWindow;
        Text = "Ryzen Temp — Виджет рабочего стола";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ClientSize = new Size(WidgetWidth, WidgetHeight);
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        _screenPosition = controller.Settings.GetSafeWidgetLocation(Size);
        _menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(), ShowImageMargin = false,
            Font = new Font("Segoe UI", 10), Padding = new Padding(6)
        };
        _menu.Items.Add("Настроить внешний вид…", null, (_, _) => _openMainWindow());
        _menu.Items.Add("Вернуть прежний план", null, (_, _) => _ = _controller.ApplyProfileAsync("R"));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Скрыть виджет", null, (_, _) => _controller.UpdateSettings(s => s.WidgetEnabled = false));
        _menu.Items.Add("Выход", null, (_, _) => exitApp());
        _controller.StateChanged += RefreshGlass;
        _controller.SettingsChanged += SyncSettings;
        _timer = new Timer { Interval = 500 };
        _timer.Tick += (_, _) =>
        {
            if (!controller.Settings.WidgetEnabled) return;
            if (!Visible) Show();
            else if (!DesktopHost.Attach(Handle)) Hide();
            if (controller.IsBusy) _angle += 45;
            // Explorer can invalidate a layered child when the desktop is revealed.
            // Re-present the small backing bitmap, even while no profile changes.
            RefreshGlass();
        };
        _timer.Start();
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
    internal void ShowMenuForCapture(Point position) => _menu.Show(position);

    void SetDesktopPosition(Point screen)
    {
        _screenPosition = screen;
        var client = screen;
        var parent = DesktopHost.GetParent(Handle);
        if (parent != IntPtr.Zero) DesktopHost.ScreenToClient(parent, ref client);
        DesktopHost.SetWindowPos(Handle, IntPtr.Zero, client.X, client.Y, Width, Height, 0x0010);
    }

    public void SyncPositionFromSettings() => SetDesktopPosition(_controller.Settings.GetSafeWidgetLocation(Size));

    void SyncSettings()
    {
        if (IsDisposed) return;
        if (_controller.Settings.WidgetEnabled)
        {
            if (!Visible) Show();
        }
        else Hide();
        RefreshGlass();
    }

    Rectangle ButtonRect(int i) => new(15 + i * 102, 52, 96, 43);
    int HitButton(Point point)
    {
        for (int i = 0; i < 4; i++) if (ButtonRect(i).Contains(point)) return i;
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
        if (e.Button == MouseButtons.Left)
        {
            var delta = new Size(MousePosition.X - _mouseDown.X, MousePosition.Y - _mouseDown.Y);
            if (Math.Abs(delta.Width) > 5 || Math.Abs(delta.Height) > 5) _dragging = true;
            if (_dragging) SetDesktopPosition(_dragOrigin + delta);
        }
        else { _hover = HitButton(e.Location); RefreshGlass(); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
        if (e.Button == MouseButtons.Right) { _menu.Show(MousePosition); return; }
        if (e.Button != MouseButtons.Left) return;
        if (_dragging)
        {
            // Clamp after dragging so unplugged displays cannot strand the widget.
            _controller.UpdateSettings(s => { s.WidgetX = _screenPosition.X; s.WidgetY = _screenPosition.Y; });
            SyncPositionFromSettings();
        }
        else if (_pressed >= 0 && _pressed == HitButton(e.Location) && !_controller.IsBusy)
            _ = _controller.ApplyProfileAsync(RyzenController.Profiles[_pressed].Key);
        else if (e.Location.X > Width - 36 && e.Location.Y < 43) _openMainWindow();
        _pressed = -1; _dragging = false;
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); _hover = -1; RefreshGlass(); }

    void RefreshGlass()
    {
        if (!IsHandleCreated || !Visible || IsDisposed) return;
        using var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var s = _controller.Settings;
            int alpha = (int)(255 * s.WidgetOpacity / 100.0);
            Color tint = s.WidgetMaterial switch
            {
                "frost" => Color.FromArgb(70, 89, 117),
                "smoke" => Color.FromArgb(17, 25, 41),
                _ => Color.FromArgb(36, 55, 79)
            };
            using var path = Rounded(new RectangleF(2, 2, Width - 5, Height - 5), 23);
            using var fill = new LinearGradientBrush(new Rectangle(0, 0, Width, Height),
                Color.FromArgb(Math.Min(240, alpha + 32), tint), Color.FromArgb(alpha, 14, 24, 43), 65);
            g.FillPath(fill, path);
            // The specular rim is independent of background opacity.
            using var rim = new LinearGradientBrush(new Rectangle(0, 0, Width, Height),
                Color.FromArgb(185, 220, 238, 255), Color.FromArgb(45, 145, 173, 210), 90);
            using var rimPen = new Pen(rim, 1.2f);
            g.DrawPath(rimPen, path);
            using var highlight = new Pen(Color.FromArgb(s.WidgetMaterial == "crystal" ? 80 : 35, 255, 255, 255));
            g.DrawLine(highlight, 25, 5, Width - 30, 5);
            using var titleFont = new Font("Segoe UI", 9, FontStyle.Bold);
            using var smallFont = new Font("Segoe UI", 8);
            using var white = new SolidBrush(Color.FromArgb(244, 248, 255));
            using var muted = new SolidBrush(Color.FromArgb(203, 218, 237));
            g.DrawString("⠿", titleFont, muted, 13, 16);
            g.DrawString("Ryzen Temp", titleFont, white, 32, 16);
            var active = RyzenController.FindProfile(_controller.ActiveProfile);
            string status = _controller.IsBusy ? "Переключаем…" : active == null ? "Режим не определён" : $"{active.Name} · {active.Note}";
            g.DrawString(status, smallFont, muted, 174, 18);
            g.DrawString("⋯", titleFont, white, Width - 31, 13);
            for (int i = 0; i < 4; i++)
            {
                var p = RyzenController.Profiles[i]; var r = ButtonRect(i);
                bool selected = _controller.ActiveProfile == p.Key;
                using var card = Rounded(r, 10);
                using var cardFill = new SolidBrush(selected ? Color.FromArgb(65, p.Accent) :
                    Color.FromArgb(_hover == i ? 90 : 45, 9, 18, 34));
                using var cardPen = new Pen(selected ? Color.FromArgb(205, p.Accent) : Color.FromArgb(48, 220, 235, 255));
                g.FillPath(cardFill, card); g.DrawPath(cardPen, card);
                using var accent = new SolidBrush(p.Accent);
                g.FillEllipse(accent, r.X + 9, r.Y + 10, 4, 4);
                g.DrawString(p.Note, smallFont, selected ? accent : muted, r.X + 20, r.Y + 4);
                using var buttonFont = new Font("Segoe UI", 8.1f, selected ? FontStyle.Bold : FontStyle.Regular);
                g.DrawString(p.Name, buttonFont, white, new RectangleF(r.X + 3, r.Y + 23, r.Width - 6, 18),
                    new StringFormat { Alignment = StringAlignment.Center });
                if (_controller.IsBusy && _controller.BusyKey == p.Key)
                {
                    using var pen = new Pen(p.Accent, 2);
                    g.DrawArc(pen, r.Right - 18, r.Y + 6, 9, 9, _angle, 240);
                }
            }
        }
        if (RenderDiagnosticPath != null) bitmap.Save(RenderDiagnosticPath, ImageFormat.Png);
        Present(bitmap);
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
        if (disposing) { _controller.StateChanged -= RefreshGlass; _controller.SettingsChanged -= SyncSettings; _timer.Dispose(); _menu.Dispose(); }
        base.Dispose(disposing);
    }
}
