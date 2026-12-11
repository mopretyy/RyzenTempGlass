using System.Drawing;
using Xunit;

namespace RyzenTempGlass.Tests;

public class Rc3Tests
{
    [Theory]
    [InlineData("top-right", -324, 40)]
    [InlineData("top-left", -1920, 40)]
    [InlineData("bottom-right", -324, 1020)]
    [InlineData("bottom-left", -1920, 1020)]
    public void ExactCornerUsesWorkingAreaAndActualSize(string corner, int x, int y)
        => Assert.Equal(new Point(x, y), SurfacePlacement.Corner(new(-1920, 40, 1920, 1040), new(324, 60), corner));

    [Theory]
    [InlineData(1596, 0)]
    [InlineData(1584, 978)]
    [InlineData(40, 40)]
    [InlineData(800, 400)]
    public void MenuNeverOverlapsCapsule(int x, int y)
    {
        var area = new Rectangle(0, 0, 1920, 1040);
        var widget = new Rectangle(x, y, 324, 60);
        var point = SurfacePlacement.Menu(area, new(360, 354), widget);
        Assert.NotNull(point);
        var menu = new Rectangle(point!.Value, new Size(360, 354));
        Assert.True(area.Contains(menu));
        Assert.False(menu.IntersectsWith(widget));
    }

    [Fact]
    public void NoSpaceDoesNotCoverWidget()
        => Assert.Null(SurfacePlacement.Menu(new(0, 0, 360, 354), new(360, 354), new(0, 0, 324, 60)));

    [Fact]
    public void MenuPrefersTopRightOnNegativeMonitor()
        => Assert.Equal(new Point(-372, 52), SurfacePlacement.Menu(new(-1920, 40, 1920, 1040), new(360, 354), Rectangle.Empty));

    [Fact]
    public void CornerPreferenceIsOptInValidatedAndPersisted()
    {
        var path = Path.GetTempFileName();
        try
        {
            Assert.Equal("free", new AppSettings().WidgetCorner);
            var settings = new AppSettings { WidgetCorner = "top-right", WidgetScreen = "saved-monitor", WidgetX = 234, WidgetY = 567 };
            settings.Save(path);
            var loaded = AppSettings.Load(path);
            Assert.Equal("top-right", loaded.WidgetCorner);
            Assert.Equal("saved-monitor", loaded.WidgetScreen);
            Assert.Equal(234, loaded.WidgetX); // Free placement survives pinning.
            loaded.WidgetCorner = "invalid"; loaded.NormalizeAppearance();
            Assert.Equal("free", loaded.WidgetCorner);
            loaded.WidgetCorner = "top-right"; loaded.WidgetScreen = "unplugged";
            var area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
            Assert.Equal(new Point(area.Right - 324, area.Top), loaded.GetSafeWidgetLocation(new(324, 60)));
        }
        finally { File.Delete(path); }
    }
}
