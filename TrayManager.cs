using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RyzenTempGlass;

sealed class TrayManager : IDisposable
{
    readonly RyzenController _controller;
    readonly Action _openWindow;
    readonly Action _exitApp;
    readonly NotifyIcon _notifyIcon;
    readonly TrayGlassPopup _popup;
    readonly Icon _appIcon;

    public TrayManager(RyzenController controller, Action openWindow, Action exitApp)
    {
        _controller = controller;
        _openWindow = openWindow;
        _exitApp = exitApp;

        _appIcon = IconHelper.LoadAppIcon(_controller.Settings.ResolvePaths().ClassicRoot, SystemInformation.SmallIconSize);
        _popup = new TrayGlassPopup(controller, openWindow, exitApp);

        _notifyIcon = new NotifyIcon
        {
            Icon = _appIcon,
            Visible = true,
            Text = "Ryzen Control"
        };
        _notifyIcon.MouseUp += OnTrayMouseUp;

        _controller.StateChanged += Refresh;
        _controller.SettingsChanged += Refresh;
        _controller.ProfileApplied += OnProfileApplied;
        Refresh();
    }

    internal void ShowForCapture(Point point) => _popup.ShowAt(point, clampToScreen: false);
    internal void ApplyForCapture(string key) => _ = _controller.ApplyProfileAsync(key);
    internal void CloseForCapture() => _popup.Dismiss();

    void OnTrayMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _popup.Dismiss();
            _openWindow();
        }
        else if (e.Button == MouseButtons.Right && _controller.Settings.RightClickMenu)
        {
            if (_popup.Visible) _popup.Dismiss();
            else _popup.ShowAt(Cursor.Position, clampToScreen: true);
        }
    }

    void OnProfileApplied(ApplyResult result)
    {
        if (_controller.PreviewOnly) return;
        if (!result.Success)
        {
            _notifyIcon.ShowBalloonTip(3500, "Ryzen Control", result.Detail, ToolTipIcon.Error);
        }
    }

    public void Refresh()
    {
        var shownKey = _controller.IsBusy && _controller.BusyKey != null ? _controller.BusyKey : _controller.ActiveProfile;
        var active = RyzenController.FindProfile(shownKey);
        if (_controller.IsBusy)
            _notifyIcon.Text = active != null ? $"Ryzen Control — {active.Name}…" : "Ryzen Control — Переключение…";
        else if (active != null)
            _notifyIcon.Text = $"Ryzen Control — {active.Name}";
        else
            _notifyIcon.Text = "Ryzen Control — Не выбран";

        if (_popup.Visible) _popup.Redraw();
    }

    public void Dispose()
    {
        _controller.StateChanged -= Refresh;
        _controller.SettingsChanged -= Refresh;
        _controller.ProfileApplied -= OnProfileApplied;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _popup.AllowRealClose = true;
        _popup.Dispose();
        _appIcon.Dispose();
    }
}

/// <summary>
/// Custom layered Revera Liquid Glass tray menu: captures live pixels behind the popup,
/// refracts and blurs them through WallpaperGlass.RenderGlassPanel (with 4x MSAA corners,
/// 45-degree additive gleam, and soft ambient shadow), and draws all menu items on a 2x
/// supersampled overlay with symmetrical full-width pills (zero clipping, zero jaggies).
/// </summary>
sealed class TrayGlassPopup : Form
{
    readonly record struct MenuRow(string Id, string Label, ProfileDefinition? Profile, bool IsSeparator, int LogicalHeight);

    const int LogicalWidth = 248;
    const int LogicalPadX = 8;
    const int LogicalPadY = 8;
    const int LogicalShadowPad = 14;
    const int RowHeight = 34;
    const int OpenRowHeight = 36;
    const int SepHeight = 9;

    readonly RyzenController _controller;
    readonly Action _openWindow;
    readonly Action _exitApp;
    readonly List<MenuRow> _rows = [];
    readonly RectangleF[] _rowRects;
    readonly int _logicalPanelHeight;

    float _dpiScale = 1f;
    Bitmap? _glassBacking;
    int _hoverIndex = -1;
    int _pressedIndex = -1;
    int _focusedIndex = -1;

    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool AllowRealClose { get; set; }

