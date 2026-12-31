using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using RyzenTempGlass.Engine;

namespace RyzenTempGlass.Tests;

internal static class TestEngine
{
    public const string BasePlan = "6e59c313-d68f-4c35-b174-3c5076d221a2";

    public static EnginePaths CreatePaths(string name = "sim")
    {
        var root = Path.Combine(Path.GetTempPath(), "rtg-engine-" + name + "-" + Guid.NewGuid().ToString("N"));
        return new EnginePaths(root, Path.Combine(root, "legacy"));
    }

    public static (EngineServices Services, EnginePaths Paths, MemoryFileSystem Files) Create(
        string? name = null,
        bool isAdministrator = true,
        bool isOnAc = true,
        TimeSpan? applyDelay = null,
        MemoryFileSystem? files = null,
        Action<TimeSpan>? sleep = null)
    {
        var paths = CreatePaths(name ?? "sim");
        var fs = files ?? new MemoryFileSystem();
        var services = SimulatedEngineServices.Create(paths.RootDirectory, applyDelay ?? TimeSpan.Zero, fs, isAdministrator, isOnAc);
        if (sleep != null) services = With(services, sleep: sleep);
        return (services, paths, fs);
    }

    public static EngineServices With(
        EngineServices s,
        IPowerCfg? power = null,
        IRyzenAdj? ryzenAdj = null,
        IBrightness? brightness = null,
        ILenovo? lenovo = null,
        IChromeSpeech? chromeSpeech = null,
        IHwinfo? hwinfo = null,
        IGpuPrefs? gpuPrefs = null,
        IDgpu? dgpu = null,
        ISystemInfo? system = null,
        IScheduledTasks? scheduledTasks = null,
        IEngineFileSystem? files = null,
        Action<TimeSpan>? sleep = null,
        bool? useSwitchMutex = null,
        TimeSpan? applyDelay = null,
        List<string>? journal = null)
    {
        return new EngineServices
        {
            Power = power ?? s.Power,
            RyzenAdj = ryzenAdj ?? s.RyzenAdj,
            Brightness = brightness ?? s.Brightness,
            Lenovo = lenovo ?? s.Lenovo,
            ChromeSpeech = chromeSpeech ?? s.ChromeSpeech,
            Hwinfo = hwinfo ?? s.Hwinfo,
            GpuPrefs = gpuPrefs ?? s.GpuPrefs,
            Dgpu = dgpu ?? s.Dgpu,
            System = system ?? s.System,
            ScheduledTasks = scheduledTasks ?? s.ScheduledTasks,
            Files = files ?? s.Files,
            Sleep = sleep ?? s.Sleep,
            UseSwitchMutex = useSwitchMutex ?? s.UseSwitchMutex,
            DryRun = s.DryRun,
            ApplyDelay = applyDelay ?? s.ApplyDelay,
            Journal = journal ?? s.Journal,
            Delay = s.Delay,
        };
    }

    public static RyzenController CreateController(
        EngineServices services,
        EnginePaths paths,
        AppSettings? settings = null,
        TimeSpan? timeout = null)
    {
        return new RyzenController(settings ?? new AppSettings(), timeout, false, services, paths);
    }
}

internal sealed class FakeSystemInfo : ISystemInfo
{
    public FakeSystemInfo(bool isAdministrator = true, bool isOnAc = true)
    {
        IsAdministrator = isAdministrator;
        IsOnAc = isOnAc;
    }

    public bool IsAdministrator { get; set; }
    public bool IsOnAc { get; set; }
    public int SessionId => 1;
    public string ProgramFiles { get; set; } = @"C:\Program Files";
    public string ProgramFilesX86 { get; set; } = @"C:\Program Files (x86)";
}

