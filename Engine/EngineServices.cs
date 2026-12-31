using System;
using System.Collections.Generic;
using System.Threading;

namespace RyzenTempGlass.Engine;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr);

public interface IProcessRunner
{
    ProcessResult Run(string fileName, IReadOnlyList<string> arguments, string? workingDirectory = null, int timeoutMs = 30000);
}

public interface IPowerCfg
{
    string GetActivePlan();
    string GetPlanList();
    string QueryScheme(string plan);
    void DuplicateScheme(string source, string destination);
    void RenameScheme(string plan, string name);
    void SetActive(string plan);
    void SetValueIndex(bool ac, string plan, string subGroup, string setting, int value);
    void DeleteScheme(string plan);
}

public sealed record RyzenAdjResult(int ExitCode, string Output);

public interface IRyzenAdj
{
    bool IsAvailable { get; }
    RyzenAdjResult Run(IReadOnlyList<string> arguments);
}

public sealed record BrightnessPanel(string InstanceName, byte CurrentBrightness);

public interface IBrightness
{
    IReadOnlyList<BrightnessPanel> GetPanels();
    void SetBrightness(string instanceName, byte brightness);
}

public interface ILenovo
{
    int GetSmartFanMode();
    void SetSmartFanMode(int mode);
}

public sealed record ChromeSpeechOutcome(bool Success, IReadOnlyList<string> Lines);

public interface IChromeSpeech
{
    ChromeSpeechOutcome StopSodaServices();
}

public interface IHwinfo
{
    string? FindIniPath();
    string? ReadValue(string iniPath, string name);
    void WriteValue(string iniPath, string name, string? value);
    void RestartSensors();
}

public interface IGpuPrefs
{
    bool KeyExists { get; }
    string? GetValue(string name);
    void SetValue(string name, string value);
    void RemoveValue(string name);
    IReadOnlyList<string> FindRunningExecutablePaths(IReadOnlyList<string> processNames);
}

public interface IDgpu
{
    void EnsureEnabled(string instanceId);
}

public interface ISystemInfo
{
    bool IsAdministrator { get; }
    bool IsOnAc { get; }
    int SessionId { get; }
    string ProgramFiles { get; }
    string ProgramFilesX86 { get; }
}

public interface IScheduledTasks
{
    bool Exists(string taskName);
    bool IsEnabled(string taskName);
    void Disable(string taskName);
}

public sealed class EngineServices
{
    public required IPowerCfg Power { get; init; }
    public required IRyzenAdj RyzenAdj { get; init; }
    public required IBrightness Brightness { get; init; }
    public required ILenovo Lenovo { get; init; }
    public required IChromeSpeech ChromeSpeech { get; init; }
    public required IHwinfo Hwinfo { get; init; }
    public required IGpuPrefs GpuPrefs { get; init; }
    public required IDgpu Dgpu { get; init; }
    public required ISystemInfo System { get; init; }
    public required IScheduledTasks ScheduledTasks { get; init; }
    public required IEngineFileSystem Files { get; init; }
    public Action<TimeSpan> Sleep { get; init; } = Thread.Sleep;
    public bool UseSwitchMutex { get; init; } = true;
    public bool DryRun { get; init; }
    public TimeSpan ApplyDelay { get; init; } = TimeSpan.Zero;
    public List<string> Journal { get; init; } = [];
    public Action<TimeSpan, CancellationToken>? Delay { get; init; }
}
