using System;
using System.Collections.Generic;
using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RyzenTempGlass;

sealed class TrayManager : IDisposable
{
    readonly RyzenController _controller;
    readonly Action _openWindow;
    readonly Action _exitApp;
    readonly NotifyIcon _notifyIcon;
    readonly ContextMenuStrip _menu;
    readonly ToolStripMenuItem _statusItem;
    readonly Dictionary<string, ToolStripMenuItem> _profileItems = new();
    readonly ToolStripMenuItem _restoreItem;
    readonly ToolStripMenuItem _widgetItem;
    readonly Icon _appIcon;

    public TrayManager(RyzenController controller, Action openWindow, Action exitApp)
    {
        _controller = controller;
        _openWindow = openWindow;
        _exitApp = exitApp;

        _appIcon = IconHelper.LoadAppIcon(_controller.Settings.ResolvePaths().ClassicRoot);

        _menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            ShowCheckMargin = true,
            ShowImageMargin = false,
            Font = new Font("Segoe UI", 10),
            Padding = new Padding(7),
            BackColor = Color.FromArgb(25, 35, 51)
        };

        _menu.Items.Add(new ToolStripLabel("RYZEN TEMP · БЫСТРЫЙ ДОСТУП")
        {
            ForeColor = Color.FromArgb(128, 202, 255),
            Font = new Font("Segoe UI", 8, FontStyle.Bold),
            Padding = new Padding(6, 7, 6, 7)
        });
        _statusItem = new ToolStripMenuItem("Режим: не выбран") { Enabled = false };
        _menu.Items.Add(_statusItem);
        _menu.Items.Add(new ToolStripSeparator());

        foreach (var profile in RyzenController.Profiles)
        {
            var key = profile.Key;
            var item = new ToolStripMenuItem($"{profile.Key} · {profile.Name} ({profile.Note})", null, (_, _) =>
            {
                _ = _controller.ApplyProfileAsync(key);
            });
            item.Padding = new Padding(5, 6, 12, 6);
            _profileItems[key] = item;
            _menu.Items.Add(item);
        }

        _restoreItem = new ToolStripMenuItem("Вернуть прежний план (R)", null, (_, _) =>
        {
            _ = _controller.ApplyProfileAsync("R");
        });
        _menu.Items.Add(_restoreItem);
        _menu.Items.Add(new ToolStripSeparator());

        _widgetItem = new ToolStripMenuItem("Показывать виджет", null, (_, _) =>
        {
            _controller.UpdateSettings(s => s.WidgetEnabled = !s.WidgetEnabled);
        });
        _menu.Items.Add(_widgetItem);

        var openItem = new ToolStripMenuItem("Открыть окно", null, (_, _) => _openWindow());
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);
        _menu.Items.Add(openItem);

        _menu.Items.Add("Выход", null, (_, _) => _exitApp());

        _notifyIcon = new NotifyIcon
        {
            Icon = _appIcon,
            ContextMenuStrip = _menu,
            Visible = true,
            Text = "Ryzen Temp"
        };

        _notifyIcon.MouseUp += OnTrayMouseUp;

        _controller.StateChanged += Refresh;
        _controller.SettingsChanged += Refresh;
        _controller.ProfileApplied += OnProfileApplied;
        Refresh();
    }

    internal void ShowForCapture(Point point) => _menu.Show(point);
    internal void CloseForCapture() => _menu.Close();

    void OnTrayMouseUp(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;

        // Открываем то же компактное меню по левому клику, что и по правому.
        var showMethod = typeof(NotifyIcon).GetMethod(
            "ShowContextMenu",
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (showMethod != null)
        {
            showMethod.Invoke(_notifyIcon, null);
        }
        else
        {
            SetForegroundWindow(_menu.Handle);
            _menu.Show(Cursor.Position);
        }
    }

    void OnProfileApplied(ApplyResult result)
    {
        if (!result.Success)
        {
            _notifyIcon.ShowBalloonTip(3500, "Ryzen Temp", result.Detail, ToolTipIcon.Error);
        }
    }

    public void Refresh()
    {
        var active = RyzenController.FindProfile(_controller.ActiveProfile);
        if (_controller.IsBusy)
        {
            _statusItem.Text = "Переключение режима…";
            _notifyIcon.Text = "Ryzen Temp — Переключение…";
        }
        else if (active != null)
        {
            _statusItem.Text = $"Режим: {active.Name}";
            _notifyIcon.Text = $"Ryzen Temp — {active.Name}";
        }
        else
        {
            _statusItem.Text = "Режим: не выбран";
            _notifyIcon.Text = "Ryzen Temp — Не выбран";
        }

        foreach (var (key, item) in _profileItems)
        {
            item.Checked = _controller.ActiveProfile == key;
            item.Enabled = !_controller.IsBusy;
        }

        _restoreItem.Enabled = !_controller.IsBusy;
        _widgetItem.Checked = _controller.Settings.WidgetEnabled;
    }

    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hWnd);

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

sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColorTable()) { }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled
            ? Color.FromArgb(244, 244, 246)
            : Color.FromArgb(130, 130, 142);
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Color.FromArgb(200, 200, 210);
        base.OnRenderArrow(e);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        using var pen = new Pen(Color.FromArgb(128, 202, 255), 1.8f)
        {
            StartCap = System.Drawing.Drawing2D.LineCap.Round,
            EndCap = System.Drawing.Drawing2D.LineCap.Round
        };
        var g = e.Graphics;
        var prev = g.SmoothingMode;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.DrawLines(pen,
        [
            new Point(r.Left + 3, r.Top + r.Height / 2),
            new Point(r.Left + r.Width / 2 - 1, r.Bottom - 4),
            new Point(r.Right - 3, r.Top + 4)
        ]);
        g.SmoothingMode = prev;
    }
}

sealed class DarkColorTable : ProfessionalColorTable
{
    static readonly Color Bg = Color.FromArgb(25, 35, 51);
    static readonly Color Hover = Color.FromArgb(42, 63, 88);
    static readonly Color Border = Color.FromArgb(63, 84, 111);

    public override Color ToolStripDropDownBackground => Bg;
    public override Color MenuBorder => Border;
    public override Color MenuItemBorder => Hover;
    public override Color MenuItemSelected => Hover;
    public override Color MenuItemSelectedGradientBegin => Hover;
    public override Color MenuItemSelectedGradientEnd => Hover;
    public override Color MenuStripGradientBegin => Bg;
    public override Color MenuStripGradientEnd => Bg;
    public override Color ImageMarginGradientBegin => Bg;
    public override Color ImageMarginGradientMiddle => Bg;
    public override Color ImageMarginGradientEnd => Bg;
    public override Color SeparatorDark => Color.FromArgb(43, 58, 79);
    public override Color SeparatorLight => Color.FromArgb(43, 58, 79);
    public override Color CheckBackground => Color.Transparent;
    public override Color CheckSelectedBackground => Color.Transparent;
    public override Color CheckPressedBackground => Color.Transparent;
}
