using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RyzenTempGlass;

sealed class TrayManager : IDisposable
{
    readonly RyzenController _controller;
    readonly Action _openWindow;
    readonly Action _exitApp;
    readonly NotifyIcon _notifyIcon;
    readonly ContextMenuStrip _menu;
    readonly Dictionary<string, ToolStripMenuItem> _profileItems = new();
    readonly ToolStripMenuItem _restoreItem;
    readonly ToolStripMenuItem _widgetItem;
    readonly Icon _appIcon;

    public TrayManager(RyzenController controller, Action openWindow, Action exitApp)
    {
        _controller = controller;
        _openWindow = openWindow;
        _exitApp = exitApp;

        _appIcon = IconHelper.LoadAppIcon(_controller.Settings.ResolvePaths().ClassicRoot, SystemInformation.SmallIconSize);

        _menu = new ContextMenuStrip
        {
            Renderer = new TrayMenuRenderer(),
            ShowCheckMargin = false,
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 10f),
            Padding = new Padding(6),
            BackColor = TrayMenuPalette.Background,
            DropShadowEnabled = true
        };
        _menu.Opened += (_, _) => ApplyRoundedRegion();
        _menu.Resize += (_, _) => ApplyRoundedRegion();

        foreach (var profile in RyzenController.Profiles)
        {
            var key = profile.Key;
            var item = new ToolStripMenuItem(profile.Name, null, (_, _) =>
            {
                _ = _controller.ApplyProfileAsync(key);
            })
            {
                Tag = profile,
                Padding = new Padding(32, 8, 26, 8)
            };
            _profileItems[key] = item;
            _menu.Items.Add(item);
        }

        _menu.Items.Add(new ToolStripSeparator { Margin = new Padding(0, 5, 0, 5) });

        _restoreItem = new ToolStripMenuItem("Вернуть прежний план", null, (_, _) =>
        {
            _ = _controller.ApplyProfileAsync("R");
        })
        {
            Padding = new Padding(32, 8, 26, 8)
        };
        _menu.Items.Add(_restoreItem);

        _widgetItem = new ToolStripMenuItem("Виджет", null, (_, _) =>
        {
            _controller.UpdateSettings(s => s.WidgetEnabled = !s.WidgetEnabled);
        })
        {
            Tag = "widget",
            Padding = new Padding(32, 8, 26, 8)
        };
        _menu.Items.Add(_widgetItem);

        var openItem = new ToolStripMenuItem("Открыть меню", null, (_, _) => _openWindow())
        {
            Padding = new Padding(32, 8, 26, 8),
            Font = new Font(_menu.Font, FontStyle.Bold)
        };
        _menu.Items.Add(openItem);

        _menu.Items.Add(new ToolStripSeparator { Margin = new Padding(0, 5, 0, 5) });
        _menu.Items.Add(new ToolStripMenuItem("Выход", null, (_, _) => _exitApp())
        {
            Padding = new Padding(32, 8, 26, 8)
        });

        _notifyIcon = new NotifyIcon
        {
            Icon = _appIcon,
            ContextMenuStrip = controller.Settings.RightClickMenu ? _menu : null,
            Visible = true,
            Text = "Ryzen Temp"
        };

        _notifyIcon.MouseUp += OnTrayMouseUp;

