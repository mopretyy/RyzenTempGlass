using System.Diagnostics;
using System.Linq;
using Xunit;
using RyzenTempGlass.Engine;
using RyzenTempGlass.Monitoring;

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
        using var c = new RyzenController(new AppSettings());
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
        using var c = new RyzenController(new AppSettings { RyzenAdjPath = fixture.Root }, previewOnly: true);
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
    public async Task Preview_AutonomyOnBatteryReturnsNullWithoutTouchingPower()
    {
        using var c = new RyzenController(new AppSettings(), previewOnly: true);
        Assert.Null(await c.ApplyAutonomyOnBatteryIfNeededAsync());
        Assert.Null(c.ActiveProfile);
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
        using var c = new RyzenController(new AppSettings());
        var result = await c.ApplyProfileAsync("4");
        Assert.False(result.Success);
        Assert.False(c.IsBusy);
        Assert.Null(c.ActiveProfile);
    }

    [Fact]
    public async Task Timeout_ClearsBusyBeforeFinalNotification_AndStopsWaiting()
    {
        var (services, paths, _) = TestEngine.Create("timeout", applyDelay: TimeSpan.FromMilliseconds(1500));
        using var c = TestEngine.CreateController(services, paths, timeout: TimeSpan.FromMilliseconds(250));
        bool? busyAtCompletion = null;
        c.ProfileApplied += _ => busyAtCompletion = c.IsBusy;
        var result = await c.ApplyProfileAsync("1");
        Assert.False(result.Success);
        Assert.Contains("не ответил", result.Detail);
        Assert.False(c.IsBusy);
        Assert.True(c.LastApplyMilliseconds >= 0);
        Assert.Null(c.BusyKey);
        Assert.Equal(false, busyAtCompletion);
    }

    [Fact]
    public async Task EngineFailure_CannotBecomeSuccess()
    {
        var (services, paths, _) = TestEngine.Create("failure");
        var power = new RecordingPowerCfg(services.Power)
        {
            OnSetActive = _ => throw new EngineException("powercfg failed")
        };
        services = TestEngine.With(services, power: power);
        using var c = TestEngine.CreateController(services, paths);
        var result = await c.ApplyProfileAsync("2");
        Assert.False(result.Success);
        Assert.Equal("ERROR", result.Status);
        Assert.Contains("Windows settings failed", result.Detail);
        Assert.Null(c.ActiveProfile);
    }

    [Fact]
    public async Task ApplyProfileAsync_WhileBusy_RetargetsImmediatelyAndRunsLatest()
    {
        var (services, paths, fs) = TestEngine.Create("busy", applyDelay: TimeSpan.FromMilliseconds(300));
        using var c = TestEngine.CreateController(services, paths);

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

        var log = (fs.ReadAllText(paths.LogPath) ?? "").Replace("\r\n", "\n");
        var keys = log.Split('\n').Where(l => l.StartsWith("Profile key=")).ToList();
        Assert.Equal(2, keys.Count);
        Assert.StartsWith("Profile key=1;", keys[0]);
        Assert.StartsWith("Profile key=3;", keys[1]);
    }

    [Fact]
    public async Task KillProcessAsync_TerminatesSpawnedProcessAndRefreshesMonitor()
    {
        using var process = StartSleeper();
        var (services, paths, _) = TestEngine.Create("kill");
        using var c = TestEngine.CreateController(services, paths);

        ProcessKillResult result = await c.KillProcessAsync(process.Id);

        Assert.True(result.Success);
        Assert.Equal("Процесс завершён", result.Detail);
        Assert.True(process.WaitForExit(2000));
        Assert.NotNull(c.Monitor);
        Assert.NotSame(MonitorSnapshot.Empty, c.Monitor!.Snapshot);
        Assert.NotEmpty(c.Monitor.Snapshot.Processes);
    }

    [Fact]
    public async Task KillProcessAsync_RejectsSelfSystemAndMissingPids()
    {
        var (services, paths, _) = TestEngine.Create("kill-guards");
        using var c = TestEngine.CreateController(services, paths);

        ProcessKillResult self = await c.KillProcessAsync(Environment.ProcessId);
        Assert.False(self.Success);
        Assert.Contains("само приложение", self.Detail);

        ProcessKillResult system = await c.KillProcessAsync(4);
        Assert.False(system.Success);
        Assert.Contains("Системный процесс", system.Detail);

        ProcessKillResult missing = await c.KillProcessAsync(FindMissingPid());
        Assert.True(missing.Success);
        Assert.Equal("Процесс уже завершён", missing.Detail);
    }

    [Fact]
    public async Task KillProcessAsync_Preview_DoesNotTerminateProcess()
    {
        using var process = StartSleeper();
        try
        {
            using var c = new RyzenController(new AppSettings(), previewOnly: true);

            ProcessKillResult result = await c.KillProcessAsync(process.Id);

            Assert.False(result.Success);
            Assert.Contains("Просмотр", result.Detail);
            await Task.Delay(150);
            Assert.False(process.HasExited);
        }
        finally
        {
            if (!process.HasExited) process.Kill();
        }
    }

    static Process StartSleeper()
    {
        string ping = Path.Combine(Environment.SystemDirectory, "ping.exe");
        var info = new ProcessStartInfo(ping, "-n 60 127.0.0.1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        return Process.Start(info)!;
    }

    static int FindMissingPid()
    {
        for (int pid = 50000; pid < 60000; pid++)
        {
            try
            {
                using var existing = Process.GetProcessById(pid);
            }
            catch (ArgumentException)
            {
                return pid;
            }
            catch (InvalidOperationException)
            {
                return pid;
            }
        }
        throw new InvalidOperationException("Не найден свободный PID для теста.");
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
