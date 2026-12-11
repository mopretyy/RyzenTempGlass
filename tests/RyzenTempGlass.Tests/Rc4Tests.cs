using System.Drawing;
using Xunit;

namespace RyzenTempGlass.Tests;

public class Rc4Tests
{
    [Fact]
    public void WindowsStyleIsOptInAndSurvivesSettingsRoundTrip()
    {
        Assert.Equal("wallpaper-glass", new AppSettings().WidgetStyle);
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
        try
        {
            var settings = new AppSettings { WidgetStyle = "windows11" };
            settings.Save(path);
            Assert.Equal("windows11", AppSettings.Load(path).WidgetStyle);
            foreach (var style in new[] { "wallpaper-glass", "clear-glass", "frost", "black", "black-tint", "buttons" })
            {
                settings.WidgetStyle = style;
                settings.Save(path);
                Assert.Equal(style, AppSettings.Load(path).WidgetStyle);
            }
        }
        finally { File.Delete(path); }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(24)]
    [InlineData(32)]
    public void EmbeddedIconHasNativeSmallSizes(int size)
    {
        using var icon = IconHelper.LoadAppIcon(size: new Size(size, size));
        Assert.Equal(new Size(size, size), icon.Size);
        using var bitmap = icon.ToBitmap();
        Assert.Equal(0, bitmap.GetPixel(0, 0).A);
        Assert.True(bitmap.GetPixel(size / 2, size / 4).A > 0);
    }

    [Fact]
    public void FluentCapsuleKeepsRoundedGeometryAndStableMaterial()
    {
        var bounds = new Rectangle(40, 40, 324, 60);
        using var first = WallpaperGlass.RenderRegion(bounds, 30, "windows11", true, Color.Red, true);
        using var second = WallpaperGlass.RenderRegion(bounds, 30, "windows11", false, Color.Blue, false, 25);
        Assert.Equal(new Size(324, 60), first.Size);
        Assert.Equal(0, first.GetPixel(0, 0).A);
        Assert.Equal(first.GetPixel(160, 30), second.GetPixel(160, 30));
    }
}
