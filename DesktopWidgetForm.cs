using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace RyzenTempGlass;

sealed class DesktopWidgetForm : Form
{
    const int WidgetWidth = 384;
    const int WidgetHeight = 46;
    const int GripWidth = 20;
    const int ButtonGap = 5;
    const int RightPadding = 7;
    const int ButtonTop = 7;
    const int ButtonHeight = 32;
    const int CornerRadius = 14;
    const int WS_EX_TOOLWINDOW = 0x00000080;

    readonly RyzenController _controller;
    readonly Action _openMainWindow;
    readonly Action _exitApp;
    readonly Timer _spinTimer;
    readonly ContextMenuStrip _rightClickMenu;

    int _hoverIndex = -1;
    int _downButtonIndex = -1;
    bool _dragging;
    Point _mouseDownScreen;
    Point _mouseDownFormPos;
    float _spinAngle;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool AllowRealClose { get; set; }

    public DesktopWidgetForm(RyzenController controller, Action openMainWindow, Action exitApp)
    {
        _controller = controller;
        _openMainWindow = openMainWindow;
        _exitApp = exitApp;

        Text = "Ryzen Temp Виджет";
        ClientSize = new Size(WidgetWidth, WidgetHeight);
        MinimumSize = MaximumSize = ClientSize;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        DoubleBuffered = true;
        BackColor = Color.FromArgb(20, 20, 23);
        TopMost = _controller.Settings.WidgetTopMost;

        _spinTimer = new Timer { Interval = 45 };
        _spinTimer.Tick += (_, _) =>
        {
            _spinAngle = (_spinAngle + 22f) % 360f;
            Invalidate();
        };

        _rightClickMenu = BuildRightMenu();

        _controller.StateChanged += OnControllerStateChanged;
        _controller.SettingsChanged += OnControllerSettingsChanged;

        Load += (_, _) =>
        {
            Location = _controller.Settings.GetSafeWidgetLocation(Size);
            ApplyRoundedWindow();
        };
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= WS_EX_TOOLWINDOW;
            return cp;
        }
    }

    ContextMenuStrip BuildRightMenu()
    {
        var menu = new ContextMenuStrip { Renderer = new DarkMenuRenderer(), ShowImageMargin = false };
        menu.Items.Add("Открыть окно", null, (_, _) => _openMainWindow());
        menu.Items.Add("Скрыть виджет", null, (_, _) =>
            _controller.UpdateSettings(s => s.WidgetEnabled = false));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Выход", null, (_, _) => _exitApp());
        return menu;
    }

    public void SyncPositionFromSettings()
    {
        Location = _controller.Settings.GetSafeWidgetLocation(Size);
    }

    void OnControllerSettingsChanged()
    {
        if (IsDisposed) return;
        TopMost = _controller.Settings.WidgetTopMost;
        if (_controller.Settings.WidgetEnabled)
        {
            if (!Visible)
            {
                Location = _controller.Settings.GetSafeWidgetLocation(Size);
                Show();
                ApplyRoundedWindow();
            }
        }
        else
        {
            if (Visible) Hide();
        }
        Invalidate();
    }

    void OnControllerStateChanged()
    {
        if (IsDisposed) return;
        if (_controller.IsBusy)
        {
            if (!_spinTimer.Enabled) _spinTimer.Start();
        }
        else
        {
            if (_spinTimer.Enabled) _spinTimer.Stop();
        }
        Invalidate();
    }

    Rectangle GetButtonRect(int index)
    {
        int totalWidth = Width - GripWidth - RightPadding;
        int btnWidth = (totalWidth - ButtonGap * 3) / 4;
        int x = GripWidth + index * (btnWidth + ButtonGap);
        return new Rectangle(x, ButtonTop, btnWidth, ButtonHeight);
    }

    int HitTestButton(Point pt)
    {
        for (int i = 0; i < RyzenController.Profiles.Count; i++)
        {
            if (GetButtonRect(i).Contains(pt))
                return i;
        }
        return -1;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _mouseDownScreen = Control.MousePosition;
            _mouseDownFormPos = Location;
            _downButtonIndex = HitTestButton(e.Location);
            _dragging = false;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.Left)
        {
            var cur = Control.MousePosition;
            int dx = cur.X - _mouseDownScreen.X;
            int dy = cur.Y - _mouseDownScreen.Y;
            if (!_dragging && (Math.Abs(dx) > 5 || Math.Abs(dy) > 5))
                _dragging = true;

            if (_dragging)
                Location = new Point(_mouseDownFormPos.X + dx, _mouseDownFormPos.Y + dy);
            return;
        }

        int hover = HitTestButton(e.Location);
        if (hover != _hoverIndex)
        {
            _hoverIndex = hover;
            Invalidate();
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button == MouseButtons.Left)
        {
            if (_dragging)
            {
                _controller.UpdateSettings(s =>
                {
                    s.WidgetX = Location.X;
                    s.WidgetY = Location.Y;
                });
            }
            else if (_downButtonIndex >= 0 && !_controller.IsBusy)
            {
                var key = RyzenController.Profiles[_downButtonIndex].Key;
                _ = _controller.ApplyProfileAsync(key);
            }
            _dragging = false;
            _downButtonIndex = -1;
        }
        else if (e.Button == MouseButtons.Right)
        {
            _rightClickMenu.Show(this, e.Location);
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            Invalidate();
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

        // Outer border
        using (var borderPen = new Pen(Color.FromArgb(44, 44, 50), 1f))
        using (var outerPath = CreateRoundedRect(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 11f))
        {
            g.DrawPath(borderPen, outerPath);
        }

        // Subtle drag grip dots on the left
        using (var gripBrush = new SolidBrush(Color.FromArgb(72, 255, 255, 255)))
        {
            for (int row = 0; row < 3; row++)
            {
                for (int col = 0; col < 2; col++)
                {
                    g.FillEllipse(gripBrush, 7 + col * 5, 16 + row * 5, 2.5f, 2.5f);
                }
            }
        }

        using var font = new Font("Segoe UI", 8.8f, FontStyle.Bold, GraphicsUnit.Point);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };

        for (int i = 0; i < RyzenController.Profiles.Count; i++)
        {
            var profile = RyzenController.Profiles[i];
            var rect = GetButtonRect(i);
            bool isActive = _controller.ActiveProfile == profile.Key;
            bool isBusyThis = _controller.IsBusy && _controller.BusyKey == profile.Key;
            bool isHover = _hoverIndex == i && !_controller.IsBusy;

            Color fillColor = isActive
                ? Color.FromArgb(40, profile.Accent)
                : isHover
                    ? Color.FromArgb(38, 38, 44)
                    : Color.FromArgb(28, 28, 32);

            Color strokeColor = isActive
                ? Color.FromArgb(145, profile.Accent)
                : isHover
                    ? Color.FromArgb(66, 66, 74)
                    : Color.FromArgb(42, 42, 48);

            using (var path = CreateRoundedRect(rect, 8f))
            using (var fill = new SolidBrush(fillColor))
            using (var pen = new Pen(strokeColor, 1f))
            {
                g.FillPath(fill, path);
                g.DrawPath(pen, path);
            }

            if (isBusyThis)
            {
                var cx = rect.X + rect.Width / 2f;
                var cy = rect.Y + rect.Height / 2f;
                using var spinPen = new Pen(profile.Accent, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawArc(spinPen, cx - 6f, cy - 6f, 12f, 12f, _spinAngle, 260f);
                continue;
            }

            // Status dot + label
            var dotSize = 5.5f;
            var dotRect = new RectangleF(rect.X + 8f, rect.Y + (rect.Height - dotSize) / 2f, dotSize, dotSize);
            Color dotColor = isActive ? profile.Accent : Color.FromArgb(80, 80, 90);
            using (var dotBrush = new SolidBrush(dotColor))
                g.FillEllipse(dotBrush, dotRect);

            var textRect = new RectangleF(rect.X + 14f, rect.Y, rect.Width - 16f, rect.Height);
            Color textColor = _controller.IsBusy
                ? Color.FromArgb(100, 100, 110)
                : isActive
                    ? Color.FromArgb(246, 246, 248)
                    : Color.FromArgb(205, 205, 214);
            using var textBrush = new SolidBrush(textColor);
            g.DrawString(profile.Name, font, textBrush, textRect, sf);
        }
    }

    static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
    {
        float d = radius * 2f;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
    const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    const int DWMWCP_ROUND = 2;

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

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowRealClose && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            _controller.UpdateSettings(s => s.WidgetEnabled = false);
            return;
        }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _controller.StateChanged -= OnControllerStateChanged;
            _controller.SettingsChanged -= OnControllerSettingsChanged;
            _spinTimer.Dispose();
            _rightClickMenu.Dispose();
        }
        base.Dispose(disposing);
    }
}
