using System.Runtime.InteropServices;
using System.Text;

namespace RyzenTempGlass;

// The widget is an actual child of the icon desktop, not a bottommost app window.
// No top-level fallback: if Explorer is unavailable it remains hidden and retries.
internal static class DesktopHost
{
    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr param);
    const int GwlStyle = -16;
    const long WsChild = 0x40000000L;
    const long WsPopup = 0x80000000L;

    internal static IntPtr Find()
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, _) =>
        {
            var view = FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (view != IntPtr.Zero)
            {
                // Parent inside the icon surface. A sibling of DefView can be
                // hit-testable yet visually covered by its DWM surface on Win11.
                found = view;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    internal static bool Attach(IntPtr widget)
    {
        var host = Find();
        if (host == IntPtr.Zero) return false;
        if (GetParent(widget) != host)
        {
            long style = GetWindowLongPtr(widget, GwlStyle).ToInt64();
            SetWindowLongPtr(widget, GwlStyle, new IntPtr((style | WsChild) & ~WsPopup));
            SetParent(widget, host);
            if (GetParent(widget) != host) return false;
            // FRAMECHANGED is needed only on reparent. Repeating it discards the
            // layered backing store on some Explorer/DWM versions.
            SetWindowPos(widget, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0020);
        }
        if (GetParent(widget) != host) return false;
        // HWND_TOP is relative to the desktop's children (above icons), NEVER HWND_TOPMOST.
        SetWindowPos(widget, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);
        return true;
    }

    internal static string ClassName(IntPtr hwnd)
    {
        var value = new StringBuilder(256);
        GetClassName(hwnd, value, value.Capacity);
        return value.ToString();
    }

    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc callback, IntPtr param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    [DllImport("user32.dll")] internal static extern IntPtr GetParent(IntPtr hwnd);
    [DllImport("user32.dll")] static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);
    [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll")] internal static extern bool ScreenToClient(IntPtr hwnd, ref Point point);
}
