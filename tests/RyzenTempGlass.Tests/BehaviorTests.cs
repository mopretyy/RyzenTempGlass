using System.Diagnostics;
using Xunit;

namespace RyzenTempGlass.Tests;

public class BehaviorTests
{
    [Fact]
    public void NewCapsule_DefaultsToApprovedTopLeft_WithoutOverridingSavedPosition()
    {
        var area = System.Windows.Forms.Screen.PrimaryScreen!.WorkingArea;
        var s = new AppSettings();
        Assert.Equal(new System.Drawing.Point(area.Left + 40, area.Top + 40),
            s.GetSafeWidgetLocation(new System.Drawing.Size(324, 60)));
        s.WidgetX = area.Left + 100; s.WidgetY = area.Top + 100;
        Assert.Equal(new System.Drawing.Point(area.Left + 100, area.Top + 100),
            s.GetSafeWidgetLocation(new System.Drawing.Size(324, 60)));
    }
    [Fact]
    public void DetectedExternalPowerPlan_ClearsStaleProfileWithoutApplyingAnything()
    {
        const string oldPlan = "11111111-1111-1111-1111-111111111111";
        const string newPlan = "22222222-2222-2222-2222-222222222222";
        var c = new RyzenController(new AppSettings());
        string[] log = [$"Profile key=2; scheme={oldPlan}"];
        c.RestoreDetectedProfile(oldPlan, null, log);
        Assert.Equal("2", c.ActiveProfile);
        c.RestoreDetectedProfile(null, null, log);
        Assert.Equal("2", c.ActiveProfile); // A read failure is not a changed plan.
        c.RestoreDetectedProfile(newPlan, null, log);
        Assert.Null(c.ActiveProfile);
        c.RestoreDetectedProfile(newPlan, $$"""{"BatteryPlan":"{{newPlan}}"}""", log);
        Assert.Equal("0", c.ActiveProfile);
    }

