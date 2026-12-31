using System.Diagnostics;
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
    readonly Timer _animTimer;
    readonly Stopwatch _animClock = new();
    double _pillPos = -1, _pillVel, _pillTarget = -1;
    float _pillSquash;
    bool _pillInitialized;
    bool _sliderDrag;
    double _sliderTarget;
    float _sliderGrab, _mouseDownLogicalX;
    Point _screenPosition, _mouseDown, _dragOrigin;
    readonly Stopwatch _dragRenderClock = Stopwatch.StartNew();
    int _pressed = -1;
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
        Text = "Ryzen Control — Виджет рабочего стола";
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ApplySize();
        AutoScaleMode = AutoScaleMode.None;
        ShowInTaskbar = false;
        _screenPosition = controller.Settings.GetSafeWidgetLocation(Size);
        _controller.StateChanged += OnControllerStateChanged;
        _controller.SettingsChanged += SyncSettings;
        _animTimer = new Timer { Interval = 16 };
        _animTimer.Tick += (_, _) => StepPillAnimation();
        _timer = new Timer { Interval = 2000 };
        _timer.Tick += (_, _) =>
        {
            if (_dragging || _sliderDrag) return; // Never swap the wallpaper crop beneath a held pointer.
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

    static int ProfileIndex(string? key)
    {
        for (int i = 0; i < 4; i++)
            if (RyzenController.Profiles[i].Key == key) return i;
        return -1;
    }

    int ActiveButtonIndex() => ProfileIndex(_controller.IsBusy ? _controller.BusyKey : _controller.ActiveProfile);

    bool HitPill(Point point)
    {
        if (!_pillInitialized || _pillPos < -0.5 || ActiveButtonIndex() < 0) return false;
        float cx = (float)((30 + 52 * _pillPos) * ScaleFactor), cy = 30 * ScaleFactor, radius = 24 * ScaleFactor;
        float dx = point.X - cx, dy = point.Y - cy;
        return dx * dx + dy * dy <= radius * radius;
    }

    bool CanDragWidget => !_controller.Settings.WidgetLocked && _controller.Settings.WidgetCorner == "free";

    Cursor HoverCursor(Point point)
    {
        if (HitPill(point)) return Cursors.SizeWE;
        if (CanDragWidget && ClientRectangle.Contains(point)) return WidgetCursors.Grab;
        return Cursors.Default;
    }

    void ApplyCursor(Cursor want)
    {
        if (Cursor != want) Cursor = want;
    }

    static bool AnimationsEnabled()
    {
        int enabled = 1;
        SystemParametersInfo(0x1042, 0, ref enabled, 0);
        return enabled != 0;
    }

    void OnControllerStateChanged()
    {
        if (_sliderDrag) { RefreshGlass(); return; }
        int target = ActiveButtonIndex();
        if (target >= 0 && _pillInitialized && _pillPos >= -0.5)
        {
            if (Math.Abs(_pillTarget - target) > 1e-4)
            {
                _pillTarget = target;
                _animClock.Restart();
                if (!_animTimer.Enabled) _animTimer.Start();
            }
        }
        else
        {
            _animTimer.Stop();
            _pillPos = _pillTarget = target;
            _pillVel = 0; _pillSquash = 0;
            if (target >= 0) _pillInitialized = true;
        }
        RefreshGlass();
    }

    void StepPillAnimation()
    {
        if (IsDisposed || !Visible || _resourcePaused || _dragging)
        {
            _animTimer.Stop();
            _pillSquash = 0;
            return;
        }
        double dt = Math.Clamp(_animClock.Elapsed.TotalSeconds, 0.004, 0.04);
        _animClock.Restart();
        bool animate = AnimationsEnabled();
        if (_sliderDrag)
        {
            // Follow the pointer with a short exponential catch-up (lerp by timer tick).
            double k = animate ? 1.0 - Math.Exp(-dt / 0.038) : 1.0;
            double before = _pillPos;
            _pillPos += (_sliderTarget - _pillPos) * k;
            if (Math.Abs(_sliderTarget - _pillPos) < 0.002) _pillPos = _sliderTarget;
            double velocity = dt > 0 ? (_pillPos - before) / dt : 0;
            _pillSquash = (float)Math.Clamp(Math.Abs(velocity) * 0.022, 0.0, 0.14);
            if (_pillPos == _sliderTarget)
            {
                _pillSquash = 0;
                _animTimer.Stop();
            }
            RefreshGlass();
            return;
        }
        if (!animate)
        {
            _pillPos = _pillTarget;
            _pillVel = 0; _pillSquash = 0;
            _animTimer.Stop();
            RefreshGlass();
            return;
        }
        // Semi-implicit Euler spring ported from Revera GlassPillMotion (stiffness 280, damping 26).
        double t = dt;
        while (t > 0)
        {
            double step = t > 1.0 / 240.0 ? 1.0 / 240.0 : t;
            double accel = -280.0 * (_pillPos - _pillTarget) - 26.0 * _pillVel;
            _pillVel += accel * step;
            _pillPos += _pillVel * step;
            t -= step;
        }
        _pillSquash = (float)Math.Clamp(Math.Abs(_pillVel) * 0.030, 0.0, 0.14);
        if (Math.Abs(_pillPos - _pillTarget) < 0.004 && Math.Abs(_pillVel) < 0.02)
        {
            _pillPos = _pillTarget;
            _pillVel = 0;
            _pillSquash = 0;
            _animTimer.Stop();
        }
        RefreshGlass();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Capture = true;
        _mouseDown = MousePosition; _dragOrigin = _screenPosition;
        _pressed = HitButton(e.Location); _dragging = false;
        if (HitPill(e.Location))
        {
            _sliderDrag = true;
            _sliderTarget = _pillPos;
            _mouseDownLogicalX = (float)(e.Location.X / ScaleFactor);
            _sliderGrab = _mouseDownLogicalX - (float)(30 + 52 * _pillPos);
            _pillVel = 0;
            _animClock.Restart();
            Cursor = Cursors.SizeWE;
            RefreshGlass();
            return;
        }
        ApplyCursor(HoverCursor(e.Location));
        if (_pressed >= 0 && _controller.Settings.WidgetStyle == "revera-glass") RefreshGlass();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_sliderDrag)
        {
            ApplyCursor(Cursors.SizeWE);
            if (!Capture) return;
            float mouseLogicalX = _mouseDownLogicalX + (MousePosition.X - _mouseDown.X) / ScaleFactor;
            double target = Math.Clamp((mouseLogicalX - _sliderGrab - 30) / 52.0, 0.0, 3.0);
            if (Math.Abs(target - _sliderTarget) > 1e-5)
            {
                _sliderTarget = target;
                _animClock.Restart();
                if (!_animTimer.Enabled) _animTimer.Start();
            }
            return;
        }
        if (e.Button == MouseButtons.Left && Capture && CanDragWidget)
        {
            var delta = new Size(MousePosition.X - _mouseDown.X, MousePosition.Y - _mouseDown.Y);
            if (!_dragging && (Math.Abs(delta.Width) > 5 || Math.Abs(delta.Height) > 5))
            {
                _dragging = true;
                _dragRenderClock.Restart();
                RefreshGlass();
            }
            if (_dragging)
            {
                ApplyCursor(WidgetCursors.Grabbing);
                SetDesktopPosition(_dragOrigin + delta);
                if (_dragRenderClock.ElapsedMilliseconds >= 28)
                {
                    _dragRenderClock.Restart();
                    RefreshGlass();
                }
            }
            else ApplyCursor(HoverCursor(e.Location));
        }
        else
        {
            ApplyCursor(HoverCursor(e.Location));
        }
    }

    void FinishSliderDrag(bool applyNearest)
    {
        if (!_sliderDrag) return;
        _sliderDrag = false;
        int current = ActiveButtonIndex();
        int nearest = Math.Clamp((int)Math.Round(Math.Clamp(_sliderTarget, 0.0, 3.0)), 0, 3);
        bool change = applyNearest && !_controller.PreviewOnly && current >= 0 && nearest != current;
        _pillTarget = change ? nearest : (current >= 0 ? current : nearest);
        _pillVel = 0;
        _animClock.Restart();
        if (!_animTimer.Enabled) _animTimer.Start();
        _pressed = -1;
        if (change)
        {
            _ = _controller.ApplyProfileAsync(RyzenController.Profiles[nearest].Key);
            if (!(_controller.IsBusy && _controller.BusyKey == RyzenController.Profiles[nearest].Key))
            {
                // Missing script / rejected command: keep the pill on the current mode.
                _pillTarget = current;
                _pillPos = current;
                _pillVel = 0; _pillSquash = 0;
                _animTimer.Stop();
            }
        }
        RefreshGlass();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Capture = false;
        if (e.Button != MouseButtons.Left) return;
        if (_sliderDrag)
        {
            FinishSliderDrag(true);
            ApplyCursor(HoverCursor(e.Location));
            return;
        }
        bool dragged = _dragging;
        _dragging = false;
        if (dragged)
        {
            // Clamp after dragging so unplugged displays cannot strand the widget.
            _controller.UpdateSettings(s => s.SetFreeWidgetLocation(_screenPosition, Size));
            SyncPositionFromSettings();
        }
        else if (_pressed >= 0 && _pressed == HitButton(e.Location))
            _ = _controller.ApplyProfileAsync(RyzenController.Profiles[_pressed].Key);
        _pressed = -1; _dragging = false;
        ApplyCursor(HoverCursor(e.Location));
        RefreshGlass();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (!_sliderDrag && !Capture) ApplyCursor(Cursors.Default);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture && _sliderDrag)
            BeginInvoke(new Action(() =>
            {
                if (!_sliderDrag || IsDisposed) return;
                FinishSliderDrag(false);
                Cursor = Cursors.Default;
            }));
        if (!Capture && _dragging)
            BeginInvoke(new Action(() =>
            {
                if (!_dragging || IsDisposed) return;
                _dragging = false; _pressed = -1;
                _controller.UpdateSettings(s => s.SetFreeWidgetLocation(_screenPosition, Size));
                Cursor = Cursors.Default;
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
            if (style is not ("wallpaper-glass" or "clear-glass" or "revera-glass" or "frost" or "black" or "black-tint" or "buttons" or "windows11"))
                style = "wallpaper-glass";
            Color tint;
            try { tint = ColorTranslator.FromHtml(s.CustomColor); }
            catch (Exception e) when (e is ArgumentException or FormatException) { tint = Color.FromArgb(152, 46, 216); }
            bool revera = style == "revera-glass";
            {
                int actIdx = ActiveButtonIndex();
                if (!_pillInitialized || (!_animTimer.Enabled && !_sliderDrag && _pillTarget != actIdx))
                {
                    _pillPos = _pillTarget = actIdx;
                    _pillVel = 0; _pillSquash = 0;
                    if (actIdx >= 0) _pillInitialized = true;
                }
                float pillPos = revera ? (float)_pillPos : -1f;
                float pillSquash = revera ? _pillSquash : 0f;
                if (revera && _pressed >= 0 && _pressed == actIdx && !_animTimer.Enabled && !_sliderDrag) pillSquash = -0.045f;
                using var backing = WallpaperGlass.RenderRegion(new Rectangle(_screenPosition, Size),
                    30 * ScaleFactor, style, s.SmartTransparency, tint, s.WallpaperColor, s.WidgetOpacity,
                    pillPos, pillSquash);
                g.DrawImageUnscaled(backing, 0, 0);
                _wallpaperGeneration = WallpaperGlass.Generation;
            }
            g.ScaleTransform(ScaleFactor, ScaleFactor);
            float logicalWidth = Width / ScaleFactor;
            bool fluent = style == "windows11";
            bool black = style is "black" or "black-tint";
            string? shownKey = _controller.IsBusy && _controller.BusyKey != null ? _controller.BusyKey : _controller.ActiveProfile;
            if (style != "buttons" && !revera)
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
            if (revera)
            {
                // 2x supersampled vector overlay for Retina-smooth icons (zero jagged pixels).
                using var hiRes = new Bitmap(Width * 2, Height * 2, PixelFormat.Format32bppPArgb);
                using (var hg = Graphics.FromImage(hiRes))
                {
                    hg.SmoothingMode = SmoothingMode.HighQuality;
                    hg.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    hg.CompositingQuality = CompositingQuality.HighQuality;
                    hg.ScaleTransform(ScaleFactor * 2f, ScaleFactor * 2f);
                    for (int i = 0; i < 4; i++)
                    {
                        var p = RyzenController.Profiles[i];
                        var r = new RectangleF(8 + i * 52, 8, 44, 44);
                        bool selected = shownKey == p.Key;
                        var shadow = hg.Save();
                        hg.TranslateTransform(0, 1);
                        DrawGlyph(hg, i, r, Color.FromArgb(selected ? 130 : 85, Color.Black));
                        hg.Restore(shadow);
                        DrawGlyph(hg, i, r, selected ? Color.White : Color.FromArgb(185, Color.White));
                    }
                }
                g.ResetTransform();
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(hiRes, new Rectangle(0, 0, Width, Height), 0, 0, hiRes.Width, hiRes.Height, GraphicsUnit.Pixel);
                g.ScaleTransform(ScaleFactor, ScaleFactor);
            }
            else
            {
                int selIdx = ProfileIndex(shownKey);
                bool hasPill = selIdx >= 0 && _pillInitialized && _pillPos >= -0.5;
                for (int i = 0; i < 4; i++)
                {
                    var p = RyzenController.Profiles[i];
                    var r = new RectangleF(8 + i * 52, 8, 44, 44);
                    bool selected = shownKey == p.Key;
                    if (hasPill && selected) continue;
                    using var circle = new GraphicsPath();
                    circle.AddEllipse(r);
                    if (fluent)
                    {
                        using var fill = new SolidBrush(selected ? Color.FromArgb(194, 184, 222) : Color.FromArgb(69, 65, 78));
                        g.FillPath(fill, circle);
                        using var border = new Pen(Color.FromArgb(101, 95, 116), .6f);
                        g.DrawPath(border, circle);
                    }
                    else
                    {
                        using var cardFill = new LinearGradientBrush(r,
                            selected ? Color.FromArgb(250, 255, 255, 255) : Color.FromArgb(black ? 36 : 18, Color.White),
                            selected ? Color.FromArgb(232, 236, 234, 244) : Color.FromArgb(10, Color.White), 90);
                        g.FillPath(cardFill, circle);
                        DrawRim(g, circle, r, selected ? .7f : black ? .2f : .55f);
                    }
                    if (!selected && !fluent)
                    {
                        var shadow = g.Save();
                        g.TranslateTransform(0, 1);
                        DrawGlyph(g, i, r, Color.FromArgb(110, Color.Black));
                        g.Restore(shadow);
                    }
                    DrawModeIcon(g, i, r, selected ? SelectedGlyphColor(fluent) : InactiveGlyphColor(i, fluent), fluent);
                }
                if (hasPill)
                {
                    float sq = Math.Clamp(_pillSquash, -0.08f, 0.16f);
                    float cx = (float)(30 + 52 * _pillPos);
                    float rx = 22f * (1f + sq), ry = 22f * (1f - sq * 0.45f);
                    var shape = new RectangleF(cx - rx, 30f - ry, rx * 2f, ry * 2f);
                    var icon = new RectangleF(cx - 22f, 8f, 44f, 44f);
                    using var circle = new GraphicsPath();
                    circle.AddEllipse(shape);
                    if (fluent)
                    {
                        using var fill = new SolidBrush(Color.FromArgb(194, 184, 222));
                        g.FillPath(fill, circle);
                        using var border = new Pen(Color.FromArgb(101, 95, 116), .6f);
                        g.DrawPath(border, circle);
                    }
                    else
                    {
                        using var cardFill = new LinearGradientBrush(icon,
                            Color.FromArgb(250, 255, 255, 255), Color.FromArgb(232, 236, 234, 244), 90);
                        g.FillPath(cardFill, circle);
                        DrawRim(g, circle, shape, .7f);
                    }
                    DrawModeIcon(g, selIdx, icon, SelectedGlyphColor(fluent), fluent);
                }
            }
            if (s.WidgetLabel)
            {
                var active = RyzenController.FindProfile(_controller.ActiveProfile);
                string? key = _controller.IsBusy ? _controller.BusyKey : active?.Key;
                string status = WidgetModeLabel(key);
                using var title = new Font(fluent || revera ? "Segoe UI Variable Text" : "Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel);
                using var small = new Font(fluent || revera ? "Segoe UI Variable Text" : "Segoe UI", fluent ? 12 : revera ? 12.5f : 13, revera ? FontStyle.Regular : FontStyle.Bold, GraphicsUnit.Pixel);
                using var text = new SolidBrush(Color.FromArgb(revera ? 245 : 240, Color.White));
                using var muted = new SolidBrush(Color.FromArgb(revera ? 195 : 210, Color.White));
                using var shadow = new SolidBrush(Color.FromArgb(140, Color.Black));
                using var format = new StringFormat { Trimming = StringTrimming.None, FormatFlags = StringFormatFlags.NoWrap };
                var label = new RectangleF(218, 12, logicalWidth - 224, 23);
                g.DrawString(status, title, shadow, new RectangleF(label.X, label.Y + 1, label.Width, label.Height), format);
                g.DrawString(status, title, text, label, format);
                var subRect = new RectangleF(218, 33, logicalWidth - 224, 20);
                if (revera) g.DrawString(_controller.IsBusy ? "Применяем" : "Ryzen Control", small, shadow, new RectangleF(subRect.X, subRect.Y + 1, subRect.Width, subRect.Height), format);
                g.DrawString(_controller.IsBusy ? "Применяем" : "Ryzen Control", small, muted, subRect, format);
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

    static Color SelectedGlyphColor(bool fluent) => fluent ? Color.FromArgb(39, 35, 46) : Color.FromArgb(23, 22, 28);
    static Color InactiveGlyphColor(int index, bool fluent) => fluent && index != 2 ? Color.FromArgb(245, 245, 247) : Color.FromArgb(250, Color.White);

    static void DrawModeIcon(Graphics g, int index, RectangleF rect, Color color, bool fluent)
    {
        if (fluent && index != 2)
        {
            using var candidate = new Font("Segoe Fluent Icons", 22, FontStyle.Regular, GraphicsUnit.Pixel);
            using var icons = candidate.Name == "Segoe Fluent Icons" ? (Font)candidate.Clone() : new Font("Segoe MDL2 Assets", 22, FontStyle.Regular, GraphicsUnit.Pixel);
            using var ink = new SolidBrush(color);
            using var centered = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            // Installed Windows font only; no font files redistributed.
            g.DrawString(new[] { "\uE859", "\uE708", "\uE793", "\uE945" }[index], icons, ink, rect, centered);
        }
        else DrawGlyph(g, index, rect, color);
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
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(uint action, uint param, ref int value, uint winIni);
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
        if (disposing) { _controller.StateChanged -= OnControllerStateChanged; _controller.SettingsChanged -= SyncSettings; _animTimer.Dispose(); _timer.Dispose(); }
        base.Dispose(disposing);
    }
}
