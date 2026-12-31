using System.Drawing;
using Xunit;

namespace RyzenTempGlass.Tests;

public class Rc5LayoutTests
{
    [Theory]
    [InlineData(1880, 40, 1596, 40)]
    [InlineData(-300, 40, 0, 40)]
    [InlineData(400, -50, 400, 0)]
    [InlineData(400, 1020, 400, 980)]
    [InlineData(1880, 1020, 1596, 980)]
    [InlineData(40, 40, 40, 40)]
    [InlineData(1596, 980, 1596, 980)]
    public void FreeCapsuleIsFullyReturned(int x, int y, int expectedX, int expectedY)
    {
        var area = new Rectangle(0, 0, 1920, 1040);
        var size = new Size(324, 60);
        var point = SurfacePlacement.FreeWidget([area], size, new(x, y));
        Assert.Equal(new Point(expectedX, expectedY), point);
        Assert.True(area.Contains(new Rectangle(point, size)));
    }

    [Theory]
    [InlineData(80, true)]
    [InlineData(100, true)]
    [InlineData(120, true)]
    [InlineData(80, false)]
    [InlineData(100, false)]
    [InlineData(120, false)]
    public void ClampUsesActualCapsuleSize(int scale, bool label)
    {
        var area = new Rectangle(-1600, -900, 1600, 860);
        var size = new Size((int)Math.Round((label ? 324 : 216) * scale / 100.0),
            (int)Math.Round(60 * scale / 100.0));
        var point = SurfacePlacement.FreeWidget([area], size, new(-40, -50));
        Assert.Equal(new Point(area.Right - size.Width, area.Bottom - size.Height), point);
    }

    [Fact]
    public void FreePlacementCanMoveAcrossMonitorsAndRecoverAfterUnplug()
    {
        var left = new Rectangle(-1920, 40, 1920, 1040);
        var right = new Rectangle(0, 0, 2560, 1400);
        var size = new Size(324, 60);
        Assert.Equal(new Point(-1000, 300), SurfacePlacement.FreeWidget([left, right], size, new(-1000, 300)));
        Assert.Equal(new Point(2000, 300), SurfacePlacement.FreeWidget([left, right], size, new(2000, 300)));
        Assert.Equal(new Point(-324, 300), SurfacePlacement.FreeWidget([left, right], size, new(-200, 300)));
        Assert.Equal(new Point(0, 300), SurfacePlacement.FreeWidget([right], size, new(-1000, 300)));
        Assert.Equal(new Point(-324, 300), SurfacePlacement.FreeWidget([left], size, new(2000, 300)));
    }

    [Fact]
    public void FreePlacementChoosesNearestAreaInMonitorGap()
    {
        Rectangle[] areas = [new(-1920, 0, 1920, 1040), new(500, -900, 1280, 860)];
        Assert.Equal(new Point(500, -100),
            SurfacePlacement.FreeWidget(areas, new(324, 60), new(300, -100)));
    }

    [Fact]
    public void CapsulePrefersMonitorThatCanContainIt()
    {
        Assert.Equal(new Point(500, 40), SurfacePlacement.FreeWidget(
            [new(0, 0, 200, 100), new(500, 0, 1920, 1040)], new(324, 60), new(40, 40)));
        // An impossible physical fit must still be deterministic, not throw.
        Assert.Equal(new Point(-100, -100),
            SurfacePlacement.FreeWidget([new(-100, -100, 200, 30)], new(324, 60), new(40, 40)));
    }

    [Fact]
    public void SettingsResolverUsesFullClampNotFortyVisiblePixels()
    {
        var area = System.Windows.Forms.Screen.AllScreens.MaxBy(s => s.WorkingArea.Right)!.WorkingArea;
        var settings = new AppSettings { WidgetX = area.Right - 40, WidgetY = area.Top + 40 };
        var size = new Size(324, 60);
        var expected = new Point(area.Right - size.Width, area.Top + 40);
        Assert.Equal(expected, settings.GetSafeWidgetLocation(size));
        settings.SetFreeWidgetLocation(new Point(area.Right - 40, area.Top + 40), size);
        Assert.Equal(expected.X, settings.WidgetX);
        Assert.Equal(expected.Y, settings.WidgetY);
    }

    [Fact]
    public void HighDpiMenuGetsConstrainedViewportRatherThanDisappearing()
    {
        Assert.Equal(new Rectangle(548, 12, 720, 648),
            SurfacePlacement.MenuBounds(new(0, 0, 1280, 672), new(720, 708), Rectangle.Empty));
    }

    [Theory]
    [InlineData(100)]
    [InlineData(125)]
    [InlineData(150)]
    [InlineData(200)]
    public void MenuFitsHighDpiWithAllCapsuleCornersAndCenter(int dpiPercent)
    {
        var area = new Rectangle(-1280, 40, 1280, 672);
        var preferred = new Size(360 * dpiPercent / 100, 354 * dpiPercent / 100);
        foreach (string corner in new[] { "top-left", "top-right", "bottom-left", "bottom-right", "center" })
        {
            var point = corner == "center" ? new Point(-800, 300)
                : SurfacePlacement.Corner(area, new(324, 60), corner);
            var widget = new Rectangle(point, new Size(324, 60));
            var bounds = SurfacePlacement.MenuBounds(area, preferred, widget);
            Assert.NotNull(bounds);
            Assert.True(area.Contains(bounds.Value));
            Assert.InRange(bounds.Value.Width, 1, preferred.Width);
            Assert.InRange(bounds.Value.Height, 1, preferred.Height);
            widget.Inflate(12, 12);
            Assert.False(bounds.Value.IntersectsWith(widget));
        }
    }