internal sealed class FakeScheduledTasks : IScheduledTasks
{
    public HashSet<string> Existing { get; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> Enabled { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> Disabled { get; } = [];

    public bool Exists(string taskName) => Existing.Contains(taskName);
    public bool IsEnabled(string taskName) => Enabled.Contains(taskName);

    public void Disable(string taskName)
    {
        Disabled.Add(taskName);
        Enabled.Remove(taskName);
    }
}

internal sealed class FakeLenovo : ILenovo
{
    public int Mode { get; set; } = 2;
    public bool FailGet { get; set; }
    public bool FailSet { get; set; }
    public bool IgnoreSet { get; set; }
    public List<int> SetCalls { get; } = [];

    public int GetSmartFanMode()
    {
        if (FailGet) throw new EngineException("Lenovo firmware unavailable.");
        return Mode;
    }

    public void SetSmartFanMode(int mode)
    {
        SetCalls.Add(mode);
        if (FailSet) throw new EngineException("Lenovo set failed.");
        if (!IgnoreSet) Mode = mode;
    }
}

internal sealed class FakeBrightness : IBrightness
{
    public List<BrightnessPanel> Panels { get; } = [new(@"DISPLAY\SIM\1", 50)];
    public bool ThrowOnGet { get; set; }
    public bool IgnoreSet { get; set; }
    public Action? OnGet { get; set; }
    public List<(string Instance, byte Value)> SetCalls { get; } = [];

    public IReadOnlyList<BrightnessPanel> GetPanels()
    {
        OnGet?.Invoke();
        if (ThrowOnGet) throw new EngineException("Brightness WMI failed.");
        return Panels.ToList();
    }

    public void SetBrightness(string instanceName, byte brightness)
    {
        SetCalls.Add((instanceName, brightness));
        if (IgnoreSet) return;
        var index = Panels.FindIndex(p => string.Equals(p.InstanceName, instanceName, StringComparison.OrdinalIgnoreCase));
        if (index < 0) throw new EngineException("Windows does not expose a brightness control for this panel.");
        Panels[index] = new BrightnessPanel(instanceName, brightness);
    }
}

internal sealed class FakeGpuPrefs : IGpuPrefs
{
    public bool KeyExists { get; set; } = true;
    public Dictionary<string, string> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> RunningPaths { get; } = [];
    public List<string> Removed { get; } = [];

    public string? GetValue(string name) => Values.TryGetValue(name, out var value) ? value : null;

    public void SetValue(string name, string value) => Values[name] = value;

    public void RemoveValue(string name)
    {
        Removed.Add(name);
        Values.Remove(name);
    }

    public IReadOnlyList<string> FindRunningExecutablePaths(IReadOnlyList<string> processNames) => RunningPaths;
}

internal sealed class FakeHwinfo : IHwinfo
{
    public string? IniPath { get; set; }
    public Dictionary<string, string?> Values { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<(string Name, string? Value)> Writes { get; } = [];
    public int Restarts { get; private set; }

    public string? FindIniPath() => IniPath;
    public string? ReadValue(string iniPath, string name) => Values.TryGetValue(name, out var value) ? value : null;

    public void WriteValue(string iniPath, string name, string? value)
    {
        Writes.Add((name, value));
        if (string.IsNullOrEmpty(value)) Values.Remove(name);
        else Values[name] = value;
    }

    public void RestartSensors() => Restarts++;
}

internal sealed class FakeRyzenAdj : IRyzenAdj
{
    readonly IRyzenAdj _inner;
    public FakeRyzenAdj(IRyzenAdj inner, bool available = true)
    {
        _inner = inner;
        IsAvailable = available;
    }

    public bool IsAvailable { get; }
    public RyzenAdjResult Run(IReadOnlyList<string> arguments) => _inner.Run(arguments);
}

internal sealed class RecordingPowerCfg : IPowerCfg
{
    readonly IPowerCfg _inner;
    public RecordingPowerCfg(IPowerCfg inner) => _inner = inner;

    public List<(bool Ac, string Plan, string SubGroup, string Setting, int Value)> Values { get; } = [];
    public List<string> Active { get; } = [];
    public List<(string Source, string Destination)> Duplicated { get; } = [];
    public List<(string Plan, string Name)> Renamed { get; } = [];
    public List<string> Deleted { get; } = [];
    public Action<string>? OnSetActive { get; set; }
    public Action? OnDuplicate { get; set; }
    public Action? OnSetValue { get; set; }
    public string? QuerySchemeOutput { get; set; }

    public string GetActivePlan() => _inner.GetActivePlan();
    public string GetPlanList() => _inner.GetPlanList();
    public string QueryScheme(string plan) => QuerySchemeOutput ?? _inner.QueryScheme(plan);

    public void DuplicateScheme(string source, string destination)
    {
        OnDuplicate?.Invoke();
        Duplicated.Add((source, destination));
        _inner.DuplicateScheme(source, destination);
    }

    public void RenameScheme(string plan, string name)
    {
        Renamed.Add((plan, name));
        _inner.RenameScheme(plan, name);
    }

    public void SetActive(string plan)
    {
        Active.Add(plan);
        OnSetActive?.Invoke(plan);
        _inner.SetActive(plan);
    }

    public void SetValueIndex(bool ac, string plan, string subGroup, string setting, int value)
    {
        OnSetValue?.Invoke();
        Values.Add((ac, plan, subGroup, setting, value));
        _inner.SetValueIndex(ac, plan, subGroup, setting, value);
    }

    public void DeleteScheme(string plan)
    {
        Deleted.Add(plan);
        _inner.DeleteScheme(plan);
    }
}

internal sealed class RecordingRyzenAdj : IRyzenAdj
{
    readonly IRyzenAdj _inner;
    public RecordingRyzenAdj(IRyzenAdj inner) => _inner = inner;
    public List<IReadOnlyList<string>> Calls { get; } = [];
    public bool IsAvailable => _inner.IsAvailable;
    public RyzenAdjResult Run(IReadOnlyList<string> arguments)
    {
        Calls.Add(arguments.ToArray());
        return _inner.Run(arguments);
    }
}

internal sealed class ConstantRyzenAdj : IRyzenAdj
{
    public ConstantRyzenAdj(decimal tctl, decimal stapm = 15m, decimal fast = 18m, decimal slow = 15m)
    {
        Output = "| STAPM LIMIT         |    " + stapm.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " | stapm-limit |\n" +
                 "| PPT LIMIT FAST      |    " + fast.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " | fast-limit |\n" +
                 "| PPT LIMIT SLOW      |    " + slow.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " | slow-limit |\n" +
                 "| THM LIMIT CORE      |    " + tctl.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " | tctl-temp |\n";
    }

    public string Output { get; }
    public bool IsAvailable => true;
    public RyzenAdjResult Run(IReadOnlyList<string> arguments) => new(0, Output);
}

internal sealed class RecordingChromeSpeech : IChromeSpeech
{
    public int Calls { get; private set; }
    public ChromeSpeechOutcome StopSodaServices()
    {
        Calls++;
        return new ChromeSpeechOutcome(true, ["No active Chrome SODA speech service found."]);
    }
}

internal sealed class FakeProcessRunner : IProcessRunner
{
    public List<(string FileName, IReadOnlyList<string> Arguments, string? WorkingDirectory)> Calls { get; } = [];
    public Func<string, IReadOnlyList<string>, ProcessResult> Handler { get; set; } = (_, _) => new ProcessResult(0, "", "");

    public ProcessResult Run(string fileName, IReadOnlyList<string> arguments, string? workingDirectory = null, int timeoutMs = 30000)
    {
        Calls.Add((fileName, arguments.ToArray(), workingDirectory));
        return Handler(fileName, arguments);
    }
}
