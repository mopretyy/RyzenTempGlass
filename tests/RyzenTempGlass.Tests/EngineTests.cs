using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using RyzenTempGlass.Engine;
using Xunit;

namespace RyzenTempGlass.Tests;

public class EngineTests
{
    const string BasePlan = TestEngine.BasePlan;
    const string OtherPlan = "11111111-1111-1111-1111-111111111111";

    static string LogText(EnginePaths paths, MemoryFileSystem fs) =>
        (fs.ReadAllText(paths.LogPath) ?? "").Replace("\r\n", "\n");

    static string[] LogLines(EnginePaths paths, MemoryFileSystem fs) =>
        LogText(paths, fs).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    static EngineServices Quiet(EngineServices services) => TestEngine.With(services, sleep: _ => { });

    [Fact]
    public void RyzenAdjInfo_ParsesLegacyTableAndConfirmsLimits()
    {
        const string output = """
            CPU Family: Renoir
            SMU BIOS Interface Version: 17
            Version: v0.19.0 
            PM Table Version: 370003
            |        Name         |   Value   |     Parameter      |
            |---------------------|-----------|--------------------|
            | STAPM LIMIT         |    18.000 | stapm-limit        |
            | STAPM VALUE         |    14.077 |                    |
            | PPT LIMIT FAST      |    22.000 | fast-limit         |
            | PPT VALUE FAST      |    11.694 |                    |
            | PPT LIMIT SLOW      |    18.000 | slow-limit         |
            | PPT VALUE SLOW      |    17.231 |                    |
            | THM LIMIT CORE      |    60.000 | tctl-temp          |
            | THM VALUE CORE      |    54.558 |                    |
            """;
        var info = RyzenAdjInfo.Parse(output);
        Assert.Equal(18m, info.StapmLimit);
        Assert.Equal(22m, info.FastLimit);
        Assert.Equal(18m, info.SlowLimit);
        Assert.Equal(60m, info.TctlTemp);
        Assert.Equal(1, info.TctlRowCount);
        Assert.True(info.ConfirmsTctl(60));
        Assert.False(info.ConfirmsTctl(59));
        Assert.True(info.ConfirmsStapm(18));
        Assert.False(info.ConfirmsStapm(15));
        Assert.True(info.ConfirmsFast(22));
        Assert.True(info.ConfirmsSlow(18));
        Assert.False(info.ConfirmsFast(21));
        Assert.False(info.ConfirmsSlow(17));
    }

    [Fact]
    public void RyzenAdjInfo_DuplicateOrMissingTctlIsUnconfirmed()
    {
        var duplicate = RyzenAdjInfo.Parse("""
            | THM LIMIT CORE      |    60.000 | tctl-temp          |
            | THM LIMIT CORE      |    60.000 | tctl-temp          |
            """);
        Assert.Equal(2, duplicate.TctlRowCount);
        Assert.False(duplicate.ConfirmsTctl(60));

        var missing = RyzenAdjInfo.Parse("| STAPM LIMIT | 15.000 | stapm-limit |");
        Assert.Null(missing.TctlTemp);
        Assert.Equal(0, missing.TctlRowCount);
        Assert.False(missing.ConfirmsTctl(60));
    }

    [Fact]
    public void RyzenAdjInfo_AcceptsAlternateFastSlowNames()
    {
        var info = RyzenAdjInfo.Parse("""
            | STAPM LIMIT         |    15.000 | stapm-limit |
            | FAST LIMIT          |    18.000 | fast-limit  |
            | SLOW LIMIT          |    15.000 | slow-limit  |
            | THM LIMIT CORE      |    75.000 | tctl-temp   |
            """);
        Assert.Equal(18m, info.FastLimit);
        Assert.Equal(15m, info.SlowLimit);
        Assert.True(info.ConfirmsTctl(75));
    }

    [Fact]
    public void BinaryProvisioner_ExtractsAllEmbeddedBinaries()
    {
        var paths = TestEngine.CreatePaths("binaries");
        var fs = new MemoryFileSystem();
        var assembly = typeof(BinaryProvisioner).Assembly;
        foreach (var name in BinaryProvisioner.FileNames)
        {
            using var stream = assembly.GetManifestResourceStream(BinaryProvisioner.ResourcePrefix + name);
            Assert.NotNull(stream);
        }
        var extracted = BinaryProvisioner.ExtractAll(paths.EngineDirectory, fs);
        Assert.Equal(BinaryProvisioner.FileNames.Count, extracted.Count);
        foreach (var name in BinaryProvisioner.FileNames)
        {
            var path = Path.Combine(paths.EngineDirectory, name);
            var bytes = fs.ReadAllBytes(path);
            Assert.NotNull(bytes);
            using var stream = assembly.GetManifestResourceStream(BinaryProvisioner.ResourcePrefix + name)!;
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            Assert.Equal(memory.ToArray(), bytes);
        }
        BinaryProvisioner.ExtractAll(paths.EngineDirectory, fs);
        foreach (var name in BinaryProvisioner.FileNames)
            Assert.NotNull(fs.ReadAllBytes(Path.Combine(paths.EngineDirectory, name)));
    }

