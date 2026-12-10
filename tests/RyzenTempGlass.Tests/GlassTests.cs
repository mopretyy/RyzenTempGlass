using System.Drawing;
using Xunit;

namespace RyzenTempGlass.Tests;

public class GlassTests
{
    [Fact]
    public void SmartTransparency_UsesApprovedFormulaAndClamps()
    {
        Assert.Equal(.1, WallpaperGlass.SmartDensity(0, 0), 6);
        Assert.Equal(.6, WallpaperGlass.SmartDensity(1, 1), 6);
        Assert.Equal(.08 + .2 * 1.1 + .1 * 1.3, WallpaperGlass.SmartDensity(.2, .1), 6);
        Assert.True(WallpaperGlass.SmartDensity(.3, .1) > WallpaperGlass.SmartDensity(.1, .1));
        Assert.True(WallpaperGlass.SmartDensity(.1, .3) > WallpaperGlass.SmartDensity(.1, .1));
    }

    [Theory]
    [InlineData("0", "0", 0)]
    [InlineData("0", "1", 1)]
    [InlineData("2", "0", 2)]
    [InlineData("6", "0", 3)]
    [InlineData("10", "0", 4)]
    [InlineData("22", "0", 5)]
    public void WallpaperLayout_HonorsWindowsSetting(string style, string tile, int expected) =>
        Assert.Equal(expected, WallpaperGlass.LayoutFromRegistry(style, tile));

    [Fact]
    public void Palette_IsExtractedFromImageNotPurpleConstants()
    {
        using var image = new Bitmap(128, 84);
        using (var g = Graphics.FromImage(image)) g.Clear(Color.FromArgb(28, 180, 70));
        var colors = WallpaperGlass.ExtractPalette(image);
        Assert.Equal(4, colors.Length);
        foreach (var hex in colors)
        {
            var c = ColorTranslator.FromHtml(hex);
            Assert.InRange(c.R, 27, 29);
            Assert.InRange(c.G, 179, 181);
            Assert.InRange(c.B, 69, 71);
        }
    }

    [Fact]
    public void Glass_ManualDensityChangesPixels_AndCapsuleIsTransparentOutside()
    {
        var bounds = new Rectangle(20, 20, 324, 60);
        using var light = WallpaperGlass.RenderRegion(bounds, 30, "wallpaper-glass", false, Color.Red, false, 25);
        using var dense = WallpaperGlass.RenderRegion(bounds, 30, "wallpaper-glass", false, Color.Red, false, 90);
        Assert.Equal(0, dense.GetPixel(0, 0).A);
        Assert.Equal(255, dense.GetPixel(162, 30).A);
        Assert.NotEqual(light.GetPixel(162, 30).ToArgb(), dense.GetPixel(162, 30).ToArgb());
        using var buttons = WallpaperGlass.RenderRegion(bounds, 30, "buttons", true, Color.Red, false);
        Assert.Equal(0, buttons.GetPixel(250, 30).A);
        Assert.Equal(255, buttons.GetPixel(30, 30).A);
    }
}