    public TrayGlassPopup(RyzenController controller, Action openWindow, Action exitApp)
    {
        _controller = controller;
        _openWindow = openWindow;
        _exitApp = exitApp;

        foreach (var p in RyzenController.Profiles)
            _rows.Add(new MenuRow(p.Key, p.Name, p, false, RowHeight));
        _rows.Add(new MenuRow("sep1", "", null, true, SepHeight));
        _rows.Add(new MenuRow("restore", "Вернуть прежний план", null, false, RowHeight));
        _rows.Add(new MenuRow("widget", "Виджет", null, false, RowHeight));
        _rows.Add(new MenuRow("open", "Открыть меню", null, false, OpenRowHeight));
        _rows.Add(new MenuRow("sep2", "", null, true, SepHeight));
        _rows.Add(new MenuRow("exit", "Выход", null, false, RowHeight));

        _rowRects = new RectangleF[_rows.Count];
        float y = LogicalPadY;
        for (int i = 0; i < _rows.Count; i++)
        {
            _rowRects[i] = new RectangleF(LogicalPadX, y, LogicalWidth - 2 * LogicalPadX, _rows[i].LogicalHeight);
            y += _rows[i].LogicalHeight;
        }
        _logicalPanelHeight = (int)Math.Ceiling(y + LogicalPadY);

        Text = "Ryzen Control — Быстрое меню";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        TopMost = true;
        KeyPreview = true;

        Deactivate += (_, _) => Dismiss();
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x00080000 | 0x00000080; // WS_EX_LAYERED | WS_EX_TOOLWINDOW
            return cp;
        }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    internal void ShowAt(Point anchor, bool clampToScreen)
    {
        _dpiScale = DetectDpiScale(anchor);
        int panelW = S(LogicalWidth);
        int panelH = S(_logicalPanelHeight);
        int shadowPad = S(LogicalShadowPad);
        int totalW = panelW + 2 * shadowPad;
        int totalH = panelH + 2 * shadowPad;

        int panelX, panelY;
        if (clampToScreen)
        {
            var area = Screen.FromPoint(anchor).WorkingArea;
            panelX = anchor.X - panelW + S(12);
            panelY = anchor.Y - panelH - S(8);
            if (panelX < area.Left + S(8)) panelX = area.Left + S(8);
            if (panelX + panelW > area.Right - S(8)) panelX = area.Right - panelW - S(8);
            if (panelY < area.Top + S(8)) panelY = Math.Min(anchor.Y + S(8), area.Bottom - panelH - S(8));
            if (panelY + panelH > area.Bottom - S(8)) panelY = area.Bottom - panelH - S(8);
        }
        else
        {
            panelX = anchor.X;
            panelY = anchor.Y;
        }

        // Capture live screen pixels behind the menu BEFORE showing the popup.
        RebuildGlassBacking(panelX, panelY, panelW, panelH, shadowPad);

        _hoverIndex = -1;
        _pressedIndex = -1;
        _focusedIndex = -1;
        ClientSize = new Size(totalW, totalH);
        Location = new Point(panelX - shadowPad, panelY - shadowPad);
        if (!Visible) Show();
        SetForegroundWindow(Handle);
        Activate();
        Redraw();
    }

    internal void Dismiss()
    {
        if (Visible) Hide();
        _hoverIndex = -1;
        _pressedIndex = -1;
        _focusedIndex = -1;
    }

    void RebuildGlassBacking(int panelX, int panelY, int panelW, int panelH, int shadowPad)
    {
        int margin = S(22);
        int cropW = panelW + 2 * margin;
        int cropH = panelH + 2 * margin;
        using var crop = new Bitmap(cropW, cropH, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(crop))
        {
            g.Clear(Color.FromArgb(24, 24, 32));
            var dstHdc = g.GetHdc();
            var srcHdc = GetDC(IntPtr.Zero);
            try
            {
                BitBlt(dstHdc, 0, 0, cropW, cropH, srcHdc, panelX - margin, panelY - margin, 0x00CC0020);
            }
            finally
            {
                g.ReleaseHdc(dstHdc);
                ReleaseDC(IntPtr.Zero, srcHdc);
            }
        }
        var next = WallpaperGlass.RenderGlassPanel(crop, margin, margin, panelW, panelH, 15f * _dpiScale, _dpiScale, shadowPad, tintAlpha: 0.56);
        _glassBacking?.Dispose();
        _glassBacking = next;
    }