    [Fact]
    public void ModeConfig_DefaultsMatchLegacyBehaviour()
    {
        var config = ModeConfig.CreateDefault();
        Assert.Equal(5, config.GetInt("modes.0.CpuMinPercentDc"));
        Assert.Equal(30, config.GetInt("modes.0.CpuMaxPercentDc"));
        Assert.Equal(100, config.GetInt("modes.0.CpuMaxPercentAc"));
        Assert.Equal(0, config.GetInt("modes.0.BoostModeDc"));
        Assert.Equal(2, config.GetInt("modes.0.BoostModeAc"));
        Assert.Equal(100, config.GetInt("modes.0.EppDc"));
        Assert.Equal(100, config.GetInt("modes.0.EnergySaverBrightnessDc"));
        Assert.Equal(100, config.GetInt("modes.0.EnergySaverBatteryThresholdDc"));
        Assert.Equal(120, config.GetInt("modes.0.DisplayIdleSecondsDc"));
        Assert.Equal(2, config.GetInt("modes.0.WifiPowerSavingDc"));
        Assert.Equal(2, config.GetInt("modes.0.PcieAspmDc"));
        Assert.Equal(1, config.GetInt("modes.0.UsbSelectiveSuspendDc"));
        Assert.Equal(1, config.GetInt("modes.0.EnergySaverPolicyDc"));
        Assert.Equal(0, config.GetInt("modes.0.AmdPowerPlayDc"));
        Assert.Equal(10, config.GetInt("modes.0.MinCoresDc"));
        Assert.Equal(20, config.GetInt("modes.0.IdleDemoteDc"));
        Assert.Equal(40, config.GetInt("modes.0.IdlePromoteDc"));
        Assert.Equal(100, config.GetInt("modes.0.NvmeIdleTimeoutDc"));
        Assert.Equal(50, config.GetInt("modes.0.DiskIdleTimeoutA"));
        Assert.Equal(1000, config.GetInt("modes.0.DiskIdleTimeoutB"));
        Assert.Equal(100, config.GetInt("modes.0.DiskIdleTimeoutC"));
        Assert.Equal(8000, config.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(8500, config.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(8000, config.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, ModeConfig.CurrentVersion);
        Assert.Equal(ModeConfig.CurrentVersion, config.GetInt("version"));
        Assert.Equal(10000, config.GetInt("modes.0.HwinfoSensorIntervalMs"));
        Assert.Equal(10, config.GetInt("modes.0.HwinfoEcScanRate"));
        Assert.Equal(0, config.GetInt("modes.0.HwinfoGpuI2C"));
        Assert.Equal(0, config.GetInt("modes.0.HwinfoGpuI2CNvapi"));
        Assert.True(config.GetBool("modes.0.HwinfoRestart"));
        Assert.True(config.GetBool("modes.0.GpuPrefsEnabled"));
        Assert.True(config.GetBool("modes.0.LenovoQuietEnabled"));
        Assert.True(config.GetBool("modes.0.ChromeSpeechEnabled"));

        Assert.Equal(60, config.GetInt("modes.1.TemperatureC"));
        Assert.Equal(50, config.GetInt("modes.1.CpuMaxPercent"));
        Assert.Equal(0, config.GetInt("modes.1.BoostMode"));
        Assert.Equal(18000, config.GetNullableInt("modes.1.StapmLimitMw"));
        Assert.Equal(22000, config.GetNullableInt("modes.1.FastLimitMw"));
        Assert.Equal(18000, config.GetNullableInt("modes.1.SlowLimitMw"));
        Assert.Equal(60, config.GetNullableInt("modes.1.TctlTempC"));

        Assert.Equal(75, config.GetInt("modes.2.TemperatureC"));
        Assert.Equal(100, config.GetInt("modes.2.CpuMaxPercent"));
        Assert.Equal(2, config.GetInt("modes.2.BoostMode"));
        Assert.Null(config.GetNullableInt("modes.2.StapmLimitMw"));
        Assert.Null(config.GetNullableInt("modes.2.FastLimitMw"));
        Assert.Null(config.GetNullableInt("modes.2.SlowLimitMw"));
        Assert.Equal(75, config.GetNullableInt("modes.2.TctlTempC"));

        Assert.Equal(95, config.GetInt("modes.3.TemperatureC"));
        Assert.Equal(100, config.GetInt("modes.3.CpuMaxPercent"));
        Assert.Equal(2, config.GetInt("modes.3.BoostMode"));
        Assert.Equal(45000, config.GetNullableInt("modes.3.StapmLimitMw"));
        Assert.Equal(54000, config.GetNullableInt("modes.3.FastLimitMw"));
        Assert.Equal(45000, config.GetNullableInt("modes.3.SlowLimitMw"));
        Assert.Equal(95, config.GetNullableInt("modes.3.TctlTempC"));

        Assert.True(config.ApplyTemperatureProfileOnAc);
        Assert.Equal("2", config.SavedProfileKey);
    }

    [Fact]
    public void ModeConfig_SchemaCoversEveryEditableField()
    {
        var config = ModeConfig.CreateDefault();
        var schema = config.BuildSchema();
        Assert.True(schema.Count >= 50);
        var paths = new HashSet<string>();
        foreach (var node in schema)
        {
            var item = Assert.IsType<JsonObject>(node);
            foreach (var field in new[] { "path", "label", "unit", "min", "max", "step", "group", "type" })
                Assert.True(item.ContainsKey(field), "missing field " + field);
            var path = item["path"]!.GetValue<string>();
            Assert.True(paths.Add(path), "duplicate schema path " + path);
            Assert.True(config.HasPath(path), "schema path missing in defaults: " + path);
            Assert.False(string.IsNullOrWhiteSpace(item["label"]!.GetValue<string>()));
            Assert.False(string.IsNullOrWhiteSpace(item["group"]!.GetValue<string>()));
            Assert.Contains(item["type"]!.GetValue<string>(), new[] { "number", "bool" });
            Assert.True(ModeConfig.AsInt(item["min"]) != null);
            Assert.True(ModeConfig.AsInt(item["max"]) != null);
            Assert.True(ModeConfig.AsInt(item["step"]) != null);
        }
        foreach (var required in new[]
        {
            "modes.0.CpuMaxPercentDc", "modes.0.StapmLimitMw", "modes.0.HwinfoSensorIntervalMs",
            "modes.0.GpuPrefsEnabled", "modes.1.TemperatureC", "modes.1.TctlTempC", "modes.2.StapmLimitMw",
            "modes.3.FastLimitMw", "startup.applyTemperatureProfileOnAc"
        })
            Assert.Contains(required, paths);
    }

    [Fact]
    public void ModeConfig_SetValueClampsValidatesAndSyncsTemperature()
    {
        var config = ModeConfig.CreateDefault();
        Assert.True(config.SetValue("modes.1.CpuMaxPercent", 500));
        Assert.Equal(100, config.GetInt("modes.1.CpuMaxPercent"));
        Assert.True(config.SetValue("modes.1.TemperatureC", 20));
        Assert.Equal(40, config.GetInt("modes.1.TemperatureC"));
        Assert.Equal(40, config.GetInt("modes.1.TctlTempC"));

        Assert.True(config.SetValue("modes.2.TemperatureC", 70));
        Assert.Equal(70, config.GetInt("modes.2.TctlTempC"));
        Assert.True(config.SetValue("modes.2.TctlTempC", 80));
        Assert.True(config.SetValue("modes.2.TemperatureC", 72));
        Assert.Equal(80, config.GetInt("modes.2.TctlTempC"));
        Assert.True(config.SetValue("modes.2.TctlTempC", 72));
        Assert.True(config.SetValue("modes.2.TemperatureC", 73));
        Assert.Equal(73, config.GetInt("modes.2.TctlTempC"));

        Assert.True(config.SetValue("modes.1.StapmLimitMw", null));
        Assert.Null(config.GetNullableInt("modes.1.StapmLimitMw"));
        Assert.False(config.SetValue("modes.0.CpuMaxPercentDc", null));
        Assert.True(config.SetValue("modes.0.GpuPrefsEnabled", false));
        Assert.False(config.GetBool("modes.0.GpuPrefsEnabled"));
        Assert.True(config.SetValue("modes.0.GpuPrefsEnabled", "true"));
        Assert.True(config.GetBool("modes.0.GpuPrefsEnabled"));
        Assert.True(config.SetValue("modes.0.CpuMaxPercentDc", "45"));
        Assert.Equal(45, config.GetInt("modes.0.CpuMaxPercentDc"));

        Assert.False(config.SetValue("modes.0.Unknown", 1));
        Assert.False(config.SetValue("modes.0.CpuMaxPercentDc", "abc"));
        Assert.False(config.SetValue("startup.savedProfileKey", "1"));
    }

    [Fact]
    public void ModeConfig_SaveLoadRoundtripAndMergeDefaults()
    {
        var fs = new MemoryFileSystem();
        var path = @"C:\sim\modes.json";
        var config = ModeConfig.CreateDefault();
        config.SetValue("modes.1.TemperatureC", 62);
        config.SetValue("modes.0.GpuPrefsEnabled", false);
        config.SetValue("startup.applyTemperatureProfileOnAc", false);
        config.SetSavedProfileKey("3");
        config.Save(fs, path);

        var loaded = ModeConfig.Load(fs, path);
        Assert.Equal(62, loaded.GetInt("modes.1.TemperatureC"));
        Assert.Equal(62, loaded.GetInt("modes.1.TctlTempC"));
        Assert.False(loaded.GetBool("modes.0.GpuPrefsEnabled"));
        Assert.False(loaded.ApplyTemperatureProfileOnAc);
        Assert.Equal("3", loaded.SavedProfileKey);
        Assert.Equal(5, loaded.GetInt("modes.0.CpuMinPercentDc"));

        fs.WriteAllText(path, """{"modes":{"1":{"TemperatureC":66}},"startup":{"savedProfileKey":"9"}}""");
        var merged = ModeConfig.Load(fs, path);
        Assert.Equal(66, merged.GetInt("modes.1.TemperatureC"));
        Assert.Equal(50, merged.GetInt("modes.1.CpuMaxPercent"));
        Assert.Equal("2", merged.SavedProfileKey);
        Assert.Equal(8000, merged.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(8500, merged.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(8000, merged.GetInt("modes.0.SlowLimitMw"));

        fs.WriteAllText(path, "{broken");
        var corrupt = ModeConfig.Load(fs, path);
        Assert.Equal(60, corrupt.GetInt("modes.1.TemperatureC"));

        var missing = ModeConfig.Load(fs, @"C:\sim\missing.json");
        Assert.Equal(75, missing.GetInt("modes.2.TemperatureC"));
    }

    [Fact]
    public void ModeConfig_MigratesV1OldAutonomyDefaultsToV3Limits()
    {
        var fs = new MemoryFileSystem();
        var path = @"C:\sim\modes.json";
        fs.WriteAllText(path, """{"version":1,"modes":{"0":{"StapmLimitMw":15000,"FastLimitMw":18000,"SlowLimitMw":15000,"CpuMaxPercentDc":30,"EppDc":100}}}""");

        var migrated = ModeConfig.Load(fs, path);

        Assert.Equal(8000, migrated.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(8500, migrated.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(8000, migrated.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(30, migrated.GetInt("modes.0.CpuMaxPercentDc"));
        Assert.Equal(100, migrated.GetInt("modes.0.EppDc"));
        Assert.Equal(ModeConfig.CurrentVersion, migrated.GetInt("version"));
        Assert.Equal(3, migrated.GetInt("version"));

        var persisted = Assert.IsType<JsonObject>(JsonNode.Parse(fs.ReadAllText(path)!));
        Assert.Equal(3, ModeConfig.AsInt(persisted["version"]));
        Assert.Equal(8000, ModeConfig.AsInt(persisted["modes"]!["0"]!["StapmLimitMw"]));
        Assert.Equal(8500, ModeConfig.AsInt(persisted["modes"]!["0"]!["FastLimitMw"]));
        Assert.Equal(8000, ModeConfig.AsInt(persisted["modes"]!["0"]!["SlowLimitMw"]));

        var reloaded = ModeConfig.Load(fs, path);
        Assert.Equal(8000, reloaded.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(8500, reloaded.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(8000, reloaded.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, reloaded.GetInt("version"));
    }

    [Fact]
    public void ModeConfig_MigratesV2OldAutonomyDefaultsToV3Limits()
    {
        var fs = new MemoryFileSystem();
        var path = @"C:\sim\modes.json";
        fs.WriteAllText(path, """{"version":2,"modes":{"0":{"StapmLimitMw":9000,"FastLimitMw":10000,"SlowLimitMw":9000,"CpuMaxPercentDc":30,"EppDc":100}}}""");

        var migrated = ModeConfig.Load(fs, path);

        Assert.Equal(8000, migrated.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(8500, migrated.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(8000, migrated.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(30, migrated.GetInt("modes.0.CpuMaxPercentDc"));
        Assert.Equal(100, migrated.GetInt("modes.0.EppDc"));
        Assert.Equal(ModeConfig.CurrentVersion, migrated.GetInt("version"));
        Assert.Equal(3, migrated.GetInt("version"));

        var persisted = Assert.IsType<JsonObject>(JsonNode.Parse(fs.ReadAllText(path)!));
        Assert.Equal(3, ModeConfig.AsInt(persisted["version"]));
        Assert.Equal(8000, ModeConfig.AsInt(persisted["modes"]!["0"]!["StapmLimitMw"]));
        Assert.Equal(8500, ModeConfig.AsInt(persisted["modes"]!["0"]!["FastLimitMw"]));
        Assert.Equal(8000, ModeConfig.AsInt(persisted["modes"]!["0"]!["SlowLimitMw"]));

        var reloaded = ModeConfig.Load(fs, path);
        Assert.Equal(8000, reloaded.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(8500, reloaded.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(8000, reloaded.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, reloaded.GetInt("version"));
    }

    [Fact]
    public void ModeConfig_MigrationKeepsCustomValuesAndOnlyReplacesOldDefaults()
    {
        var fs = new MemoryFileSystem();
        var path = @"C:\sim\modes.json";
        fs.WriteAllText(path, """{"version":1,"modes":{"0":{"StapmLimitMw":12000,"FastLimitMw":18000,"SlowLimitMw":14000}}}""");

        var mixedV1 = ModeConfig.Load(fs, path);

        Assert.Equal(12000, mixedV1.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(8500, mixedV1.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(14000, mixedV1.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, mixedV1.GetInt("version"));

        fs.WriteAllText(path, """{"version":1,"modes":{"0":{"StapmLimitMw":12000,"FastLimitMw":16000,"SlowLimitMw":14000}}}""");
        var customV1 = ModeConfig.Load(fs, path);
        Assert.Equal(12000, customV1.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(16000, customV1.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(14000, customV1.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, customV1.GetInt("version"));

        fs.WriteAllText(path, """{"version":2,"modes":{"0":{"StapmLimitMw":12000,"FastLimitMw":10000,"SlowLimitMw":14000}}}""");
        var mixedV2 = ModeConfig.Load(fs, path);
        Assert.Equal(12000, mixedV2.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(8500, mixedV2.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(14000, mixedV2.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, mixedV2.GetInt("version"));

        fs.WriteAllText(path, """{"version":2,"modes":{"0":{"StapmLimitMw":12000,"FastLimitMw":13000,"SlowLimitMw":14000}}}""");
        var customV2 = ModeConfig.Load(fs, path);
        Assert.Equal(12000, customV2.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(13000, customV2.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(14000, customV2.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, customV2.GetInt("version"));
    }

    [Fact]
    public void ModeConfig_V2ValuesEqualToV1DefaultsAreKeptAndVersionBumpedToV3()
    {
        var fs = new MemoryFileSystem();
        var path = @"C:\sim\modes.json";
        fs.WriteAllText(path, """{"version":2,"modes":{"0":{"StapmLimitMw":15000,"FastLimitMw":18000,"SlowLimitMw":15000}}}""");

        var loaded = ModeConfig.Load(fs, path);

        Assert.Equal(15000, loaded.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(18000, loaded.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(15000, loaded.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, loaded.GetInt("version"));

        var persisted = Assert.IsType<JsonObject>(JsonNode.Parse(fs.ReadAllText(path)!));
        Assert.Equal(3, ModeConfig.AsInt(persisted["version"]));
        Assert.Equal(15000, ModeConfig.AsInt(persisted["modes"]!["0"]!["StapmLimitMw"]));
        Assert.Equal(18000, ModeConfig.AsInt(persisted["modes"]!["0"]!["FastLimitMw"]));
        Assert.Equal(15000, ModeConfig.AsInt(persisted["modes"]!["0"]!["SlowLimitMw"]));
    }

    [Fact]
    public void ModeConfig_Version3FileIsNotMigrated()
    {
        var fs = new MemoryFileSystem();
        var path = @"C:\sim\modes.json";
        var raw = """{"version":3,"modes":{"0":{"StapmLimitMw":9000,"FastLimitMw":10000,"SlowLimitMw":9000}}}""";
        fs.WriteAllText(path, raw);

        var loaded = ModeConfig.Load(fs, path);

        Assert.Equal(9000, loaded.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(10000, loaded.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(9000, loaded.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, loaded.GetInt("version"));
        Assert.Equal(raw, fs.ReadAllText(path));
    }

    [Fact]
    public void ModeConfig_CustomLimitsRoundtripSaveLoad()
    {
        var fs = new MemoryFileSystem();
        var path = @"C:\sim\modes.json";
        var config = ModeConfig.CreateDefault();
        Assert.True(config.SetValue("modes.0.StapmLimitMw", 7000));
        Assert.True(config.SetValue("modes.0.FastLimitMw", 7500));
        Assert.True(config.SetValue("modes.0.SlowLimitMw", 7000));
        config.Save(fs, path);

        var loaded = ModeConfig.Load(fs, path);

        Assert.Equal(7000, loaded.GetInt("modes.0.StapmLimitMw"));
        Assert.Equal(7500, loaded.GetInt("modes.0.FastLimitMw"));
        Assert.Equal(7000, loaded.GetInt("modes.0.SlowLimitMw"));
        Assert.Equal(3, loaded.GetInt("version"));
        Assert.Equal(30, loaded.GetInt("modes.0.CpuMaxPercentDc"));
        Assert.Equal(100, loaded.GetInt("modes.0.EppDc"));
    }

    [Fact]
    public void LegacyMigration_ImportsFilesAndDisablesOnlyOldTaskOnce()
    {
        var (services, paths, fs) = TestEngine.Create("migrate");
        fs.WriteAllText(paths.LegacyStatePath, $$"""{"PreviousPlan":"{{OtherPlan}}","BatteryPlan":"{{BasePlan}}"}""");
        fs.WriteAllText(paths.LegacyProfileConfigPath, """{"Enabled":true,"Temperature":60}""");
        fs.WriteAllText(paths.LegacyLenovoStatePath, "2");
        fs.WriteAllText(paths.LegacyLogPath, $"Profile key=2; scheme={OtherPlan}\n");
        var tasks = new FakeScheduledTasks();
        tasks.Existing.Add(@"\RyzenProfile");
        tasks.Enabled.Add(@"\RyzenProfile");
        tasks.Existing.Add(@"\Ryzen Temp");
        tasks.Enabled.Add(@"\Ryzen Temp");
        services = TestEngine.With(services, scheduledTasks: tasks);
        var modes = ModeConfig.CreateDefault();

        var result = LegacyMigration.Run(services, paths, modes);

        Assert.False(result.AlreadyMigrated);
        Assert.True(result.StateImported);
        Assert.True(result.ModesImported);
        Assert.True(result.LenovoStateImported);
        Assert.True(result.LogImported);
        Assert.True(result.LegacyTaskDisabled);
        Assert.True(fs.FileExists(paths.StatePath));
        Assert.Equal("2", fs.ReadAllText(paths.LenovoStatePath));
        Assert.Equal("1", modes.SavedProfileKey);
        Assert.True(fs.FileExists(paths.ModesPath));
        Assert.Contains($"Profile key=2; scheme={OtherPlan}", LogText(paths, fs));
        Assert.Equal(new[] { @"\RyzenProfile" }, tasks.Disabled);
        Assert.Contains(@"\Ryzen Temp", tasks.Enabled);
        Assert.True(fs.FileExists(paths.MigrationMarkerPath));

        var second = LegacyMigration.Run(services, paths, modes);
        Assert.True(second.AlreadyMigrated);
        Assert.Single(tasks.Disabled);
    }

    [Theory]
    [InlineData("""{"Temperature":60}""", 60)]
    [InlineData("""{"Temperature":"75"}""", 75)]
    [InlineData("""{"Temperature":95.0}""", 95)]
    [InlineData("""{"Temperature":80}""", 80)]
    [InlineData("broken", null)]
    public void LegacyMigration_ParsesLegacyTemperature(string json, int? expected)
    {
        Assert.Equal(expected, LegacyMigration.ParseLegacyTemperature(json));
    }

    [Fact]
    public void DryRun_AllModesPlanCommandsWithoutSideEffects()
    {
        var (inner, paths, fs) = TestEngine.Create("dryrun");
        var journal = new List<string>();
        var services = DryRunServices.Wrap(Quiet(inner), journal);
        var engine = new ProfileEngine(services, paths);

        var autonomy = engine.Apply("0");
        Assert.True(autonomy.Success);
        Assert.Equal("ACTIVE", autonomy.Status);
        Assert.Equal("0", autonomy.ActiveKey);
        Assert.Contains(journal, l => l.StartsWith("powercfg /duplicatescheme "));
        Assert.Contains(journal, l => l.Contains("powercfg /changename ") && l.Contains("\"Ryzen - Battery\""));
        Assert.Contains(journal, l => l.Contains("powercfg /setdcvalueindex") && l.Contains("SUB_PROCESSOR PROCTHROTTLEMAX 30"));
        Assert.Contains(journal, l => l == "ryzenadj --stapm-limit=8000 --fast-limit=8500 --slow-limit=8000");
        Assert.Contains(journal, l => l == "lenovo SmartFanMode=1");
        Assert.Contains(journal, l => l == "chrome speech stop SODA");
        Assert.False(fs.FileExists(paths.StatePath));
        Assert.False(fs.FileExists(paths.LogPath));
        Assert.Equal(BasePlan, inner.Power.GetActivePlan());
        Assert.Equal(2, inner.Lenovo.GetSmartFanMode());

        journal.Clear();
        var profile = engine.Apply("1");
        Assert.True(profile.Success);
        Assert.Equal(0, profile.Code);
        Assert.Equal("1", profile.ActiveKey);
        Assert.Contains(journal, l => l == "powercfg /setacvalueindex SCHEME_CURRENT SUB_PROCESSOR PROCTHROTTLEMAX 50");
        Assert.Contains(journal, l => l == "powercfg /setdcvalueindex SCHEME_CURRENT SUB_PROCESSOR PERFBOOSTMODE 0");
        Assert.Contains(journal, l => l == "ryzenadj --stapm-limit=18000 --fast-limit=22000 --slow-limit=18000 --tctl-temp=60");
        Assert.Contains(journal, l => l.StartsWith("fs append ") && l.Contains("engine.log"));
        Assert.False(fs.FileExists(paths.StatePath));
        Assert.Equal(BasePlan, inner.Power.GetActivePlan());
        Assert.Equal(2, inner.Lenovo.GetSmartFanMode());
    }

    [Fact]
    public void DryRun_RestorePlansPowerLenovoAndCleanup()
    {
        var (inner, paths, fs) = TestEngine.Create("dryrun-restore");
        fs.WriteAllText(paths.StatePath, $$"""{"PreviousPlan":"{{OtherPlan}}","BatteryPlan":"{{BasePlan}}"}""");
        fs.WriteAllText(paths.LenovoStatePath, "2");
        var lenovo = new FakeLenovo { Mode = 1 };
        inner = TestEngine.With(inner, lenovo: lenovo);
        var journal = new List<string>();
        var services = DryRunServices.Wrap(Quiet(inner), journal);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("R");

        Assert.True(result.Success);
        Assert.Equal("RESTORED", result.Status);
        Assert.Null(result.ActiveKey);
        Assert.Contains(journal, l => l == $"powercfg /setactive {OtherPlan}");
        Assert.Contains(journal, l => l == $"powercfg /delete {BasePlan}");
        Assert.Contains(journal, l => l == "lenovo SmartFanMode=2");
        Assert.Contains(journal, l => l.StartsWith("fs delete ") && l.Contains("state.json"));
        Assert.True(fs.FileExists(paths.StatePath));
        Assert.Equal(BasePlan, inner.Power.GetActivePlan());
        Assert.Equal(1, inner.Lenovo.GetSmartFanMode());
    }

    [Fact]
    public void Profile1_AppliesQuietSettingsAndConfirmsTctl()
    {
        var (services, paths, fs) = TestEngine.Create("p1");
        var power = new RecordingPowerCfg(services.Power);
        var adj = new RecordingRyzenAdj(services.RyzenAdj);
        services = TestEngine.With(Quiet(services), power: power, ryzenAdj: adj);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.True(result.Success);
        Assert.Equal("ACTIVE", result.Status);
        Assert.Equal("1", result.ActiveKey);
        Assert.Equal("Профиль применён.", result.Detail);
        Assert.Equal(0, result.Code);
        Assert.Contains((true, "SCHEME_CURRENT", "SUB_PROCESSOR", "PROCTHROTTLEMAX", 50), power.Values);
        Assert.Contains((false, "SCHEME_CURRENT", "SUB_PROCESSOR", "PROCTHROTTLEMAX", 50), power.Values);
        Assert.Contains((true, "SCHEME_CURRENT", "SUB_PROCESSOR", "PERFBOOSTMODE", 0), power.Values);
        Assert.Contains((false, "SCHEME_CURRENT", "SUB_PROCESSOR", "PERFBOOSTMODE", 0), power.Values);
        Assert.Equal(new[] { "--stapm-limit=18000", "--fast-limit=22000", "--slow-limit=18000", "--tctl-temp=60" }, adj.Calls[0]);
        Assert.Equal(new[] { "--info" }, adj.Calls[1]);
        var lines = LogLines(paths, fs);
        Assert.Contains("WindowsCoolMode=Applied", lines);
        Assert.Contains("CPU maximum=50% PERFBOOSTMODE=0 (AC and DC)", lines);
        Assert.Contains("CoreTemperatureLimitConfirmed=60", lines);
        Assert.Contains("StapmLimitConfirmed=18000", lines);
        Assert.Contains("FastLimitConfirmed=22000", lines);
        Assert.Contains("SlowLimitConfirmed=18000", lines);
        Assert.Contains($"Profile key=1; scheme={BasePlan}", lines);
        Assert.Contains("Brightness unchanged at 50%.", lines);
        var modes = ModeConfig.Load(fs, paths.ModesPath);
        Assert.Equal("1", modes.SavedProfileKey);
    }

    [Fact]
    public void Profile2_AppliesBalancedWithoutPowerLimits()
    {
        var (services, paths, fs) = TestEngine.Create("p2");
        var adj = new RecordingRyzenAdj(services.RyzenAdj);
        services = TestEngine.With(Quiet(services), ryzenAdj: adj);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("2");

        Assert.True(result.Success);
        Assert.Equal(0, result.Code);
        Assert.Equal("2", result.ActiveKey);
        Assert.Equal(new[] { "--tctl-temp=75" }, adj.Calls[0]);
        var lines = LogLines(paths, fs);
        Assert.Contains("WindowsBalancedMode=Applied", lines);
        Assert.Contains("CPU maximum=100% PERFBOOSTMODE=2 (AC and DC)", lines);
        Assert.Contains("CoreTemperatureLimitConfirmed=75", lines);
        Assert.Contains($"Profile key=2; scheme={BasePlan}", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("StapmLimitConfirmed="));
        Assert.Equal("2", ModeConfig.Load(fs, paths.ModesPath).SavedProfileKey);
    }

    [Fact]
    public void Profile3_AppliesTurboLimitsAndConfirms()
    {
        var (services, paths, fs) = TestEngine.Create("p3");
        var adj = new RecordingRyzenAdj(services.RyzenAdj);
        services = TestEngine.With(Quiet(services), ryzenAdj: adj);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("3");

        Assert.True(result.Success);
        Assert.Equal(0, result.Code);
        Assert.Equal("3", result.ActiveKey);
        Assert.Equal(new[] { "--stapm-limit=45000", "--fast-limit=54000", "--slow-limit=45000", "--tctl-temp=95" }, adj.Calls[0]);
        var lines = LogLines(paths, fs);
        Assert.Contains("WindowsTurboMode=Applied", lines);
        Assert.Contains("CoreTemperatureLimitConfirmed=95", lines);
        Assert.Contains("StapmLimitConfirmed=45000", lines);
        Assert.Contains("FastLimitConfirmed=54000", lines);
        Assert.Contains("SlowLimitConfirmed=45000", lines);
        Assert.Contains($"Profile key=3; scheme={BasePlan}", lines);
    }

    [Fact]
    public void Autonomy_CreatesBatteryPlanAndAppliesAllSettings()
    {
        var (services, paths, fs) = TestEngine.Create("auto");
        var power = new RecordingPowerCfg(services.Power)
        {
            QuerySchemeOutput = "Power Setting GUID: " + BatteryMode.AmdPowerPlay + " (AMD PowerPlay)"
        };
        var lenovo = new FakeLenovo { Mode = 2 };
        var hwinfo = new FakeHwinfo { IniPath = @"C:\HWiNFO64.INI" };
        hwinfo.Values["SensorInterval"] = "2000";
        hwinfo.Values["EcScanRate"] = "1";
        hwinfo.Values["GPUI2C"] = "1";
        hwinfo.Values["GPUI2CNVAPI"] = "1";
        var gpu = new FakeGpuPrefs();
        gpu.RunningPaths.Add(@"C:\Program Files\Google\Chrome\Application\chrome.exe");
        var chrome = new RecordingChromeSpeech();
        services = TestEngine.With(Quiet(services), power: power, lenovo: lenovo, hwinfo: hwinfo, gpuPrefs: gpu, chromeSpeech: chrome);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("0");

        Assert.True(result.Success);
        Assert.Equal("ACTIVE", result.Status);
        Assert.Equal("0", result.ActiveKey);
        Assert.Equal(0, result.Code);
        var state = EngineState.Load(fs, paths.StatePath);
        Assert.NotNull(state);
        Assert.Equal(BasePlan, state!.PreviousPlan);
        Assert.NotNull(state.BatteryPlan);
        Assert.NotEqual(BasePlan, state.BatteryPlan);
        Assert.Equal(state.BatteryPlan, power.Active.Last());
        Assert.Equal(state.BatteryPlan, services.Power.GetActivePlan());
        Assert.Contains((state.BatteryPlan!, "Ryzen - Battery"), power.Renamed);
        Assert.Contains((false, state.BatteryPlan!, "SUB_PROCESSOR", "PROCTHROTTLEMIN", 5), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_PROCESSOR", "PROCTHROTTLEMAX", 30), power.Values);
        Assert.Contains((true, state.BatteryPlan!, "SUB_PROCESSOR", "PROCTHROTTLEMAX", 100), power.Values);
        Assert.Contains((true, state.BatteryPlan!, "SUB_PROCESSOR", "PERFBOOSTMODE", 2), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_PROCESSOR", "PERFBOOSTMODE", 0), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_PROCESSOR", "PERFEPP", 100), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_ENERGYSAVER", "ESBRIGHTNESS", 100), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_ENERGYSAVER", "ESBATTTHRESHOLD", 100), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_VIDEO", "VIDEOIDLE", 120), power.Values);
        Assert.Contains((false, state.BatteryPlan!, BatteryMode.WifiSubGroup, BatteryMode.WifiSetting, 2), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_PCIEXPRESS", "ASPM", 2), power.Values);
        Assert.Contains((false, state.BatteryPlan!, BatteryMode.UsbSubGroup, BatteryMode.UsbSetting, 1), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_ENERGYSAVER", "ESPOLICY", 1), power.Values);
        Assert.Contains((false, state.BatteryPlan!, BatteryMode.AmdPowerGroup, BatteryMode.AmdPowerPlay, 0), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_PROCESSOR", "CPMINCORES", 10), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_PROCESSOR", "IDLEDEMOTE", 20), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_PROCESSOR", "IDLEPROMOTE", 40), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_DISK", "NVMEPRIMARYIDLETIMEOUT", 100), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_DISK", BatteryMode.DiskIdleA, 50), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_DISK", BatteryMode.DiskIdleB, 1000), power.Values);
        Assert.Contains((false, state.BatteryPlan!, "SUB_DISK", BatteryMode.DiskIdleC, 100), power.Values);

        var prefs = state.Json["GpuPrefs"] as JsonObject;
        Assert.NotNull(prefs);
        Assert.True(prefs!.ContainsKey(@"C:\Program Files\Google\Chrome\Application\chrome.exe"));
        Assert.Null(prefs[@"C:\Program Files\Google\Chrome\Application\chrome.exe"]);
        Assert.Equal("GpuPreference=1;", gpu.Values[@"C:\Program Files\Google\Chrome\Application\chrome.exe"]);
        Assert.Equal("2000", state.GetString("HwinfoSensorInterval"));
        Assert.Equal("1", state.GetString("HwinfoEcScanRate"));
        Assert.Equal("1", state.GetString("HwinfoGpuI2C"));
        Assert.Equal("1", state.GetString("HwinfoGpuI2CNvapi"));
        Assert.Contains(("SensorInterval", "10000"), hwinfo.Writes);
        Assert.Contains(("EcScanRate", "10"), hwinfo.Writes);
        Assert.Contains(("GPUI2C", "0"), hwinfo.Writes);
        Assert.Contains(("GPUI2CNVAPI", "0"), hwinfo.Writes);
        Assert.Contains(("WakeGPUs", "0"), hwinfo.Writes);
        Assert.Contains(("WakeGPUsExt", "0"), hwinfo.Writes);
        Assert.Contains(("PollSleepingGPUs", "0"), hwinfo.Writes);
        Assert.Contains(("NvmlSupport", "0"), hwinfo.Writes);
        Assert.Equal(1, hwinfo.Restarts);
        Assert.Equal(1, chrome.Calls);
        Assert.Equal(1, lenovo.Mode);
        Assert.Equal("2", fs.ReadAllText(paths.LenovoStatePath));

        var lines = LogLines(paths, fs);
        Assert.Contains("AMD PowerPlay battery optimization configured.", lines);
        Assert.Contains("RyzenAdj autonomy limits applied: STAPM 8 W, fast 8.5 W, slow 8 W.", lines);
        Assert.Contains("HWiNFO polling slowed for autonomy: 10 s global interval, EC every 10 cycles.", lines);
        Assert.Contains("Lenovo Quiet mode confirmed.", lines);
        Assert.Contains("No active Chrome SODA speech service found.", lines);
        Assert.Contains($"Profile key=0; scheme={state.BatteryPlan}", lines);
        Assert.Equal("2", ModeConfig.Load(fs, paths.ModesPath).SavedProfileKey);

        var second = engine.Apply("0");
        Assert.True(second.Success);
        Assert.Equal(state.BatteryPlan, EngineState.Load(fs, paths.StatePath)!.BatteryPlan);
        Assert.Single(power.Duplicated);
    }

    [Fact]
    public void ProfileAfterAutonomy_RestoresBatteryThenAppliesProfile()
    {
        var (services, paths, fs) = TestEngine.Create("auto-then-p1");
        var power = new RecordingPowerCfg(services.Power);
        var lenovo = new FakeLenovo { Mode = 2 };
        var hwinfo = new FakeHwinfo { IniPath = @"C:\HWiNFO64.INI" };
        hwinfo.Values["SensorInterval"] = "2000";
        hwinfo.Values["EcScanRate"] = "1";
        hwinfo.Values["GPUI2C"] = "1";
        hwinfo.Values["GPUI2CNVapi"] = "1";
        var gpu = new FakeGpuPrefs();
        gpu.RunningPaths.Add(@"C:\chrome.exe");
        services = TestEngine.With(Quiet(services), power: power, lenovo: lenovo, hwinfo: hwinfo, gpuPrefs: gpu);
        var engine = new ProfileEngine(services, paths);

        var autonomy = engine.Apply("0");
        Assert.True(autonomy.Success);
        var batteryPlan = EngineState.Load(fs, paths.StatePath)!.BatteryPlan!;
        var linesBefore = LogLines(paths, fs).Length;

        var profile = engine.Apply("1");

        Assert.True(profile.Success);
        Assert.Equal("1", profile.ActiveKey);
        Assert.Equal(0, profile.Code);
        Assert.Equal(BasePlan, services.Power.GetActivePlan());
        Assert.Contains(batteryPlan, power.Deleted);
        Assert.False(fs.FileExists(paths.StatePath));
        Assert.False(fs.FileExists(paths.LenovoStatePath));
        Assert.Equal(2, lenovo.Mode);
        Assert.Equal("2000", hwinfo.Values["SensorInterval"]);
        Assert.Equal("1", hwinfo.Values["EcScanRate"]);
        Assert.Equal(2, hwinfo.Restarts);
        Assert.Contains(@"C:\chrome.exe", gpu.Removed);
        Assert.False(gpu.Values.ContainsKey(@"C:\chrome.exe"));
        var lines = LogLines(paths, fs).Skip(linesBefore).ToArray();
        Assert.Contains($"Autonomy plan removed. Active Windows plan: {BasePlan}", lines);
        Assert.Contains("HWiNFO polling restored.", lines);
        Assert.Contains("Previous Lenovo mode restored.", lines);
        Assert.Contains("WindowsCoolMode=Applied", lines);
        Assert.Contains($"Profile key=1; scheme={BasePlan}", lines);
    }

    [Fact]
    public void Restore_RestoresPreviousPlanAndRemovesBattery()
    {
        var (services, paths, fs) = TestEngine.Create("restore");
        var power = new RecordingPowerCfg(services.Power);
        var lenovo = new FakeLenovo { Mode = 2 };
        services = TestEngine.With(Quiet(services), power: power, lenovo: lenovo);
        var engine = new ProfileEngine(services, paths);

        Assert.True(engine.Apply("0").Success);
        var batteryPlan = EngineState.Load(fs, paths.StatePath)!.BatteryPlan!;

        var result = engine.Apply("R");

        Assert.True(result.Success);
        Assert.Equal("RESTORED", result.Status);
        Assert.Null(result.ActiveKey);
        Assert.Equal("Предыдущий план восстановлен.", result.Detail);
        Assert.Equal(0, result.Code);
        Assert.Equal(BasePlan, services.Power.GetActivePlan());
        Assert.Contains(batteryPlan, power.Deleted);
        Assert.False(fs.FileExists(paths.StatePath));
        Assert.False(fs.FileExists(paths.LenovoStatePath));
        Assert.Equal(2, lenovo.Mode);
        var lines = LogLines(paths, fs);
        Assert.Contains($"Profile key=R; scheme={BasePlan}", lines);
        Assert.Contains($"Autonomy plan removed. Active Windows plan: {BasePlan}", lines);
    }

    [Fact]
    public void Restore_WhenNothingActive_SucceedsWithoutTouchingPower()
    {
        var (services, paths, fs) = TestEngine.Create("restore-empty");
        var power = new RecordingPowerCfg(services.Power);
        services = TestEngine.With(Quiet(services), power: power);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("R");

        Assert.True(result.Success);
        Assert.Equal("RESTORED", result.Status);
        Assert.Null(result.ActiveKey);
        Assert.Equal(0, result.Code);
        Assert.Empty(power.Deleted);
        Assert.DoesNotContain(power.Active, p => p != "SCHEME_CURRENT");
        Assert.Contains($"Profile key=R; scheme={BasePlan}", LogLines(paths, fs));
    }

    [Fact]
    public void Autonomy_LenovoUnconfirmedStillActivatesWithWarning()
    {
        var (services, paths, fs) = TestEngine.Create("auto-lenovo-fail");
        var lenovo = new FakeLenovo { FailGet = true };
        services = TestEngine.With(Quiet(services), lenovo: lenovo);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("0");

        Assert.True(result.Success);
        Assert.Equal("ACTIVE", result.Status);
        Assert.Equal(3, result.Code);
        Assert.Equal("Режим Lenovo не подтверждён.", result.Detail);
        Assert.Equal("0", result.ActiveKey);
        Assert.Contains("Lenovo firmware unavailable.", LogLines(paths, fs));
        Assert.True(fs.FileExists(paths.StatePath));
    }

    [Fact]
    public void Profile_UnconfirmedTctlReturnsWarningStatus()
    {
        var (services, paths, fs) = TestEngine.Create("tctl-unconfirmed");
        services = TestEngine.With(Quiet(services), ryzenAdj: new ConstantRyzenAdj(70m));
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.True(result.Success);
        Assert.Equal("ACTIVE", result.Status);
        Assert.Equal(2, result.Code);
        Assert.Equal("Лимит температуры не подтверждён.", result.Detail);
        Assert.Equal("1", result.ActiveKey);
        var lines = LogLines(paths, fs);
        Assert.Contains("CoreTemperatureLimit=Unconfirmed", lines);
        Assert.DoesNotContain("CoreTemperatureLimitConfirmed=60", lines);
    }

    [Fact]
    public void Profile_InvalidLenovoStateAddsLenovoWarning()
    {
        var (services, paths, fs) = TestEngine.Create("lenovo-invalid");
        fs.WriteAllText(paths.LenovoStatePath, "9");
        services = Quiet(services);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.True(result.Success);
        Assert.Equal(3, result.Code);
        Assert.Equal("Режим Lenovo не подтверждён.", result.Detail);
        var lines = LogLines(paths, fs);
        Assert.Contains("Saved Lenovo mode is invalid.", lines);
        Assert.Contains("Lenovo previous mode unconfirmed.", lines);
        Assert.Contains("CoreTemperatureLimitConfirmed=60", lines);
    }

    [Fact]
    public void NonAdministrator_ReturnsErrorWithoutTouchingAnything()
    {
        var (services, paths, fs) = TestEngine.Create("nonadmin", isAdministrator: false);
        var power = new RecordingPowerCfg(services.Power);
        services = TestEngine.With(Quiet(services), power: power);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.False(result.Success);
        Assert.Equal("ERROR", result.Status);
        Assert.Equal("Для смены профиля нужны права администратора.", result.Detail);
        Assert.Null(result.ActiveKey);
        Assert.Empty(power.Values);
        Assert.DoesNotContain(LogLines(paths, fs), l => l.StartsWith("Profile key="));
        Assert.False(fs.FileExists(paths.StatePath));
    }

    [Fact]
    public void MissingRyzenAdj_ReturnsClearError()
    {
        var (services, paths, fs) = TestEngine.Create("missing-adj");
        services = TestEngine.With(Quiet(services), ryzenAdj: new FakeRyzenAdj(services.RyzenAdj, available: false));
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.False(result.Success);
        Assert.Equal("ERROR", result.Status);
        Assert.Contains("Missing ryzenadj.exe.", result.Detail);
        Assert.Null(result.ActiveKey);
        var lines = LogLines(paths, fs);
        Assert.Contains("Missing ryzenadj.exe.", lines);
        Assert.DoesNotContain(lines, l => l.StartsWith("Profile key="));
    }

    [Fact]
    public void Brightness_RestoredWhenSwitchDimmedPanel()
    {
        var (services, paths, fs) = TestEngine.Create("brightness-restore");
        var brightness = new FakeBrightness();
        var power = new RecordingPowerCfg(services.Power);
        power.OnSetActive = plan =>
        {
            if (plan == "SCHEME_CURRENT" && brightness.Panels.Count == 1)
                brightness.Panels[0] = new BrightnessPanel(brightness.Panels[0].InstanceName, 30);
        };
        services = TestEngine.With(Quiet(services), power: power, brightness: brightness);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.True(result.Success);
        Assert.False(result.BrightnessWarning);
        Assert.Contains((@"DISPLAY\SIM\1", (byte)50), brightness.SetCalls);
        Assert.Equal(50, brightness.Panels[0].CurrentBrightness);
        Assert.Contains("Brightness restored to 50%.", LogLines(paths, fs));
    }

    [Fact]
    public void Brightness_UnavailableWarnsButStillSucceeds()
    {
        var (services, paths, fs) = TestEngine.Create("brightness-unavailable");
        var brightness = new FakeBrightness { ThrowOnGet = true };
        services = TestEngine.With(Quiet(services), brightness: brightness);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.True(result.Success);
        Assert.True(result.BrightnessWarning);
        Assert.Contains("Brightness WMI failed.", LogLines(paths, fs));
        Assert.Contains($"Profile key=1; scheme={BasePlan}", LogLines(paths, fs));
    }

    [Fact]
    public void Brightness_NotConfirmedWarnsButStillSucceeds()
    {
        var (services, paths, fs) = TestEngine.Create("brightness-unconfirmed");
        var brightness = new FakeBrightness();
        var power = new RecordingPowerCfg(services.Power);
        power.OnSetActive = plan =>
        {
            if (plan == "SCHEME_CURRENT" && brightness.Panels.Count == 1)
                brightness.Panels[0] = new BrightnessPanel(brightness.Panels[0].InstanceName, 30);
        };
        brightness.IgnoreSet = true;
        services = TestEngine.With(Quiet(services), power: power, brightness: brightness);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.True(result.Success);
        Assert.True(result.BrightnessWarning);
        Assert.Contains("Windows did not confirm the restored brightness.", LogLines(paths, fs));
    }

    [Fact]
    public void Brightness_ReportedZero_TreatedAsUnavailableWithoutTouchingPlanOrConfirm()
    {
        var (services, paths, fs) = TestEngine.Create("brightness-zero");
        var brightness = new FakeBrightness();
        brightness.Panels[0] = new BrightnessPanel(brightness.Panels[0].InstanceName, 0);
        var power = new RecordingPowerCfg(services.Power);
        services = TestEngine.With(Quiet(services), power: power, brightness: brightness);
        var engine = new ProfileEngine(services, paths);

        var result = engine.Apply("1");

        Assert.True(result.Success);
        Assert.False(result.BrightnessWarning);
        Assert.DoesNotContain(power.Values, v => v.Setting == "VIDEONORMALLEVEL");
        Assert.Empty(brightness.SetCalls);
        var lines = LogLines(paths, fs);
        Assert.Contains("Brightness unavailable (display off or reported 0%).", lines);
        Assert.DoesNotContain(lines, l => l.Contains("Brightness unchanged at 0%"));
        Assert.Contains("CoreTemperatureLimitConfirmed=60", lines);
    }

    [Fact]
    public void ConfirmBrightness_NeverRestoresZero()
    {
        var (services, paths, _) = TestEngine.Create("confirm-zero");
        var brightness = new FakeBrightness();
        var power = new RecordingPowerCfg(services.Power);
        services = TestEngine.With(Quiet(services), power: power, brightness: brightness);
        var engine = new ProfileEngine(services, paths);

        var note = engine.ConfirmBrightness([new BrightnessPanel(@"DISPLAY\SIM\1", 0)]);

        Assert.Equal("Brightness unavailable (display off or reported 0%).", note);
        Assert.Empty(brightness.SetCalls);
    }

    [Fact]
    public void ConfirmBrightness_SkipsZeroAmongSavedPanels()
    {
        var (services, paths, _) = TestEngine.Create("confirm-zero-mixed");
        var brightness = new FakeBrightness();
        brightness.Panels.Clear();
        brightness.Panels.Add(new BrightnessPanel(@"DISPLAY\SIM\1", 0));
        brightness.Panels.Add(new BrightnessPanel(@"DISPLAY\SIM\2", 30));
        var power = new RecordingPowerCfg(services.Power);
        services = TestEngine.With(Quiet(services), power: power, brightness: brightness);
        var engine = new ProfileEngine(services, paths);

        var note = engine.ConfirmBrightness([
            new BrightnessPanel(@"DISPLAY\SIM\1", 0),
            new BrightnessPanel(@"DISPLAY\SIM\2", 50)
        ]);

        Assert.Equal("Brightness restored to 50%.", note);
        Assert.DoesNotContain(brightness.SetCalls, c => c.Value == 0);
        Assert.Contains((@"DISPLAY\SIM\2", (byte)50), brightness.SetCalls);
    }

    [Fact]
    public void LenovoQuiet_EnterAndLeaveRestoreOriginalMode()
    {
        var (services, paths, fs) = TestEngine.Create("lenovo");
        var lenovo = new FakeLenovo { Mode = 3 };
        services = TestEngine.With(Quiet(services), lenovo: lenovo);
        var log = new EngineLog(services.Files, paths.LogPath);
        var quiet = new LenovoQuiet(services, paths, log);

        Assert.Equal(0, quiet.Enter());
        Assert.Equal(1, lenovo.Mode);
        Assert.Equal("3", fs.ReadAllText(paths.LenovoStatePath));
        Assert.Contains("Lenovo Quiet mode confirmed.", LogText(paths, fs));

        Assert.Equal(0, quiet.Leave());
        Assert.Equal(3, lenovo.Mode);
        Assert.False(fs.FileExists(paths.LenovoStatePath));
        Assert.Contains("Previous Lenovo mode restored.", LogText(paths, fs));
    }

    [Fact]
    public void LenovoQuiet_LeavePreservesManualModeChange()
    {
        var (services, paths, fs) = TestEngine.Create("lenovo-manual");
        var lenovo = new FakeLenovo { Mode = 2 };
        services = TestEngine.With(Quiet(services), lenovo: lenovo);
        var log = new EngineLog(services.Files, paths.LogPath);
        var quiet = new LenovoQuiet(services, paths, log);

        quiet.Enter();
        lenovo.Mode = 3;
        quiet.Leave();

        Assert.Equal(3, lenovo.Mode);
        Assert.False(fs.FileExists(paths.LenovoStatePath));
        Assert.Contains("Lenovo mode was changed manually and has been preserved.", LogText(paths, fs));
    }

    [Fact]
    public void LenovoQuiet_InvalidStateThrows()
    {
        var (services, paths, fs) = TestEngine.Create("lenovo-invalid-state");
        fs.WriteAllText(paths.LenovoStatePath, "9");
        services = Quiet(services);
        var quiet = new LenovoQuiet(services, paths, new EngineLog(services.Files, paths.LogPath));

        var ex = Assert.Throws<EngineException>(() => quiet.Leave());
        Assert.Contains("Saved Lenovo mode is invalid.", ex.Message);
    }

    [Fact]
    public void LenovoQuiet_PerformanceRequiresAc()
    {
        var (services, paths, fs) = TestEngine.Create("lenovo-ac", isOnAc: false);
        var lenovo = new FakeLenovo { Mode = 1 };
        var system = new FakeSystemInfo(true, false);
        services = TestEngine.With(Quiet(services), lenovo: lenovo, system: system);
        fs.WriteAllText(paths.LenovoStatePath, "3");
        var quiet = new LenovoQuiet(services, paths, new EngineLog(services.Files, paths.LogPath));

        var ex = Assert.Throws<EngineException>(() => quiet.Leave());
        Assert.Contains("Reconnect AC", ex.Message);
        Assert.Equal(1, lenovo.Mode);
        Assert.True(fs.FileExists(paths.LenovoStatePath));
    }

    [Fact]
    public void LenovoQuiet_UnconfirmedSetThrows()
    {
        var (services, paths, fs) = TestEngine.Create("lenovo-unconfirmed");
        var lenovo = new FakeLenovo { Mode = 2, IgnoreSet = true };
        services = TestEngine.With(Quiet(services), lenovo: lenovo);
        var quiet = new LenovoQuiet(services, paths, new EngineLog(services.Files, paths.LogPath));

        var ex = Assert.Throws<EngineException>(() => quiet.Enter());
        Assert.Contains("Lenovo did not confirm the new thermal mode.", ex.Message);
        Assert.Equal("2", fs.ReadAllText(paths.LenovoStatePath));
    }

    [Fact]
    public void LenovoQuiet_StatusReportsCurrentMode()
    {
        var (services, paths, _) = TestEngine.Create("lenovo-status");
        var lenovo = new FakeLenovo { Mode = 2 };
        services = TestEngine.With(Quiet(services), lenovo: lenovo);
        var quiet = new LenovoQuiet(services, paths, new EngineLog(services.Files, paths.LogPath));
        Assert.Equal("Lenovo mode: Balance", quiet.Status());
        lenovo.Mode = 1;
        Assert.Equal("Lenovo mode: Quiet", quiet.Status());
    }

    [Fact]
    public void Autonomy_GpuPrefsSkipsExistingExplicitPreference()
    {
        var (services, paths, fs) = TestEngine.Create("gpu-prefs");
        var gpu = new FakeGpuPrefs();
        gpu.Values[@"C:\game.exe"] = "GpuPreference=2;";
        gpu.RunningPaths.Add(@"C:\chrome.exe");
        gpu.RunningPaths.Add(@"C:\game.exe");
        services = TestEngine.With(Quiet(services), gpuPrefs: gpu);
        var engine = new ProfileEngine(services, paths);

        Assert.True(engine.Apply("0").Success);
        Assert.Equal("GpuPreference=1;", gpu.Values[@"C:\chrome.exe"]);
        Assert.Equal("GpuPreference=2;", gpu.Values[@"C:\game.exe"]);
        var state = EngineState.Load(fs, paths.StatePath)!;
        var prefs = state.Json["GpuPrefs"] as JsonObject;
        Assert.NotNull(prefs);
        Assert.True(prefs!.ContainsKey(@"C:\chrome.exe"));
        Assert.False(prefs.ContainsKey(@"C:\game.exe"));

        Assert.True(engine.Apply("R").Success);
        Assert.DoesNotContain(@"C:\chrome.exe", gpu.Values.Keys);
        Assert.Equal("GpuPreference=2;", gpu.Values[@"C:\game.exe"]);
    }

    [Fact]
    public void Autonomy_MissingGpuPrefsKeyDoesNotWriteState()
    {
        var (services, paths, fs) = TestEngine.Create("gpu-prefs-missing");
        var gpu = new FakeGpuPrefs { KeyExists = false };
        gpu.RunningPaths.Add(@"C:\chrome.exe");
        services = TestEngine.With(Quiet(services), gpuPrefs: gpu);
        var engine = new ProfileEngine(services, paths);

        Assert.True(engine.Apply("0").Success);
        var state = EngineState.Load(fs, paths.StatePath)!;
        Assert.False(state.Json.ContainsKey("GpuPrefs"));
        Assert.Empty(gpu.Values);
    }

    [Fact]
    public void BatteryMode_NonAdminSavesHwinfoStateButDoesNotWriteIni()
    {
        var (services, paths, fs) = TestEngine.Create("battery-nonadmin", isAdministrator: false);
        var hwinfo = new FakeHwinfo { IniPath = @"C:\HWiNFO64.INI" };
        hwinfo.Values["SensorInterval"] = "2000";
        hwinfo.Values["EcScanRate"] = "1";
        hwinfo.Values["GPUI2C"] = "1";
        hwinfo.Values["GPUI2CNVapi"] = "1";
        var adj = new RecordingRyzenAdj(services.RyzenAdj);
        services = TestEngine.With(Quiet(services), hwinfo: hwinfo, ryzenAdj: adj);
        var log = new EngineLog(services.Files, paths.LogPath);
        var modes = ModeConfig.CreateDefault();

        new BatteryMode(services, paths, log, modes).Enable(null);

        var state = EngineState.Load(fs, paths.StatePath)!;
        Assert.Equal("2000", state.GetString("HwinfoSensorInterval"));
        Assert.Empty(hwinfo.Writes);
        Assert.Equal(0, hwinfo.Restarts);
        Assert.Empty(adj.Calls);
        var text = LogText(paths, fs);
        Assert.Contains("HWiNFO polling not changed: administrator rights are required.", text);
        Assert.Contains("RyzenAdj limits not applied: administrator rights are required.", text);
    }

    [Fact]
    public void HwinfoService_ReadsUpdatesAndRemovesIniValues()
    {
        var root = Path.Combine(Path.GetTempPath(), "rtg-hwinfo-" + Guid.NewGuid().ToString("N"));
        try
        {
            var pf = Path.Combine(root, "PF");
            var dir = Path.Combine(pf, "HWiNFO64");
            Directory.CreateDirectory(dir);
            var ini = Path.Combine(dir, "HWiNFO64.INI");
            File.WriteAllText(ini, "[Settings]\r\nSensorInterval=2000\r\nEcScanRate=1\r\n[Other]\r\nKeep=me\r\n");
            var system = new FakeSystemInfo { ProgramFiles = pf, ProgramFilesX86 = Path.Combine(root, "PF86") };
            var hwinfo = new HwinfoService(system, _ => { });

            Assert.Equal(ini, hwinfo.FindIniPath());
            Assert.Equal("2000", hwinfo.ReadValue(ini, "SensorInterval"));
            Assert.Null(hwinfo.ReadValue(ini, "Missing"));

            hwinfo.WriteValue(ini, "SensorInterval", "10000");
            hwinfo.WriteValue(ini, "NewKey", "5");
            hwinfo.WriteValue(ini, "GPUI2C", "0");
            Assert.Equal("10000", hwinfo.ReadValue(ini, "SensorInterval"));
            Assert.Equal("5", hwinfo.ReadValue(ini, "NewKey"));
            Assert.Equal("0", hwinfo.ReadValue(ini, "GPUI2C"));
            var text = File.ReadAllText(ini);
            Assert.Contains("[Other]\r\nKeep=me\r\n", text);
            Assert.DoesNotContain("SensorInterval=2000", text);

            hwinfo.WriteValue(ini, "SensorInterval", null);
            Assert.Null(hwinfo.ReadValue(ini, "SensorInterval"));
            Assert.DoesNotContain("SensorInterval=", File.ReadAllText(ini));
            Assert.Equal("1", hwinfo.ReadValue(ini, "EcScanRate"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Fact]
    public void PowerCfgAdapter_ParsesActivePlanAndBuildsCommands()
    {
        var runner = new FakeProcessRunner();
        runner.Handler = (_, args) =>
            args.Contains("/getactivescheme")
                ? new ProcessResult(0, "Power Scheme GUID: 6E59C313-D68F-4C35-B174-3C5076D221A2  (Balanced)\r\n", "")
                : args.Contains("/qh")
                    ? new ProcessResult(0, "Power Setting GUID: " + BatteryMode.AmdPowerPlay + "\r\n", "")
                    : new ProcessResult(0, "", "");
        var adapter = new PowerCfgAdapter(runner);

        Assert.Equal(BasePlan, adapter.GetActivePlan());
        Assert.Contains(BatteryMode.AmdPowerPlay, adapter.QueryScheme(BasePlan));
        adapter.SetValueIndex(true, "SCHEME_CURRENT", "SUB_PROCESSOR", "PROCTHROTTLEMAX", 50);
        adapter.SetValueIndex(false, "SCHEME_CURRENT", "SUB_PROCESSOR", "PERFBOOSTMODE", 0);
        adapter.DuplicateScheme(OtherPlan, BasePlan);
        adapter.RenameScheme(BasePlan, "Ryzen - Battery");
        adapter.SetActive(BasePlan);
        adapter.DeleteScheme(OtherPlan);
        adapter.GetPlanList();

        var calls = runner.Calls;
        Assert.Equal(9, calls.Count);
        Assert.EndsWith("powercfg.exe", calls[2].FileName, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(new[] { "/getactivescheme" }, calls[0].Arguments);
        Assert.Equal(new[] { "/qh", BasePlan }, calls[1].Arguments);
        Assert.Equal(new[] { "/setacvalueindex", "SCHEME_CURRENT", "SUB_PROCESSOR", "PROCTHROTTLEMAX", "50" }, calls[2].Arguments);
        Assert.Equal(new[] { "/setdcvalueindex", "SCHEME_CURRENT", "SUB_PROCESSOR", "PERFBOOSTMODE", "0" }, calls[3].Arguments);
        Assert.Equal(new[] { "/duplicatescheme", OtherPlan, BasePlan }, calls[4].Arguments);
        Assert.Equal(new[] { "/changename", BasePlan, "Ryzen - Battery" }, calls[5].Arguments);
        Assert.Equal(new[] { "/setactive", BasePlan }, calls[6].Arguments);
        Assert.Equal(new[] { "/delete", OtherPlan }, calls[7].Arguments);
        Assert.Equal(new[] { "/list" }, calls[8].Arguments);
    }

    [Fact]
    public void PowerCfgAdapter_ThrowsOnFailure()
    {
        var runner = new FakeProcessRunner { Handler = (_, _) => new ProcessResult(1, "denied", "") };
        var adapter = new PowerCfgAdapter(runner);
        var ex = Assert.Throws<EngineException>(() => adapter.GetActivePlan());
        Assert.Contains("power plan", ex.Message);
        var writeEx = Assert.Throws<EngineException>(() => adapter.SetActive(BasePlan));
        Assert.Contains("failed", writeEx.Message);
    }

    [Fact]
    public void ScheduledTasksService_QueriesXmlAndDisables()
    {
        var runner = new FakeProcessRunner();
        var xml = "<Task xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\"><Settings><Enabled>false</Enabled></Settings></Task>";
        runner.Handler = (_, args) =>
        {
            if (args.Contains("/XML")) return new ProcessResult(0, xml, "");
            if (args.Contains("/Change")) return new ProcessResult(0, "", "");
            return new ProcessResult(0, "ok", "");
        };
        var tasks = new ScheduledTasksService(runner);
        Assert.True(tasks.Exists(@"\RyzenProfile"));
        Assert.False(tasks.IsEnabled(@"\RyzenProfile"));
        tasks.Disable(@"\RyzenProfile");
        Assert.Contains(runner.Calls, c => c.Arguments.SequenceEqual(new[] { "/Change", "/TN", @"\RyzenProfile", "/DISABLE" }));

        runner.Handler = (_, args) => args.Contains("/Change")
            ? new ProcessResult(1, "", "denied")
            : new ProcessResult(0, xml.Replace("false", "true"), "");
        Assert.True(tasks.IsEnabled(@"\RyzenProfile"));
        Assert.Throws<EngineException>(() => tasks.Disable(@"\RyzenProfile"));
    }

    [Fact]
    public void RyzenAdjRunner_ProvisionsBinariesAndRunsFromEngineFolder()
    {
        var paths = TestEngine.CreatePaths("adj-runner");
        var fs = new MemoryFileSystem();
        var runner = new FakeProcessRunner
        {
            Handler = (_, _) => new ProcessResult(0, "out", "err")
        };
        var adj = new RyzenAdjRunner(paths, runner, fs);

        Assert.True(adj.IsAvailable);
        var result = adj.Run(["--info"]);

        Assert.Equal(0, result.ExitCode);
        Assert.Contains("out", result.Output);
        Assert.Contains("err", result.Output);
        var exe = Path.Combine(paths.EngineDirectory, "ryzenadj.exe");
        Assert.Equal(exe, runner.Calls[0].FileName);
        Assert.Equal(paths.EngineDirectory, runner.Calls[0].WorkingDirectory);
        Assert.Equal(new[] { "--info" }, runner.Calls[0].Arguments);
        foreach (var name in BinaryProvisioner.FileNames)
            Assert.True(fs.FileExists(Path.Combine(paths.EngineDirectory, name)));
    }

    [Fact]
    public void AppSettings_ScriptExistsUsesEmbeddedEngineBinaries()
    {
        var settings = new AppSettings { RyzenAdjPath = Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N")) };
        Assert.True(settings.ScriptExists());
    }

    [Fact]
    public async Task Autonomy_ModeConfigChangesApplyOnNextRun()
    {
        var (services, paths, fs) = TestEngine.Create("autonomy-config");
        var power = new RecordingPowerCfg(services.Power);
        var chrome = new RecordingChromeSpeech();
        var lenovo = new FakeLenovo { Mode = 2 };
        var hwinfo = new FakeHwinfo { IniPath = @"C:\HWiNFO64.INI" };
        services = TestEngine.With(Quiet(services), power: power, chromeSpeech: chrome, lenovo: lenovo, hwinfo: hwinfo);
        using var controller = TestEngine.CreateController(services, paths);

        controller.SetModeConfigValue("modes.0.CpuMaxPercentDc", 40);
        controller.SetModeConfigValue("modes.0.LenovoQuietEnabled", false);
        controller.SetModeConfigValue("modes.0.ChromeSpeechEnabled", false);
        controller.SetModeConfigValue("modes.0.HwinfoSensorIntervalMs", 12000);

        var result = await controller.ApplyProfileAsync("0");

        Assert.True(result.Success);
        var state = EngineState.Load(fs, paths.StatePath);
        Assert.NotNull(state);
        Assert.Contains((false, state!.BatteryPlan!, "SUB_PROCESSOR", "PROCTHROTTLEMAX", 40), power.Values);
        Assert.Equal(0, chrome.Calls);
        Assert.Equal(2, lenovo.Mode);
        Assert.Contains(("SensorInterval", "12000"), hwinfo.Writes);
        Assert.Contains("CPU maximum 40%", LogText(paths, fs));
    }

    [Fact]
    public async Task Controller_ModeConfigApiUpdatesAndAppliesNextTime()
    {
        var (services, paths, fs) = TestEngine.Create("controller-config");
        var adj = new RecordingRyzenAdj(services.RyzenAdj);
        services = TestEngine.With(Quiet(services), ryzenAdj: adj);
        using var controller = TestEngine.CreateController(services, paths);

        Assert.NotNull(controller.ModeConfigJson);
        Assert.NotNull(controller.ModeSchemaJson);
        Assert.True(controller.ModeSchemaJson!.Count >= 50);
        Assert.Equal(60, ModeConfig.AsInt(controller.ModeConfigJson!["modes"]!["1"]!["TemperatureC"]));

        controller.SetModeConfigValue("modes.1.TemperatureC", 62);
        Assert.Equal(62, ModeConfig.AsInt(controller.ModeConfigJson!["modes"]!["1"]!["TemperatureC"]));
        Assert.Equal(62, ModeConfig.AsInt(controller.ModeConfigJson!["modes"]!["1"]!["TctlTempC"]));
        var persisted = ModeConfig.Load(fs, paths.ModesPath);
        Assert.Equal(62, persisted.GetInt("modes.1.TemperatureC"));

        controller.SetModeConfigValue("modes.0.UnknownField", 1);
        Assert.Null(ModeConfig.AsInt(controller.ModeConfigJson!["modes"]!["0"]!["UnknownField"]));

        var result = await controller.ApplyProfileAsync("1");
        Assert.True(result.Success);
        Assert.Equal(62, ModeConfig.AsInt(controller.ModeConfigJson!["modes"]!["1"]!["TemperatureC"]));
        Assert.Contains("CoreTemperatureLimitConfirmed=62", LogLines(paths, fs));
    }

    [Fact]
    public async Task Controller_PreviewModeConfigStaysInMemory()
    {
        using var controller = new RyzenController(new AppSettings(), previewOnly: true);
        Assert.Null(controller.Monitor);
        Assert.Null(controller.MonitorJson);
        Assert.NotNull(controller.ModeConfigJson);
        controller.SetModeConfigValue("modes.0.GpuPrefsEnabled", false);
        Assert.False(controller.ModeConfigJson!["modes"]!["0"]!["GpuPrefsEnabled"]!.GetValue<bool>());
        var result = await controller.ApplyProfileAsync("1");
        Assert.Equal("PREVIEW", result.Status);
        Assert.False(result.Success);
    }

    [Fact]
    public void Controller_MonitorJsonAvailableOutsidePreview()
    {
        var (services, paths, _) = TestEngine.Create("controller-monitor");
        using var controller = TestEngine.CreateController(services, paths);
        Assert.NotNull(controller.Monitor);
        Assert.NotNull(controller.MonitorJson);
        var json = Assert.IsType<JsonObject>(controller.MonitorJson);
        Assert.True(json.ContainsKey("onAc"));
        Assert.True(json.ContainsKey("watts"));
        Assert.True(json.ContainsKey("battery"));
        Assert.True(json.ContainsKey("processes"));
    }

    [Fact]
    public void Controller_RestoreActiveProfileRecognizesMigratedAutonomyAndLog()
    {
        var (services, paths, fs) = TestEngine.Create("controller-restore");
        fs.WriteAllText(paths.LegacyStatePath, $$"""{"PreviousPlan":"{{OtherPlan}}","BatteryPlan":"{{BasePlan}}"}""");
        fs.WriteAllText(paths.LegacyProfileConfigPath, """{"Enabled":true,"Temperature":75}""");
        using var controller = TestEngine.CreateController(services, paths);

        controller.RestoreActiveProfile();

        Assert.Equal("0", controller.ActiveProfile);
        Assert.True(fs.FileExists(paths.StatePath));
        Assert.Equal("2", ModeConfig.Load(fs, paths.ModesPath).SavedProfileKey);

        var (services2, paths2, fs2) = TestEngine.Create("controller-restore-log");
        fs2.WriteAllText(paths2.LegacyLogPath, $"WINDOWS ACTIVE - 75 C CONFIRMED\nProfile key=2; scheme={BasePlan}\n");
        using var controller2 = TestEngine.CreateController(services2, paths2);
        controller2.RestoreActiveProfile();
        Assert.Equal("2", controller2.ActiveProfile);
    }

    [Fact]
    public async Task Controller_StartupProfileAppliesSavedProfileOnlyOnAcAndNotInAutonomy()
    {
        var (services, paths, fs) = TestEngine.Create("startup");
        var modes = ModeConfig.CreateDefault();
        modes.SetSavedProfileKey("1");
        modes.Save(fs, paths.ModesPath);
        using var controller = TestEngine.CreateController(services, paths);

        var result = await controller.ApplyStartupProfileIfNeededAsync();

        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal("1", result.ActiveKey);
        Assert.Equal("1", controller.ActiveProfile);
        Assert.Contains($"Profile key=1; scheme={BasePlan}", LogLines(paths, fs));

        var (services2, paths2, fs2) = TestEngine.Create("startup-autonomy");
        var modes2 = ModeConfig.CreateDefault();
        modes2.SetSavedProfileKey("1");
        modes2.Save(fs2, paths2.ModesPath);
        fs2.WriteAllText(paths2.StatePath, $$"""{"PreviousPlan":"{{OtherPlan}}","BatteryPlan":"{{BasePlan}}"}""");
        using var controller2 = TestEngine.CreateController(services2, paths2);
        Assert.Null(await controller2.ApplyStartupProfileIfNeededAsync());
        Assert.DoesNotContain(LogLines(paths2, fs2), l => l.StartsWith("Profile key="));

        var (services3, paths3, fs3) = TestEngine.Create("startup-dc", isOnAc: false);
        var modes3 = ModeConfig.CreateDefault();
        modes3.SetSavedProfileKey("1");
        modes3.Save(fs3, paths3.ModesPath);
        using var controller3 = TestEngine.CreateController(services3, paths3);
        Assert.Null(await controller3.ApplyStartupProfileIfNeededAsync());

        var (services4, paths4, fs4) = TestEngine.Create("startup-off");
        var modes4 = ModeConfig.CreateDefault();
        modes4.SetSavedProfileKey("1");
        modes4.SetValue("startup.applyTemperatureProfileOnAc", false);
        modes4.Save(fs4, paths4.ModesPath);
        using var controller4 = TestEngine.CreateController(services4, paths4);
        Assert.Null(await controller4.ApplyStartupProfileIfNeededAsync());
    }

    [Fact]
    public void ModeConfig_AutonomyOnBatterySettingDefaultsSchemaAndRoundtrip()
    {
        var config = ModeConfig.CreateDefault();
        Assert.True(config.ApplyAutonomyOnBattery);

        var schema = config.BuildSchema();
        var field = schema.OfType<JsonObject>().Single(f => f["path"]!.GetValue<string>() == "startup.applyAutonomyOnBattery");
        Assert.Equal("Включать «Автономию» при работе от батареи", field["label"]!.GetValue<string>());
        Assert.Equal("Запуск", field["group"]!.GetValue<string>());
        Assert.Equal("bool", field["type"]!.GetValue<string>());
        Assert.Equal(0, ModeConfig.AsInt(field["min"]));
        Assert.Equal(1, ModeConfig.AsInt(field["max"]));
        Assert.Equal(1, ModeConfig.AsInt(field["step"]));

        Assert.True(config.SetValue("startup.applyAutonomyOnBattery", false));
        Assert.False(config.ApplyAutonomyOnBattery);

        var fs = new MemoryFileSystem();
        var path = @"C:\sim\modes.json";
        config.Save(fs, path);
        var loaded = ModeConfig.Load(fs, path);
        Assert.False(loaded.ApplyAutonomyOnBattery);

        fs.WriteAllText(path, """{"version":2,"modes":{"1":{"TemperatureC":66}}}""");
        var merged = ModeConfig.Load(fs, path);
        Assert.True(merged.ApplyAutonomyOnBattery);
    }

    [Fact]
    public void AutonomyOnBattery_AppliesAutonomyWhenTemperatureProfileActive()
    {
        var (services, paths, fs) = TestEngine.Create("battery-auto", isOnAc: false);
        var power = new RecordingPowerCfg(services.Power);
        var lenovo = new FakeLenovo { Mode = 2 };
        services = TestEngine.With(Quiet(services), power: power, lenovo: lenovo);
        var engine = new ProfileEngine(services, paths);

        Assert.True(engine.Apply("1").Success);
        Assert.Equal("1", engine.DetectActiveProfile());
        Assert.Equal("1", ModeConfig.Load(fs, paths.ModesPath).SavedProfileKey);

        var result = engine.ApplyAutonomyOnBatteryIfNeeded();

        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal("ACTIVE", result.Status);
        Assert.Equal("0", result.ActiveKey);
        var state = EngineState.Load(fs, paths.StatePath);
        Assert.NotNull(state);
        Assert.Equal(state!.BatteryPlan, services.Power.GetActivePlan());
        Assert.Equal("0", engine.DetectActiveProfile());
        var lines = LogLines(paths, fs);
        Assert.Contains("Battery switch: applying autonomy.", lines);
        Assert.Contains($"Profile key=0; scheme={state.BatteryPlan}", lines);
        Assert.Equal("1", engine.Modes.SavedProfileKey);
        Assert.Equal("1", ModeConfig.Load(fs, paths.ModesPath).SavedProfileKey);
    }

    [Fact]
    public void AutonomyOnBattery_SkipsWhenAlreadyAutonomous()
    {
        var (services, paths, fs) = TestEngine.Create("battery-auto-already", isOnAc: false);
        var engine = new ProfileEngine(Quiet(services), paths);

        Assert.True(engine.Apply("0").Success);
        Assert.Equal("0", engine.DetectActiveProfile());
        var linesBefore = LogLines(paths, fs).Length;

        Assert.False(engine.ShouldApplyAutonomyOnBattery());
        Assert.Null(engine.ApplyAutonomyOnBatteryIfNeeded());

        var lines = LogLines(paths, fs).Skip(linesBefore).ToArray();
        Assert.DoesNotContain("Battery switch: applying autonomy.", lines);
    }

    [Fact]
    public void AutonomyOnBattery_SkipsWhenSettingDisabled()
    {
        var (services, paths, fs) = TestEngine.Create("battery-auto-off", isOnAc: false);
        var modes = ModeConfig.CreateDefault();
        modes.SetSavedProfileKey("1");
        Assert.True(modes.SetValue("startup.applyAutonomyOnBattery", false));
        modes.Save(fs, paths.ModesPath);
        var engine = new ProfileEngine(Quiet(services), paths);

        Assert.False(engine.ShouldApplyAutonomyOnBattery());
        Assert.Null(engine.ApplyAutonomyOnBatteryIfNeeded());
        Assert.DoesNotContain("Battery switch: applying autonomy.", LogText(paths, fs));
        Assert.False(fs.FileExists(paths.StatePath));
    }

    [Fact]
    public void AutonomyOnBattery_SkipsOnAc()
    {
        var (services, paths, fs) = TestEngine.Create("battery-auto-ac", isOnAc: true);
        var engine = new ProfileEngine(Quiet(services), paths);

        Assert.True(engine.Apply("1").Success);
        Assert.False(engine.ShouldApplyAutonomyOnBattery());
        Assert.Null(engine.ApplyAutonomyOnBatteryIfNeeded());
        Assert.DoesNotContain("Battery switch: applying autonomy.", LogText(paths, fs));
        Assert.False(fs.FileExists(paths.StatePath));
    }

    [Fact]
    public void AutonomyOnBattery_AppliesWhenNoProfileDetected()
    {
        var (services, paths, fs) = TestEngine.Create("battery-auto-fresh", isOnAc: false);
        var engine = new ProfileEngine(Quiet(services), paths);

        Assert.Null(engine.DetectActiveProfile());
        Assert.True(engine.ShouldApplyAutonomyOnBattery());
        var result = engine.ApplyAutonomyOnBatteryIfNeeded();

        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal("0", result.ActiveKey);
        Assert.Equal("0", engine.DetectActiveProfile());
        Assert.Contains("Battery switch: applying autonomy.", LogLines(paths, fs));
    }

    [Fact]
    public async Task Controller_AutonomyOnBatteryAppliesAndKeepsSavedProfileKey()
    {
        var (services, paths, fs) = TestEngine.Create("controller-battery-auto", isOnAc: false);
        var power = new RecordingPowerCfg(services.Power);
        services = TestEngine.With(Quiet(services), power: power);
        var modes = ModeConfig.CreateDefault();
        modes.SetSavedProfileKey("1");
        modes.Save(fs, paths.ModesPath);
        using var controller = TestEngine.CreateController(services, paths);

        var result = await controller.ApplyAutonomyOnBatteryIfNeededAsync();

        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal("0", result.ActiveKey);
        Assert.Equal("0", controller.ActiveProfile);
        var state = EngineState.Load(fs, paths.StatePath);
        Assert.NotNull(state);
        Assert.Equal(state!.BatteryPlan, services.Power.GetActivePlan());
        Assert.Equal("1", ModeConfig.Load(fs, paths.ModesPath).SavedProfileKey);
        Assert.Null(await controller.ApplyAutonomyOnBatteryIfNeededAsync());
    }

    [Fact]
    public void Controller_SetModeConfigAutonomyOnBatteryPersists()
    {
        var (services, paths, fs) = TestEngine.Create("controller-autonomy-setting");
        using var controller = TestEngine.CreateController(services, paths);

        Assert.True(controller.ModeConfigJson!["startup"]!["applyAutonomyOnBattery"]!.GetValue<bool>());
        Assert.Contains(controller.ModeSchemaJson!.OfType<JsonObject>(), f => f["path"]!.GetValue<string>() == "startup.applyAutonomyOnBattery");

        controller.SetModeConfigValue("startup.applyAutonomyOnBattery", false);

        Assert.False(controller.ModeConfigJson!["startup"]!["applyAutonomyOnBattery"]!.GetValue<bool>());
        Assert.False(ModeConfig.Load(fs, paths.ModesPath).ApplyAutonomyOnBattery);
    }
}