        _controller.StateChanged += Refresh;
        _controller.SettingsChanged += Refresh;
        _controller.ProfileApplied += OnProfileApplied;
        Refresh();
    }

    void ApplyRoundedRegion()
    {
        if (_menu.ClientSize.Width <= 0 || _menu.ClientSize.Height <= 0) return;
        var radius = 10f * (_menu.DeviceDpi / 96f);
        using var path = TrayMenuGeometry.RoundedRect(
            new RectangleF(0, 0, _menu.ClientSize.Width, _menu.ClientSize.Height), radius);
        var old = _menu.Region;
        _menu.Region = new Region(path);
        old?.Dispose();
    }

    internal void ShowForCapture(Point point) => _menu.Show(point);
    internal void ApplyForCapture(string key) => _profileItems[key].PerformClick();
    internal void CloseForCapture() => _menu.Close();

    void OnTrayMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
            _openWindow();
    }

    void OnProfileApplied(ApplyResult result)
    {
        if (_controller.PreviewOnly) return;
        if (!result.Success)
        {
            _notifyIcon.ShowBalloonTip(3500, "Ryzen Temp", result.Detail, ToolTipIcon.Error);
        }
    }

    public void Refresh()
    {
        _notifyIcon.ContextMenuStrip = _controller.Settings.RightClickMenu ? _menu : null;
        var active = RyzenController.FindProfile(_controller.ActiveProfile);
        if (_controller.IsBusy)
            _notifyIcon.Text = "Ryzen Temp — Переключение…";
        else if (active != null)
            _notifyIcon.Text = $"Ryzen Temp — {active.Name}";
        else
            _notifyIcon.Text = "Ryzen Temp — Не выбран";

        foreach (var (key, item) in _profileItems)
        {
            item.Checked = _controller.ActiveProfile == key;
            item.Enabled = !_controller.IsBusy;
        }

        _restoreItem.Enabled = !_controller.IsBusy;
        _widgetItem.Checked = _controller.Settings.WidgetEnabled;
    }

    public void Dispose()
    {
        _controller.StateChanged -= Refresh;
        _controller.SettingsChanged -= Refresh;
        _controller.ProfileApplied -= OnProfileApplied;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _appIcon.Dispose();
    }
}

static class TrayMenuPalette
{
    public static readonly Color Background = Color.FromArgb(36, 35, 41);
    public static readonly Color Hover = Color.FromArgb(56, 54, 64);
    public static readonly Color Pressed = Color.FromArgb(66, 63, 75);
    public static readonly Color Border = Color.FromArgb(63, 61, 74);
    public static readonly Color Separator = Color.FromArgb(56, 54, 64);
    public static readonly Color Text = Color.FromArgb(244, 244, 247);
    public static readonly Color TextMuted = Color.FromArgb(126, 124, 136);
    public static readonly Color Accent = Color.FromArgb(194, 184, 222);
}

static class TrayMenuGeometry
{
    public static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        var d = Math.Min(radius * 2f, Math.Min(rect.Width, rect.Height));
        if (d <= 0.01f)
        {
            path.AddRectangle(rect);
            return path;
        }
        path.AddArc(rect.Left, rect.Top, d, d, 180f, 90f);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270f, 90f);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0f, 90f);
        path.AddArc(rect.Left, rect.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }

    public static Color Blend(Color from, Color to, float amount)
    {
        amount = Math.Clamp(amount, 0f, 1f);
        return Color.FromArgb(
            (int)Math.Round(from.R + (to.R - from.R) * amount),
            (int)Math.Round(from.G + (to.G - from.G) * amount),
            (int)Math.Round(from.B + (to.B - from.B) * amount));
    }
}

