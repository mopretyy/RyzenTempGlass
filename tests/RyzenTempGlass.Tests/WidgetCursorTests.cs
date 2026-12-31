using System.Drawing;
using Xunit;

namespace RyzenTempGlass.Tests;

public class WidgetCursorTests
{
    static int OpaquePixels(Bitmap bitmap)
    {
        int count = 0;
        for (int y = 0; y < bitmap.Height; y++)
            for (int x = 0; x < bitmap.Width; x++)
                if (bitmap.GetPixel(x, y).A >= 128) count++;
        return count;
    }

    static int DifferingPixels(Bitmap a, Bitmap b)
    {
        int count = 0;
        for (int y = 0; y < a.Height; y++)
            for (int x = 0; x < a.Width; x++)
                if (a.GetPixel(x, y).ToArgb() != b.GetPixel(x, y).ToArgb()) count++;
        return count;
    }

    [Fact]
    public void GrabAndGrabbing_RenderDistinctHandShapes()
    {
        using var grab = WidgetCursors.Render(grabbing: false);
        using var grabbing = WidgetCursors.Render(grabbing: true);
        Assert.Equal(32, grab.Width);
        Assert.Equal(32, grab.Height);
        Assert.Equal(32, grabbing.Width);
        Assert.Equal(32, grabbing.Height);
        Assert.InRange(OpaquePixels(grab), 150, 700);
        Assert.InRange(OpaquePixels(grabbing), 150, 700);
        Assert.True(DifferingPixels(grab, grabbing) > 80, "Open hand and clenched fist must look different");
        Assert.Equal(0, grab.GetPixel(0, 0).A);
        Assert.Equal(0, grabbing.GetPixel(0, 0).A);
    }

    [Fact]
    public void Create_ReturnsUsableCursorsDistinctFromArrow()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var grab = WidgetCursors.Create(grabbing: false);
        using var grabbing = WidgetCursors.Create(grabbing: true);
        Assert.NotEqual(IntPtr.Zero, grab.Handle);
        Assert.NotEqual(IntPtr.Zero, grabbing.Handle);
        Assert.NotEqual(grab.Handle, grabbing.Handle);
        Assert.NotEqual(Cursors.Default.Handle, grab.Handle);
    }
}
