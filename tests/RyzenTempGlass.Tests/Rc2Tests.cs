using System.Drawing;
using Xunit;

namespace RyzenTempGlass.Tests;

public class Rc2Tests
{
    [Fact]
    public void LoadPolicy_RequiresSustainedLoadAndCoolDown_NeverTouchesProfileOrPreference()
    {
        var p = new WidgetResourcePolicy();
        Assert.False(p.Update(90, false, true));
        Assert.False(p.Update(90, false, true));
        Assert.True(p.Update(90, false, true));
        Assert.True(p.Update(60, false, true));
        Assert.True(p.Update(30, false, true));
        Assert.True(p.Update(30, false, true));
        Assert.False(p.Update(30, false, true));
        Assert.True(p.Update(null, true, true)); // A game need not saturate every CPU core.
        Assert.True(p.Update(null, false, true)); // Unknown CPU is not a safe resume signal.
        Assert.False(p.Update(100, true, false)); // User can opt out.
    }

    [Fact]
    public void LoadPolicy_SpikeCannotHideWidget()
    {
        var p = new WidgetResourcePolicy();
        foreach (var cpu in new[] { 80d, 20, 90, 85, 20, 80, 25 })
            Assert.False(p.Update(cpu, false, true));
    }

    [Fact]
    public void LoadPreference_DefaultAndPersistence()
    {
        var file = Path.GetTempFileName();
        try
        {
            Assert.True(new AppSettings().PauseWidgetUnderLoad);
            var s = new AppSettings { PauseWidgetUnderLoad = false };
            s.Save(file);
            Assert.False(AppSettings.Load(file).PauseWidgetUnderLoad);
            File.WriteAllText(file, "{}");
            Assert.True(AppSettings.Load(file).PauseWidgetUnderLoad);
        }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("3")]
    [InlineData("R")]
    [InlineData(null)]
    public void EveryWidgetLabelFitsWithoutEllipsis(string? key)
    {
        using var image = new Bitmap(324, 60);
        using var graphics = Graphics.FromImage(image);
        using var title = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var subtitle = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
        Assert.True(graphics.MeasureString(DesktopWidgetForm.WidgetModeLabel(key), title).Width <= 100);
        Assert.True(graphics.MeasureString("Ryzen Temp", subtitle).Width <= 100);
        Assert.True(graphics.MeasureString("Применяем", subtitle).Width <= 100);
    }
}
