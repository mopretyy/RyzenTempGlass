using System;
using System.IO;
using System.Threading.Tasks;
using Xunit;
using RyzenTempGlass.Engine;

namespace RyzenTempGlass.Tests;

public class CoreTests
{
    [Fact]
    public void AppSettings_RoundTrip_PreservesValues()
    {
        var tmp = Path.Combine(Path.GetTempPath(), $"rtg-test-{Guid.NewGuid():N}", "settings.json");
        try
        {
            var settings = new AppSettings
            {
                RyzenAdjPath = @"C:\Tools\RyzenAdj",
                WidgetEnabled = false,
                WidgetOpacity = 72,
                WidgetMaterial = "smoke",
                WidgetX = 120,
                WidgetY = 240
            };

            settings.Save(tmp);
            var loaded = AppSettings.Load(tmp);

            Assert.Equal(@"C:\Tools\RyzenAdj", loaded.RyzenAdjPath);
            Assert.False(loaded.WidgetEnabled);
            Assert.Equal(72, loaded.WidgetOpacity);
            Assert.Equal("smoke", loaded.WidgetMaterial);
            Assert.Equal(120, loaded.WidgetX);
            Assert.Equal(240, loaded.WidgetY);
        }
        finally
        {
            var dir = Path.GetDirectoryName(tmp);
            if (dir != null && Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ResolvePaths_HandlesBothRootAndClassicFolder()
    {
        var root = new AppSettings { RyzenAdjPath = @"D:\App\RyzenAdj" };
        var (app1, classic1) = root.ResolvePaths();
        Assert.Equal(@"D:\App\RyzenAdj", app1);
        Assert.Equal(Path.Combine(@"D:\App\RyzenAdj", "Ryzen Control Classic"), classic1);

        var classic = new AppSettings { RyzenAdjPath = @"D:\App\RyzenAdj\Ryzen Control Classic" };
        var (app2, classic2) = classic.ResolvePaths();
        Assert.Equal(@"D:\App\RyzenAdj", app2);
        Assert.Equal(@"D:\App\RyzenAdj\Ryzen Control Classic", classic2);
    }

    [Fact]
    public void ParseActiveSchemeGuid_ExtractsGuid()
    {
        var output = "Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)";
        Assert.Equal("381b4222-f694-41f0-9685-ff5bb260df2e", RyzenController.ParseActiveSchemeGuid(output));
        Assert.Null(RyzenController.ParseActiveSchemeGuid("invalid output"));
    }

    [Fact]
    public void MatchLastResultLog_UsesNewestMatchingEntry()
    {
        var lines = new[]
        {
            "Profile key=1; scheme=11111111-1111-1111-1111-111111111111",
            "Profile key=3; scheme=22222222-2222-2222-2222-222222222222",
            "Profile key=2; scheme=11111111-1111-1111-1111-111111111111"
        };

        Assert.Equal("2", RyzenController.MatchLastResultLog(lines, "11111111-1111-1111-1111-111111111111"));
        Assert.Equal("3", RyzenController.MatchLastResultLog(lines, "22222222-2222-2222-2222-222222222222"));
        Assert.Null(RyzenController.MatchLastResultLog(lines, "99999999-9999-9999-9999-999999999999"));
    }

    [Fact]
    public void ParseApplyResultJson_HandlesActiveAndRestored()
    {
        var active = RyzenController.ParseApplyResultJson(
            "{\"Status\":\"ACTIVE\",\"Detail\":\"OK\",\"BrightnessWarning\":false}",
            "2",
            null);
        Assert.True(active.Success);
        Assert.Equal("2", active.ActiveKey);

        var restored = RyzenController.ParseApplyResultJson(
            "{\"Status\":\"RESTORED\",\"Detail\":\"Restored\",\"BrightnessWarning\":true}",
            "R",
            "2");
        Assert.True(restored.Success);
        Assert.Null(restored.ActiveKey);
        Assert.True(restored.BrightnessWarning);
    }

    [Fact]
    public async Task ApplyProfileAsync_ReturnsClearErrorWhenEngineUnavailable()
    {
        var (services, paths, _) = TestEngine.Create("unavailable");
        services = TestEngine.With(services, ryzenAdj: new FakeRyzenAdj(services.RyzenAdj, available: false));
        using var controller = TestEngine.CreateController(services, paths);

        var res = await controller.ApplyProfileAsync("1");
        Assert.False(res.Success);
        Assert.Equal("ERROR", res.Status);
        Assert.Contains("ryzenadj", res.Detail, StringComparison.OrdinalIgnoreCase);
    }
}
