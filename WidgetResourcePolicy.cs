using System.Runtime.InteropServices;
using System.Text;

namespace RyzenTempGlass;

// Visuals only. Never applies a CPU profile, kills a process or changes WidgetEnabled.
internal sealed class WidgetResourcePolicy
{
    int _high, _low;
    internal bool Paused { get; private set; }

    internal bool Update(double? cpuPercent, bool fullscreen, bool enabled)
    {
        if (!enabled) { _high = _low = 0; return Paused = false; }
        if (fullscreen) { _low = 0; return Paused = true; }
        if (cpuPercent is not double cpu) return Paused;
        _high = cpu >= 75 ? _high + 1 : 0;
        _low = cpu <= 50 ? _low + 1 : 0;
        if (_high >= 3) Paused = true;
        if (_low >= 3) Paused = false;
        return Paused;
    }
}

internal sealed class DesktopLoadMonitor
{
    ulong _idle, _total;
    internal double? ReadCpuPercent()
    {
        if (!GetSystemTimes(out var idle, out var kernel, out var user)) return null;
        ulong total = kernel + user, elapsed = total - _total, resting = idle - _idle;
        bool initial = _total == 0;
        _idle = idle; _total = total;
        return initial || elapsed == 0 ? null : Math.Clamp(100.0 * (1 - resting / (double)elapsed), 0, 100);
    }

    internal static bool IsDesktopForeground
    {
        get
        {
            var name = new StringBuilder(256);
            GetClassName(GetForegroundWindow(), name, name.Capacity);
            return name.ToString() is "Progman" or "WorkerW" or "SHELLDLL_DefView";
        }
    }

    internal static bool IsFullscreen
    {
        get
        {
            var foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero || IsDesktopForeground || !IsWindowVisible(foreground)) return false;
            if (!GetWindowRect(foreground, out var r)) return false;
            var screen = Screen.FromHandle(foreground).Bounds;
            return r.Left <= screen.Left && r.Top <= screen.Top && r.Right >= screen.Right &&
                r.Bottom >= screen.Bottom;
        }
    }

    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle, out ulong kernel, out ulong user);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int count);
}