sealed class TrayMenuRenderer : ToolStripProfessionalRenderer
{
    public TrayMenuRenderer() : base(new TrayColorTable())
    {
        RoundedEdges = false;
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.Clear(TrayMenuPalette.Background);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        var g = e.Graphics;
        var prev = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var w = e.ToolStrip.Width;
        var h = e.ToolStrip.Height;
        using var pen = new Pen(TrayMenuPalette.Border, 1f);
        using var path = TrayMenuGeometry.RoundedRect(new RectangleF(0.5f, 0.5f, w - 1f, h - 1f), 9.5f);
        g.DrawPath(pen, path);
        g.SmoothingMode = prev;
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (e.Item is not ToolStripMenuItem item) return;

        var g = e.Graphics;
        var prev = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var row = new Rectangle(item.Bounds.Left + 4, item.Bounds.Top + 1, item.Bounds.Width - 8, item.Bounds.Height - 2);
        using var path = TrayMenuGeometry.RoundedRect(row, 7f);

        Color? fill = null;
        if (item.Enabled && item.Pressed) fill = TrayMenuPalette.Pressed;
        else if (item.Enabled && item.Selected) fill = TrayMenuPalette.Hover;
        else if (item.Tag is ProfileDefinition active && item.Checked)
            fill = TrayMenuGeometry.Blend(TrayMenuPalette.Background, active.Accent, 0.14f);

        if (fill is { } color)
        {
            using var brush = new SolidBrush(color);
            g.FillPath(brush, path);
        }

        if (item.Tag is ProfileDefinition profile && row.Width > 40)
        {
            var cx = row.Left + 16f;
            var cy = row.Top + row.Height / 2f;
            var accent = item.Enabled ? profile.Accent : TrayMenuGeometry.Blend(profile.Accent, TrayMenuPalette.Background, 0.6f);

            if (item.Checked)
            {
                using var brush = new SolidBrush(accent);
                g.FillEllipse(brush, cx - 8f, cy - 8f, 16f, 16f);
                using var pen = new Pen(Color.White, 1.9f)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round,
                    LineJoin = LineJoin.Round
                };
                g.DrawLines(pen,
                [
                    new PointF(cx - 3.4f, cy + 0.2f),
                    new PointF(cx - 0.8f, cy + 2.8f),
                    new PointF(cx + 3.8f, cy - 2.8f)
                ]);
            }
            else
            {
                using var brush = new SolidBrush(accent);
                g.FillEllipse(brush, cx - 4.5f, cy - 4.5f, 9f, 9f);
            }
        }
        else if (item.Tag as string == "widget" && item.Checked)
        {
            var cx = row.Right - 18f;
            var cy = row.Top + row.Height / 2f;
            using var pen = new Pen(item.Enabled ? TrayMenuPalette.Accent : TrayMenuPalette.TextMuted, 1.9f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            g.DrawLines(pen,
            [
                new PointF(cx - 4.5f, cy + 0.2f),
                new PointF(cx - 1.2f, cy + 3.6f),
                new PointF(cx + 5.2f, cy - 3.8f)
            ]);
        }

        g.SmoothingMode = prev;
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (!e.Item.Enabled)
            e.TextColor = TrayMenuPalette.TextMuted;
        else if (e.Item is ToolStripMenuItem { Tag: ProfileDefinition, Checked: true })
            e.TextColor = Color.White;
        else
            e.TextColor = TrayMenuPalette.Text;

        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var bounds = e.Item.Bounds;
        var y = bounds.Top + bounds.Height / 2f;
        using var pen = new Pen(TrayMenuPalette.Separator, 1f);
        e.Graphics.DrawLine(pen, bounds.Left + 12, y, bounds.Right - 12, y);
    }
}

sealed class TrayColorTable : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => TrayMenuPalette.Background;
    public override Color MenuBorder => TrayMenuPalette.Border;
    public override Color MenuItemBorder => TrayMenuPalette.Hover;
    public override Color MenuItemSelected => TrayMenuPalette.Hover;
    public override Color MenuItemSelectedGradientBegin => TrayMenuPalette.Hover;
    public override Color MenuItemSelectedGradientEnd => TrayMenuPalette.Hover;
    public override Color MenuStripGradientBegin => TrayMenuPalette.Background;
    public override Color MenuStripGradientEnd => TrayMenuPalette.Background;
    public override Color ImageMarginGradientBegin => TrayMenuPalette.Background;
    public override Color ImageMarginGradientMiddle => TrayMenuPalette.Background;
    public override Color ImageMarginGradientEnd => TrayMenuPalette.Background;
    public override Color SeparatorDark => TrayMenuPalette.Separator;
    public override Color SeparatorLight => TrayMenuPalette.Separator;
    public override Color CheckBackground => Color.Transparent;
    public override Color CheckSelectedBackground => Color.Transparent;
    public override Color CheckPressedBackground => Color.Transparent;
}