    [Fact]
    public async Task Preview_BlocksAllProfilesBeforeScriptOrPowercfg()
    {
        using var fixture = new ScriptFixture();
        var marker = Path.Combine(fixture.Root, "should-not-exist.txt");
        fixture.Script($"Set-Content -LiteralPath '{marker.Replace("'", "''")}' -Value 'unsafe'");
        var c = new RyzenController(new AppSettings { RyzenAdjPath = fixture.Root }, previewOnly: true);
        c.RestoreActiveProfile();
        foreach (var key in new[] { "0", "1", "2", "3", "R" })
        {
            var result = await c.ApplyProfileAsync(key);
            Assert.False(result.Success);
            Assert.Equal("PREVIEW", result.Status);
        }
        Assert.False(File.Exists(marker));
        Assert.Null(c.ActiveProfile);
        Assert.False(c.IsBusy);
    }

    [Fact]
    public void V4Appearance_DefaultsValidationAndPersistence()
    {
        var file = Path.GetTempFileName();
        try
        {
            var s = new AppSettings { WidgetStyle = "invalid", WidgetScale = 999, MenuTint = "pink", CustomColor = "<bad>" };
            s.NormalizeAppearance();
            Assert.Equal("wallpaper-glass", s.WidgetStyle);
            Assert.True(s.SmartTransparency);
            Assert.Equal(100, s.WidgetScale);
            Assert.Equal("wallpaper", s.MenuTint);
            Assert.Equal("#982ed8", s.CustomColor);
            foreach (var style in new[] { "wallpaper-glass", "clear-glass", "frost", "black", "black-tint", "buttons" })
            {
                s.WidgetStyle = style;
                s.WidgetLabel = false; s.WidgetLocked = true; s.WidgetScale = 120;
                s.Save(file);
                var loaded = AppSettings.Load(file);
                Assert.Equal(style, loaded.WidgetStyle);
                Assert.False(loaded.WidgetLabel); Assert.True(loaded.WidgetLocked);
                Assert.Equal(120, loaded.WidgetScale);
            }
        }
        finally { File.Delete(file); }
    }
    [Theory]
    [InlineData(-100, "unknown", 25, "crystal")]
    [InlineData(400, "smoke", 90, "smoke")]
    [InlineData(65, "frost", 65, "frost")]
    public void Appearance_ClampsAndValidates(int opacity, string material, int expectedOpacity, string expectedMaterial)
    {
        var s = new AppSettings { WidgetOpacity = opacity, WidgetMaterial = material };
        s.NormalizeAppearance();
        Assert.Equal(expectedOpacity, s.WidgetOpacity);
        Assert.Equal(expectedMaterial, s.WidgetMaterial);
    }

    [Fact]
    public void LegacyTopMost_IsIgnored_AndNeverWrittenBack()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, """{"WidgetTopMost":true,"WidgetOpacity":500,"WidgetMaterial":"other"}""");
            var s = AppSettings.Load(file);
            Assert.Equal(90, s.WidgetOpacity);
            Assert.Equal("crystal", s.WidgetMaterial);
            s.Save(file);
            Assert.DoesNotContain("WidgetTopMost", File.ReadAllText(file));
        }
        finally { File.Delete(file); }
    }

    [Fact]
    public void CorruptSettings_FallBackWithoutCrash()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "{invalid");
            Assert.Equal(62, AppSettings.Load(file).WidgetOpacity);
        }
        finally { File.Delete(file); }
    }

    [Theory]
    [InlineData("broken")]
    [InlineData("""{"Status":"ERROR","Detail":"Отказ"}""")]
    public void FailedResponse_DoesNotChangeActiveProfile(string json)
    {
        var result = RyzenController.ParseApplyResultJson(json, "3", "1");
        Assert.False(result.Success);
        Assert.Equal("1", result.ActiveKey);
    }

    [Fact]
    public async Task UnknownProfile_IsRejectedBeforeLaunchingAnything()
    {
        var c = new RyzenController(new AppSettings());
        var result = await c.ApplyProfileAsync("4");
        Assert.False(result.Success);
        Assert.False(c.IsBusy);
        Assert.Null(c.ActiveProfile);
    }

    [Fact]
    public async Task Timeout_ClearsBusyBeforeFinalNotification_AndKillsProcess()
    {
        using var fixture = new ScriptFixture();
        var pidPath = Path.Combine(fixture.Root, "pid.txt");
        fixture.Script($"$PID | Set-Content -LiteralPath '{pidPath.Replace("'", "''")}'\nStart-Sleep -Seconds 30");
        var c = new RyzenController(new AppSettings { RyzenAdjPath = fixture.Root }, TimeSpan.FromSeconds(2));
        bool? busyAtCompletion = null;
        c.ProfileApplied += _ => busyAtCompletion = c.IsBusy;
        var result = await c.ApplyProfileAsync("1");
        Assert.False(result.Success);
        Assert.Contains("не ответил", result.Detail);
        Assert.False(c.IsBusy);
        Assert.True(c.LastApplyMilliseconds >= 0);
        Assert.Null(c.BusyKey);
        Assert.Equal(false, busyAtCompletion);
        if (File.Exists(pidPath))
        {
            int pid = int.Parse(File.ReadAllText(pidPath).Trim());
            await Task.Delay(250);
            Assert.DoesNotContain(Process.GetProcesses(), p => p.Id == pid && !p.HasExited);
        }
    }

    [Fact]
    public async Task NonZeroExit_CannotBecomeSuccessEvenWithActiveJson()
    {
        using var fixture = new ScriptFixture();
        fixture.Script("""'{"Status":"ACTIVE","Detail":"OK"}' | Set-Content -LiteralPath $ResultPath; exit 5""");
        var c = new RyzenController(new AppSettings { RyzenAdjPath = fixture.Root });
        var result = await c.ApplyProfileAsync("2");
        Assert.False(result.Success);
        Assert.Contains("exitCode=5", result.Detail);
        Assert.Null(c.ActiveProfile);
    }

    [Fact]
    public async Task ApplyProfileAsync_WhileBusy_RetargetsImmediatelyAndRunsLatest()
    {
        using var fixture = new ScriptFixture();
        var logPath = Path.Combine(fixture.Root, "calls.log");
        fixture.Script($$"""
            Add-Content -LiteralPath '{{logPath.Replace("'", "''")}}' -Value $ApplyProfile
            Start-Sleep -Milliseconds 350
            '{"Status":"ACTIVE","Detail":"OK"}' | Set-Content -LiteralPath $ResultPath
            """);
        var c = new RyzenController(new AppSettings { RyzenAdjPath = fixture.Root });

        var t1 = c.ApplyProfileAsync("1");
        await Task.Delay(80);
        Assert.True(c.IsBusy);
        Assert.Equal("1", c.BusyKey);

        var t2 = c.ApplyProfileAsync("2");
        Assert.Equal("2", c.BusyKey);

        var t3 = c.ApplyProfileAsync("3");
        Assert.Equal("3", c.BusyKey);

        var results = await Task.WhenAll(t1, t2, t3);
        Assert.Equal("SUPERSEDED", results[1].Status);
        Assert.True(results[2].Success);
        Assert.Equal("3", c.ActiveProfile);
        Assert.False(c.IsBusy);
        Assert.Null(c.BusyKey);

        var calls = File.ReadAllLines(logPath);
        Assert.Equal(new[] { "1", "3" }, calls);
    }

    sealed class ScriptFixture : IDisposable
    {
        public string Root { get; } = Path.Combine(Path.GetTempPath(), "rtg-tests-" + Guid.NewGuid().ToString("N"));
        public void Script(string body)
        {
            var classic = Path.Combine(Root, "Ryzen Control Classic");
            Directory.CreateDirectory(classic);
            File.WriteAllText(Path.Combine(classic, "Ryzen Temp Menu.ps1"),
                "param([string]$ApplyProfile,[string]$ResultPath)\n" + body);
        }
        public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
    }
}