    int HitRow(Point client)
    {
        float pad = S(LogicalShadowPad);
        float lx = (client.X - pad) / _dpiScale;
        float ly = (client.Y - pad) / _dpiScale;
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].IsSeparator) continue;
            if (_rowRects[i].Contains(lx, ly)) return i;
        }
        return -1;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int hit = HitRow(e.Location);
        if (hit != _hoverIndex)
        {
            _hoverIndex = hit;
            _focusedIndex = -1;
            Cursor = hit >= 0 ? Cursors.Hand : Cursors.Default;
            Redraw();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex != -1)
        {
            _hoverIndex = -1;
            Cursor = Cursors.Default;
            Redraw();
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        _pressedIndex = HitRow(e.Location);
        if (_pressedIndex >= 0) Redraw();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.Button != MouseButtons.Left) return;
        int hit = HitRow(e.Location);
        int pressed = _pressedIndex;
        _pressedIndex = -1;
        if (hit >= 0 && hit == pressed) ExecuteRow(hit);
        else Redraw();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Escape) { Dismiss(); e.Handled = true; return; }
        if (e.KeyCode is Keys.Down or Keys.Up)
        {
            int dir = e.KeyCode == Keys.Down ? 1 : -1;
            int idx = _focusedIndex < 0 ? (dir > 0 ? -1 : _rows.Count) : _focusedIndex;
            for (int step = 0; step < _rows.Count; step++)
            {
                idx = (idx + dir + _rows.Count) % _rows.Count;
                if (!_rows[idx].IsSeparator) { _focusedIndex = idx; _hoverIndex = -1; Redraw(); break; }
            }
            e.Handled = true;
            return;
        }
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            int target = _focusedIndex >= 0 ? _focusedIndex : _hoverIndex;
            if (target >= 0) { ExecuteRow(target); e.Handled = true; }
            return;
        }
        if (e.KeyCode is Keys.D0 or Keys.NumPad0) { ExecuteRowById("0"); e.Handled = true; }
        else if (e.KeyCode is Keys.D1 or Keys.NumPad1) { ExecuteRowById("1"); e.Handled = true; }
        else if (e.KeyCode is Keys.D2 or Keys.NumPad2) { ExecuteRowById("2"); e.Handled = true; }
        else if (e.KeyCode is Keys.D3 or Keys.NumPad3) { ExecuteRowById("3"); e.Handled = true; }
        else if (e.KeyCode == Keys.R) { ExecuteRowById("restore"); e.Handled = true; }
    }

    void ExecuteRowById(string id)
    {
        for (int i = 0; i < _rows.Count; i++)
            if (_rows[i].Id == id) { ExecuteRow(i); return; }
    }

    void ExecuteRow(int index)
    {
        var row = _rows[index];
        if (row.Profile != null)
        {
            // Never blocked while busy: immediately retargets/queues the new mode!
            _ = _controller.ApplyProfileAsync(row.Profile.Key);
            Redraw();
            return;
        }
        switch (row.Id)
        {
            case "restore":
                _ = _controller.ApplyProfileAsync("R");
                Redraw();
                break;
            case "widget":
                _controller.UpdateSettings(s => s.WidgetEnabled = !s.WidgetEnabled);
                Redraw();
                break;
            case "open":
                Dismiss();
                _openWindow();
                break;
            case "exit":
                Dismiss();
                _exitApp();
                break;
        }
    }

    internal Bitmap RenderFrameBitmap()
    {
        int totalW = _glassBacking?.Width ?? (S(LogicalWidth) + 2 * S(LogicalShadowPad));
        int totalH = _glassBacking?.Height ?? (S(_logicalPanelHeight) + 2 * S(LogicalShadowPad));
        int shadowPad = S(LogicalShadowPad);

        var frame = new Bitmap(totalW, totalH, PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(frame);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.CompositingQuality = CompositingQuality.HighQuality;

        if (_glassBacking != null) g.DrawImageUnscaled(_glassBacking, 0, 0);

        // 2x supersampled vector overlay for pills, icons, separators, and accessories (zero pixel jaggies).
        int panelW = S(LogicalWidth);
        int panelH = S(_logicalPanelHeight);
        using (var hiRes = new Bitmap(panelW * 2, panelH * 2, PixelFormat.Format32bppPArgb))
        {
            using (var hg = Graphics.FromImage(hiRes))
            {
                hg.SmoothingMode = SmoothingMode.HighQuality;
                hg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                hg.CompositingQuality = CompositingQuality.HighQuality;
                hg.ScaleTransform(_dpiScale * 2f, _dpiScale * 2f);
                DrawMenuVectors(hg);
            }
            g.DrawImage(hiRes, new Rectangle(shadowPad, shadowPad, panelW, panelH),
                0, 0, hiRes.Width, hiRes.Height, GraphicsUnit.Pixel);
        }

        // Crisp native-DPI text rendering directly on the final premultiplied canvas.
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.TranslateTransform(shadowPad, shadowPad);
        g.ScaleTransform(_dpiScale, _dpiScale);
        DrawMenuText(g);

        return frame;
    }

    internal void Redraw()
    {
        if (!IsHandleCreated || !Visible || IsDisposed || _glassBacking == null) return;
        using var frame = RenderFrameBitmap();
        Present(frame);
    }

    void DrawMenuVectors(Graphics g)
    {
        string? shownKey = _controller.IsBusy && _controller.BusyKey != null ? _controller.BusyKey : _controller.ActiveProfile;

        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            var rect = _rowRects[i];
            if (row.IsSeparator)
            {
                float y = rect.Top + rect.Height / 2f;
                var lineRect = new RectangleF(rect.Left + 8f, y - 0.45f, rect.Width - 16f, 0.9f);
                using var sep = new LinearGradientBrush(lineRect, Color.Transparent, Color.Transparent, 0f)
                {
                    InterpolationColors = new ColorBlend
                    {
                        Positions = [0f, 0.2f, 0.8f, 1f],
                        Colors = [Color.FromArgb(0, Color.White), Color.FromArgb(34, Color.White), Color.FromArgb(34, Color.White), Color.FromArgb(0, Color.White)]
                    }
                };
                g.FillRectangle(sep, lineRect);
                continue;
            }

            bool active = row.Profile != null && shownKey == row.Profile.Key;
            bool hovered = i == _hoverIndex || i == _focusedIndex;
            bool pressed = i == _pressedIndex;
            bool isExit = row.Id == "exit";
            bool isOpen = row.Id == "open";
            var pillRect = new RectangleF(rect.X, rect.Y + 1f, rect.Width, rect.Height - 2f);

            using (var pillPath = Rounded(pillRect, 9.5f))
            {
                if (active)
                {
                    using var fill = new LinearGradientBrush(pillRect,
                        Color.FromArgb(pressed ? 64 : hovered ? 54 : 44, 255, 255, 255),
                        Color.FromArgb(pressed ? 34 : hovered ? 28 : 22, 232, 236, 255), 90f);
                    g.FillPath(fill, pillPath);
                    DrawGlassRim(g, pillPath, pillRect, hovered || pressed ? 0.52f : 0.40f);
                }
                else if (isExit && (hovered || pressed))
                {
                    using var fill = new SolidBrush(Color.FromArgb(pressed ? 58 : 40, 255, 86, 102));
                    g.FillPath(fill, pillPath);
                    using var rim = new Pen(Color.FromArgb(pressed ? 110 : 78, 255, 118, 130), 0.75f);
                    g.DrawPath(rim, pillPath);
                }
                else if (hovered || pressed)
                {
                    using var fill = new SolidBrush(Color.FromArgb(pressed ? 36 : 24, Color.White));
                    g.FillPath(fill, pillPath);
                    DrawGlassRim(g, pillPath, pillRect, 0.22f);
                }
                else if (isOpen)
                {
                    using var fill = new SolidBrush(Color.FromArgb(14, Color.White));
                    g.FillPath(fill, pillPath);
                    DrawGlassRim(g, pillPath, pillRect, 0.16f);
                }
            }

            // Left icon badge (clean glass circle matching widget glyphs!)
            float cy = pillRect.Top + pillRect.Height / 2f;
            float cx = pillRect.Left + 19f;
            var badge = new RectangleF(cx - 11f, cy - 11f, 22f, 22f);
            if (row.Profile != null)
            {
                using var circle = new GraphicsPath();
                circle.AddEllipse(badge);
                if (active)
                {
                    using var bf = new LinearGradientBrush(badge, Color.FromArgb(72, 255, 255, 255), Color.FromArgb(32, 235, 240, 255), 90f);
                    g.FillPath(bf, circle);
                    DrawGlassRim(g, circle, badge, 0.65f);
                }
                else
                {
                    using var bf = new SolidBrush(Color.FromArgb(hovered ? 24 : 15, Color.White));
                    g.FillPath(bf, circle);
                }
                DrawProfileGlyph(g, row.Profile.Key, cx, cy, active ? Color.White : Color.FromArgb(hovered ? 235 : 195, Color.White));
            }
            else
            {
                using var bpath = Rounded(badge, 6.5f);
                var badgeColor = isExit && (hovered || pressed)
                    ? Color.FromArgb(52, 255, 92, 108)
                    : Color.FromArgb(isOpen ? 26 : hovered ? 26 : 16, Color.White);
                using var bf = new SolidBrush(badgeColor);
                g.FillPath(bf, bpath);
                var ink = isExit && (hovered || pressed)
                    ? Color.FromArgb(255, 162, 168)
                    : Color.FromArgb(isOpen || hovered ? 242 : 205, Color.White);
                DrawActionGlyph(g, row.Id, cx, cy, ink);
            }

            // Right accessories (perfectly aligned inside symmetrical pillRect.Right - 10)
            if (active)
            {
                float rx = pillRect.Right - 17f;
                var cr = new RectangleF(rx - 7.5f, cy - 7.5f, 15f, 15f);
                using var cfill = new LinearGradientBrush(cr, Color.FromArgb(245, 255, 255, 255), Color.FromArgb(215, 232, 238, 255), 90f);
                g.FillEllipse(cfill, cr);
                if (_controller.IsBusy && _controller.BusyKey == row.Profile!.Key)
                {
                    using var dot = new SolidBrush(Color.FromArgb(24, 24, 34));
                    g.FillEllipse(dot, rx - 2.2f, cy - 2.2f, 4.4f, 4.4f);
                }
                else
                {
                    using var pen = new Pen(Color.FromArgb(24, 24, 34), 1.65f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
                    g.DrawLines(pen, [new PointF(rx - 3.1f, cy + 0.1f), new PointF(rx - 0.8f, cy + 2.4f), new PointF(rx + 3.4f, cy - 2.4f)]);
                }
            }
            else if (row.Id == "restore")
            {
                var kr = new RectangleF(pillRect.Right - 27f, cy - 8.5f, 19f, 17f);
                using var kp = Rounded(kr, 5f);
                using var kf = new SolidBrush(Color.FromArgb(20, Color.White));
                g.FillPath(kf, kp);
                using var kpen = new Pen(Color.FromArgb(40, Color.White), 0.75f);
                g.DrawPath(kpen, kp);
            }
            else if (row.Id == "widget")
            {
                bool on = _controller.Settings.WidgetEnabled;
                var tr = new RectangleF(pillRect.Right - 36f, cy - 8.5f, 28f, 17f);
                using var tp = Rounded(tr, 8.5f);
                if (on)
                {
                    using var tf = new LinearGradientBrush(tr, Color.FromArgb(238, 240, 250), Color.FromArgb(204, 208, 228), 90f);
                    g.FillPath(tf, tp);
                    var knob = new RectangleF(tr.Right - 14.5f, cy - 6.25f, 12.5f, 12.5f);
                    using var ks = new SolidBrush(Color.FromArgb(55, 0, 0, 0));
                    g.FillEllipse(ks, knob.X, knob.Y + 0.7f, knob.Width, knob.Height);
                    using var kf = new SolidBrush(Color.White);
                    g.FillEllipse(kf, knob);
                }
                else
                {
                    using var tf = new SolidBrush(Color.FromArgb(30, Color.White));
                    g.FillPath(tf, tp);
                    using var tpen = new Pen(Color.FromArgb(52, Color.White), 0.75f);
                    g.DrawPath(tpen, tp);
                    var knob = new RectangleF(tr.Left + 2.25f, cy - 6.25f, 12.5f, 12.5f);
                    using var kf = new SolidBrush(Color.FromArgb(215, Color.White));
                    g.FillEllipse(kf, knob);
                }
            }
            else if (isOpen)
            {
                float qx = pillRect.Right - 14f;
                using var pen = new Pen(Color.FromArgb(hovered || pressed ? 245 : 170, Color.White), 1.55f)
                {
                    StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round
                };
                g.DrawLines(pen, [new PointF(qx - 2f, cy - 3.8f), new PointF(qx + 1.8f, cy), new PointF(qx - 2f, cy + 3.8f)]);
            }
        }
    }

    void DrawMenuText(Graphics g)
    {
        string? shownKey = _controller.IsBusy && _controller.BusyKey != null ? _controller.BusyKey : _controller.ActiveProfile;
        using var regular = new Font("Segoe UI Variable Text", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        using var bold = new Font("Segoe UI Variable Text", 12.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var keyFont = new Font("Segoe UI Variable Text", 10f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var fmt = new StringFormat { Alignment = StringAlignment.Near, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
        using var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

        for (int i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row.IsSeparator) continue;
            var rect = _rowRects[i];
            bool active = row.Profile != null && shownKey == row.Profile.Key;
            bool hovered = i == _hoverIndex || i == _focusedIndex;
            bool isExit = row.Id == "exit";
            bool isOpen = row.Id == "open";

            float rightSpace = active ? 32f : row.Id switch { "restore" => 34f, "widget" => 44f, "open" => 24f, _ => 10f };
            var textRect = new RectangleF(rect.Left + 38f, rect.Top, rect.Width - 38f - rightSpace, rect.Height);
            var textColor = isExit && hovered ? Color.FromArgb(255, 168, 174)
                : active || isOpen || hovered ? Color.FromArgb(248, Color.White)
                : Color.FromArgb(222, Color.White);

            using var shadow = new SolidBrush(Color.FromArgb(115, Color.Black));
            using var brush = new SolidBrush(textColor);
            var font = active || isOpen ? bold : regular;
            g.DrawString(row.Label, font, shadow, new RectangleF(textRect.X, textRect.Y + 0.8f, textRect.Width, textRect.Height), fmt);
            g.DrawString(row.Label, font, brush, textRect, fmt);

            if (row.Id == "restore")
            {
                float cy = rect.Top + rect.Height / 2f;
                var kr = new RectangleF(rect.Right - 27f, cy - 8.5f, 19f, 17f);
                using var kb = new SolidBrush(Color.FromArgb(205, Color.White));
                g.DrawString("R", keyFont, kb, kr, center);
            }
        }
    }

    static void DrawGlassRim(Graphics g, GraphicsPath path, RectangleF bounds, float opacity)
    {
        using var rim = new LinearGradientBrush(bounds, Color.White, Color.White, 135f);
        rim.InterpolationColors = new ColorBlend
        {
            Positions = [0f, 0.28f, 0.50f, 0.74f, 1f],
            Colors = [
                Color.FromArgb((int)(255 * 0.90f * opacity), Color.White),
                Color.FromArgb((int)(255 * 0.14f * opacity), Color.White),
                Color.FromArgb((int)(255 * 0.04f * opacity), Color.White),
                Color.FromArgb((int)(255 * 0.14f * opacity), Color.White),
                Color.FromArgb((int)(255 * 0.70f * opacity), Color.White)
            ]
        };
        using var pen = new Pen(rim, 0.9f);
        g.DrawPath(pen, path);
    }

    // Matches the exact widget iconography: Battery, Moon, Half-circle, Bolt.
    static void DrawProfileGlyph(Graphics g, string key, float cx, float cy, Color ink)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        using var pen = new Pen(ink, 1.35f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(ink);
        if (key == "0")
        {
            using var outline = new Pen(Color.FromArgb((int)(ink.A * 0.6f), ink), 1.2f);
            using var body = Rounded(new RectangleF(-6.8f, -4.0f, 11.4f, 8.0f), 2.1f);
            g.DrawPath(outline, body);
            using var charge = Rounded(new RectangleF(-5.1f, -2.3f, 8.0f, 4.6f), 1.1f);
            g.FillPath(fill, charge);
            using var nub = new SolidBrush(Color.FromArgb((int)(ink.A * 0.6f), ink));
            g.FillRectangle(nub, 5.2f, -1.6f, 1.6f, 3.2f);
        }
        else if (key == "1")
        {
            // Crescent moon (consistent with desktop widget & main menu)
            g.TranslateTransform(-6.5f, -6.5f);
            g.ScaleTransform(13f / 20f, 13f / 20f);
            using var moon = new GraphicsPath();
            moon.AddBezier(16.8f, 12.5f, 12f, 14.5f, 6f, 8.5f, 8f, 3.2f);
            moon.AddBezier(8f, 3.2f, 1f, 5f, 1.5f, 15.2f, 8f, 17f);
            moon.AddBezier(8f, 17f, 12f, 18.2f, 15.5f, 16f, 16.8f, 12.5f);
            g.FillPath(fill, moon);
        }
        else if (key == "2")
        {
            g.DrawEllipse(pen, -5.2f, -5.2f, 10.4f, 10.4f);
            g.FillPie(fill, -5.2f, -5.2f, 10.4f, 10.4f, 90f, 180f);
        }
        else
        {
            g.TranslateTransform(-6.5f, -6.5f);
            g.ScaleTransform(13f / 20f, 13f / 20f);
            PointF[] bolt = [new(11.8f, 1.4f), new(10.6f, 7.8f), new(15.5f, 7.8f),
                new(7.7f, 18.6f), new(8.9f, 12.2f), new(4f, 12.2f)];
            g.FillPolygon(fill, bolt);
        }
        g.Restore(st);
    }

    static void DrawActionGlyph(Graphics g, string id, float cx, float cy, Color ink)
    {
        var st = g.Save();
        g.TranslateTransform(cx, cy);
        using var pen = new Pen(ink, 1.45f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        using var fill = new SolidBrush(ink);
        switch (id)
        {
            case "restore":
                g.DrawArc(pen, -4.8f, -4.8f, 9.6f, 9.6f, -130f, 290f);
                g.DrawLines(pen, [new PointF(-5.4f, -4.8f), new PointF(-5.4f, -2.0f), new PointF(-2.6f, -2.0f)]);
                break;
            case "widget":
                using (var cap = Rounded(new RectangleF(-6.0f, -3.4f, 12.0f, 6.8f), 3.4f))
                    g.DrawPath(pen, cap);
                foreach (float dx in new[] { -3.1f, 0f, 3.1f })
                    g.FillEllipse(fill, dx - 1.0f, -1.0f, 2.0f, 2.0f);
                break;
            case "open":
                g.DrawLine(pen, -3.8f, 3.8f, 3.8f, -3.8f);
                g.DrawLines(pen, [new PointF(-1.4f, -3.8f), new PointF(3.8f, -3.8f), new PointF(3.8f, 1.4f)]);
                break;
            case "exit":
                g.DrawArc(pen, -4.8f, -4.6f, 9.6f, 9.6f, -50f, 280f);
                g.DrawLine(pen, 0f, -5.6f, 0f, -0.4f);
                break;
        }
        g.Restore(st);
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        p.AddArc(r.Left, r.Top, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    int S(float v) => (int)Math.Round(v * _dpiScale, MidpointRounding.AwayFromZero);

    static float DetectDpiScale(Point pt)
    {
        try
        {
            using var g = Graphics.FromHwnd(IntPtr.Zero);
            return Math.Clamp(g.DpiX / 96f, 1f, 3f);
        }
        catch { return 1f; }
    }

    void Present(Bitmap bitmap)
    {
        var screen = GetDC(IntPtr.Zero);
        var dc = CreateCompatibleDC(screen);
        var hb = bitmap.GetHbitmap(Color.FromArgb(0));
        var old = SelectObject(dc, hb);
        try
        {
            var size = new Size(bitmap.Width, bitmap.Height);
            var source = Point.Empty;
            var blend = new Blend { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
            bool ok = UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, dc, ref source, 0, ref blend, 2);
            if (!ok)
            {
                var ex = GetWindowLongPtr(Handle, -20).ToInt64();
                SetWindowLongPtr(Handle, -20, new IntPtr(ex & ~0x80000L));
                SetWindowLongPtr(Handle, -20, new IntPtr(ex | 0x80000L));
                UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, dc, ref source, 0, ref blend, 2);
            }
        }
        finally { SelectObject(dc, old); DeleteObject(hb); DeleteDC(dc); ReleaseDC(IntPtr.Zero, screen); }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!AllowRealClose && e.CloseReason == CloseReason.UserClosing)
        { e.Cancel = true; Dismiss(); return; }
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _glassBacking?.Dispose(); _glassBacking = null; }
        base.Dispose(disposing);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr dstDC, IntPtr dst, ref Size size, IntPtr srcDC, ref Point src, int key, ref Blend blend, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
}