    [Fact]
    public void NarrowSideGapDoesNotForceHorizontalScrollingWhenThereIsSpaceBelow()
    {
        var area = new Rectangle(0, 0, 1280, 672);
        var widget = new Rectangle(480, 300, 324, 60);
        Assert.Equal(new Rectangle(548, 372, 720, 288),
            SurfacePlacement.MenuBounds(area, new(720, 708), widget));
    }

    [Fact]
    public void MenuKeepsDefaultSizeAndTopRightPriorityWhenItFits()
    {
        var area = new Rectangle(-1920, 40, 1920, 1040);
        Assert.Equal(new Rectangle(-372, 52, 360, 354),
            SurfacePlacement.MenuBounds(area, new(360, 354), Rectangle.Empty));
        var below = SurfacePlacement.MenuBounds(area, new(360, 354), new(-324, 40, 324, 60));
        Assert.Equal(new Rectangle(-696, 52, 360, 354), below);
    }

    [Fact]
    public void MenuOnlyShrinksWhenDefaultCannotBePlaced()
    {
        var area = new Rectangle(0, 0, 1280, 672);
        var widget = new Rectangle(956, 0, 324, 60);
        Assert.Equal(new Rectangle(584, 12, 360, 354),
            SurfacePlacement.MenuBounds(area, new(360, 354), widget));
        var constrained = SurfacePlacement.MenuBounds(area, new(720, 708), widget);
        Assert.Equal(new Rectangle(224, 12, 720, 648), constrained);
        // Callers pass preferred dimensions again, so a larger monitor restores them.
        Assert.Equal(new Rectangle(1188, 12, 720, 708),
            SurfacePlacement.MenuBounds(new(0, 0, 1920, 1040), new(720, 708), Rectangle.Empty));
    }

    [Fact]
    public void MenuDoesNotShrinkForCapsuleOnAnotherMonitor()
    {
        Assert.Equal(new Rectangle(548, 12, 720, 648),
            SurfacePlacement.MenuBounds(new(0, 0, 1280, 672), new(720, 708), new(-500, 0, 324, 60)));
    }

    [Fact]
    public void TrulyUnavailableMenuSpaceNeverCoversCapsule()
    {
        Assert.Null(SurfacePlacement.MenuBounds(new(0, 0, 360, 354), new(360, 354), new(0, 0, 360, 354)));
        Assert.Null(SurfacePlacement.MenuBounds(Rectangle.Empty, new(360, 354), Rectangle.Empty));
    }

    [Fact]
    public void V7MenuSizeFitsOwnerWorkAreaAndClearsWidget()
    {
        var area = new Rectangle(0, 0, 1920, 1020);
        var menu = new Size(380, 760);
        Assert.Equal(new Rectangle(1528, 12, 380, 760), SurfacePlacement.MenuBounds(area, menu, Rectangle.Empty));
        var pinnedWidget = new Rectangle(area.Right - 324, area.Top, 324, 60);
        var clear = SurfacePlacement.MenuBounds(area, menu, pinnedWidget);
        Assert.NotNull(clear);
        Assert.True(area.Contains(clear.Value));
        var inflated = pinnedWidget;
        inflated.Inflate(12, 12);
        Assert.False(clear.Value.IntersectsWith(inflated));
        // 125% DPI on the owner's 1920×1080 display (working area 1920×1020).
        Assert.Equal(new Rectangle(area.Right - 475 - 12, 12, 475, 950),
            SurfacePlacement.MenuBounds(area, new Size(475, 950), Rectangle.Empty));
    }

    [Fact]
    public void MenuRemainsInsideWorkAreaAndClearOfCapsuleAcrossPlacementGrid()
    {
        var area = new Rectangle(-1280, -700, 1280, 672);
        foreach (int dpiPercent in new[] { 100, 125, 150, 200 })
        foreach (int width in new[] { 173, 216, 259, 324, 389 })
        for (int y = area.Top - 72; y < area.Bottom; y += 61)
        for (int x = area.Left - width; x < area.Right; x += 97)
        {
            var widget = new Rectangle(x, y, width, 72);
            var preferred = new Size(360 * dpiPercent / 100, 354 * dpiPercent / 100);
            var bounds = SurfacePlacement.MenuBounds(area, preferred, widget);
            Assert.NotNull(bounds);
            Assert.True(area.Contains(bounds.Value));
            Assert.True(bounds.Value.Width >= 280 * dpiPercent / 100);
            widget.Inflate(12, 12);
            Assert.False(bounds.Value.IntersectsWith(widget));
        }
    }
}
