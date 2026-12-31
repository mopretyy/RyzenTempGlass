using System;
using System.IO;

namespace RyzenTempGlass.Engine;

public sealed class EnginePaths
{
    public const string DefaultLegacyRoot = @"D:\App\RyzenAdj";
    public const string BatteryPlanName = "Ryzen - Battery";

    public string RootDirectory { get; }
    public string LegacyRoot { get; }

    public string EngineDirectory => Path.Combine(RootDirectory, "engine");
    public string StatePath => Path.Combine(RootDirectory, "state.json");
    public string ModesPath => Path.Combine(RootDirectory, "modes.json");
    public string LogPath => Path.Combine(RootDirectory, "engine.log");
    public string LenovoStatePath => Path.Combine(RootDirectory, "lenovo.state");
    public string LockPath => Path.Combine(RootDirectory, "engine.lock");
    public string MigrationMarkerPath => Path.Combine(RootDirectory, "migrated.json");

    public string LegacyStatePath => Path.Combine(LegacyRoot, "RyzenBattery.state.json");
    public string LegacyProfileConfigPath => Path.Combine(LegacyRoot, "RyzenProfile.config.json");
    public string LegacyEnabledPath => Path.Combine(LegacyRoot, "RyzenProfile.enabled");
    public string LegacyClassicRoot => Path.Combine(LegacyRoot, "Ryzen Control Classic");
    public string LegacyLenovoStatePath => Path.Combine(LegacyClassicRoot, "Lenovo Quiet.state");
    public string LegacyLogPath => Path.Combine(LegacyClassicRoot, "Ryzen Last Result.log");

    public EnginePaths(string? rootDirectory = null, string? legacyRoot = null)
    {
        RootDirectory = string.IsNullOrWhiteSpace(rootDirectory) ? DefaultRoot : rootDirectory;
        LegacyRoot = string.IsNullOrWhiteSpace(legacyRoot) ? DefaultLegacyRoot : legacyRoot;
    }

    public static string DefaultRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RyzenTemp");
}
