using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace RyzenTempGlass.Engine;

public static class DryRunServices
{
    public static EngineServices Wrap(EngineServices inner, List<string>? journal = null)
    {
        ArgumentNullException.ThrowIfNull(inner);
        var log = journal ?? inner.Journal;
        return new EngineServices
        {
            Power = new DryRunPowerCfg(inner.Power, log),
            RyzenAdj = new DryRunRyzenAdj(inner.RyzenAdj, log),
            Brightness = new DryRunBrightness(inner.Brightness, log),
            Lenovo = new DryRunLenovo(inner.Lenovo, log),
            ChromeSpeech = new DryRunChromeSpeech(log),
            Hwinfo = new DryRunHwinfo(inner.Hwinfo, log),
            GpuPrefs = new DryRunGpuPrefs(inner.GpuPrefs, log),
            Dgpu = new DryRunDgpu(log),
            System = inner.System,
            ScheduledTasks = new DryRunScheduledTasks(inner.ScheduledTasks, log),
            Files = new DryRunFileSystem(inner.Files, log),
            Sleep = inner.Sleep,
            UseSwitchMutex = inner.UseSwitchMutex,
            DryRun = true,
            ApplyDelay = inner.ApplyDelay,
            Journal = log,
            Delay = inner.Delay,
        };
    }

    static void Record(List<string> journal, string line)
    {
        lock (journal) journal.Add(line);
    }

    sealed class NoopDisposable : IDisposable
    {
        public static readonly NoopDisposable Instance = new();
        public void Dispose() { }
    }

    sealed class DryRunPowerCfg : IPowerCfg
    {
        readonly IPowerCfg _inner;
        readonly List<string> _journal;
        readonly object _gate = new();
        readonly Dictionary<string, string> _plans = new(StringComparer.OrdinalIgnoreCase);
        string? _active;
        bool _loaded;

        public DryRunPowerCfg(IPowerCfg inner, List<string> journal)
        {
            _inner = inner;
            _journal = journal;
        }

        void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try { _active = Normalize(_inner.GetActivePlan()); } catch { _active = null; }
            try
            {
                foreach (var line in (_inner.GetPlanList() ?? "").Replace("\r\n", "\n").Split('\n'))
                {
                    var match = Regex.Match(line, @"([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})\s*\((.*)\)");
                    if (match.Success)
                        _plans[Normalize(match.Groups[1].Value)] = match.Groups[2].Value.Trim();
                }
            }
            catch
            {
            }
            if (_active != null) _plans.TryAdd(_active, "");
        }

        static string Normalize(string? plan)
        {
            if (string.IsNullOrWhiteSpace(plan)) return "";
            var trimmed = plan.Trim();
            if (string.Equals(trimmed, "SCHEME_CURRENT", StringComparison.OrdinalIgnoreCase)) return "SCHEME_CURRENT";
            return Guid.TryParse(trimmed, out var guid) ? guid.ToString("D") : trimmed;
        }

        public string GetActivePlan()
        {
            lock (_gate) { EnsureLoaded(); return _active ?? ""; }
        }

        public string GetPlanList()
        {
            lock (_gate)
            {
                EnsureLoaded();
                return string.Join("\n", _plans.Select(kv => $"{kv.Key} ({kv.Value})"));
            }
        }

        public string QueryScheme(string plan) => _inner.QueryScheme(plan);

        public void DuplicateScheme(string source, string destination)
        {
            lock (_gate)
            {
                EnsureLoaded();
                var src = Normalize(source);
                var dst = Normalize(destination);
                _plans[dst] = _plans.TryGetValue(src, out var name) ? name : "";
            }
            Record(_journal, $"powercfg /duplicatescheme {source} {destination}");
        }

        public void RenameScheme(string plan, string name)
        {
            lock (_gate)
            {
                EnsureLoaded();
                _plans[Normalize(plan)] = name;
            }
            Record(_journal, $"powercfg /changename {plan} \"{name}\"");
        }

        public void SetActive(string plan)
        {
            lock (_gate)
            {
                EnsureLoaded();
                var normalized = Normalize(plan);
                if (!string.Equals(normalized, "SCHEME_CURRENT", StringComparison.OrdinalIgnoreCase))
                    _active = normalized;
            }
            Record(_journal, $"powercfg /setactive {plan}");
        }

        public void SetValueIndex(bool ac, string plan, string subGroup, string setting, int value) =>
            Record(_journal, $"powercfg {(ac ? "/setacvalueindex" : "/setdcvalueindex")} {plan} {subGroup} {setting} {value}");

        public void DeleteScheme(string plan)
        {
            lock (_gate)
            {
                EnsureLoaded();
                _plans.Remove(Normalize(plan));
            }
            Record(_journal, $"powercfg /delete {plan}");
        }
    }

    sealed class DryRunRyzenAdj : IRyzenAdj
    {
        readonly IRyzenAdj _inner;
        readonly List<string> _journal;
        readonly object _gate = new();
        decimal _stapm = 15m;
        decimal _fast = 18m;
        decimal _slow = 15m;
        decimal _tctl = 95m;
        bool _loaded;

        public DryRunRyzenAdj(IRyzenAdj inner, List<string> journal)
        {
            _inner = inner;
            _journal = journal;
        }

        public bool IsAvailable => _inner.IsAvailable;

        void EnsureLoaded()
        {
            if (_loaded) return;
            _loaded = true;
            try
            {
                var parsed = RyzenAdjInfo.Parse(_inner.Run(["--info"]).Output);
                if (parsed.StapmLimit.HasValue) _stapm = parsed.StapmLimit.Value;
                if (parsed.FastLimit.HasValue) _fast = parsed.FastLimit.Value;
                if (parsed.SlowLimit.HasValue) _slow = parsed.SlowLimit.Value;
                if (parsed.TctlTemp.HasValue) _tctl = parsed.TctlTemp.Value;
            }
            catch
            {
            }
        }

        static bool TryValue(string arg, string prefix, out decimal value)
        {
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                decimal.TryParse(arg.AsSpan(prefix.Length), NumberStyles.Number, CultureInfo.InvariantCulture, out value))
                return true;
            value = 0m;
            return false;
        }

        public RyzenAdjResult Run(IReadOnlyList<string> arguments)
        {
            lock (_gate)
            {
                EnsureLoaded();
                var wantsInfo = false;
                var args = arguments ?? Array.Empty<string>();
                foreach (var arg in args)
                {
                    if (string.IsNullOrEmpty(arg)) continue;
                    if (string.Equals(arg, "--info", StringComparison.OrdinalIgnoreCase)) { wantsInfo = true; continue; }
                    if (TryValue(arg, "--stapm-limit=", out var stapm)) _stapm = stapm / 1000m;
                    else if (TryValue(arg, "--fast-limit=", out var fast)) _fast = fast / 1000m;
                    else if (TryValue(arg, "--slow-limit=", out var slow)) _slow = slow / 1000m;
                    else if (TryValue(arg, "--tctl-temp=", out var tctl)) _tctl = tctl;
                }
                if (!wantsInfo)
                {
                    Record(_journal, "ryzenadj " + string.Join(" ", args));
                    return new RyzenAdjResult(0, "");
                }
                string Format(decimal value) => value.ToString("0.000", CultureInfo.InvariantCulture);
                var output =
                    "CPU Family: Renoir\n" +
                    "Version: v0.19.0\n" +
                    "|        Name         |   Value   |     Parameter      |\n" +
                    "|---------------------|-----------|--------------------|\n" +
                    $"| STAPM LIMIT         |    {Format(_stapm)} | stapm-limit        |\n" +
                    $"| PPT LIMIT FAST      |    {Format(_fast)} | fast-limit         |\n" +
                    $"| PPT LIMIT SLOW      |    {Format(_slow)} | slow-limit         |\n" +
                    $"| THM LIMIT CORE      |    {Format(_tctl)} | tctl-temp          |\n";
                return new RyzenAdjResult(0, output);
            }
        }
    }

    sealed class DryRunBrightness : IBrightness
    {
        readonly IBrightness _inner;
        readonly List<string> _journal;

        public DryRunBrightness(IBrightness inner, List<string> journal)
        {
            _inner = inner;
            _journal = journal;
        }

        public IReadOnlyList<BrightnessPanel> GetPanels() => _inner.GetPanels();

        public void SetBrightness(string instanceName, byte brightness) =>
            Record(_journal, $"brightness {instanceName} = {brightness}");
    }

    sealed class DryRunLenovo : ILenovo
    {
        readonly ILenovo _inner;
        readonly List<string> _journal;
        readonly object _gate = new();
        int? _mode;

        public DryRunLenovo(ILenovo inner, List<string> journal)
        {
            _inner = inner;
            _journal = journal;
        }

        public int GetSmartFanMode()
        {
            lock (_gate)
            {
                _mode ??= _inner.GetSmartFanMode();
                return _mode.Value;
            }
        }

        public void SetSmartFanMode(int mode)
        {
            lock (_gate) _mode = mode;
            Record(_journal, $"lenovo SmartFanMode={mode}");
        }
    }

    sealed class DryRunChromeSpeech : IChromeSpeech
    {
        readonly List<string> _journal;

        public DryRunChromeSpeech(List<string> journal)
        {
            _journal = journal;
        }

        public ChromeSpeechOutcome StopSodaServices()
        {
            Record(_journal, "chrome speech stop SODA");
            return new ChromeSpeechOutcome(true, ["dry-run: Chrome speech skipped."]);
        }
    }

    sealed class DryRunHwinfo : IHwinfo
    {
        readonly IHwinfo _inner;
        readonly List<string> _journal;

        public DryRunHwinfo(IHwinfo inner, List<string> journal)
        {
            _inner = inner;
            _journal = journal;
        }

        public string? FindIniPath() => _inner.FindIniPath();
        public string? ReadValue(string iniPath, string name) => _inner.ReadValue(iniPath, name);

        public void WriteValue(string iniPath, string name, string? value) =>
            Record(_journal, $"hwinfo {name}={value ?? "<removed>"}");

        public void RestartSensors() =>
            Record(_journal, "hwinfo restart");
    }

    sealed class DryRunGpuPrefs : IGpuPrefs
    {
        readonly IGpuPrefs _inner;
        readonly List<string> _journal;

        public DryRunGpuPrefs(IGpuPrefs inner, List<string> journal)
        {
            _inner = inner;
            _journal = journal;
        }

        public bool KeyExists => _inner.KeyExists;
        public string? GetValue(string name) => _inner.GetValue(name);
        public IReadOnlyList<string> FindRunningExecutablePaths(IReadOnlyList<string> processNames) =>
            _inner.FindRunningExecutablePaths(processNames);

        public void SetValue(string name, string value) =>
            Record(_journal, $"gpu-prefs {name}={value}");

        public void RemoveValue(string name) =>
            Record(_journal, $"gpu-prefs remove {name}");
    }

    sealed class DryRunDgpu : IDgpu
    {
        readonly List<string> _journal;

        public DryRunDgpu(List<string> journal)
        {
            _journal = journal;
        }

        public void EnsureEnabled(string instanceId) =>
            Record(_journal, $"dgpu enable {instanceId}");
    }

    sealed class DryRunScheduledTasks : IScheduledTasks
    {
        readonly IScheduledTasks _inner;
        readonly List<string> _journal;

        public DryRunScheduledTasks(IScheduledTasks inner, List<string> journal)
        {
            _inner = inner;
            _journal = journal;
        }

        public bool Exists(string taskName) => _inner.Exists(taskName);
        public bool IsEnabled(string taskName) => _inner.IsEnabled(taskName);

        public void Disable(string taskName) =>
            Record(_journal, $"task disable {taskName}");
    }

    sealed class DryRunFileSystem : IEngineFileSystem
    {
        readonly IEngineFileSystem _inner;
        readonly List<string> _journal;

        public DryRunFileSystem(IEngineFileSystem inner, List<string> journal)
        {
            _inner = inner;
            _journal = journal;
        }

        public bool FileExists(string path) => _inner.FileExists(path);
        public bool DirectoryExists(string path) => _inner.DirectoryExists(path);
        public string? ReadAllText(string path) => _inner.ReadAllText(path);
        public byte[]? ReadAllBytes(string path) => _inner.ReadAllBytes(path);
        public IReadOnlyList<string> ReadAllLines(string path) => _inner.ReadAllLines(path);

        public void WriteAllText(string path, string text) =>
            Record(_journal, $"fs write {path} ({text.Length} chars)");

        public void WriteAllBytes(string path, byte[] bytes) =>
            Record(_journal, $"fs write {path} ({bytes.Length} bytes)");

        public void AppendAllText(string path, string text) =>
            Record(_journal, $"fs append {path} ({text.Length} chars)");

        public void DeleteFile(string path) =>
            Record(_journal, $"fs delete {path}");

        public void CreateDirectory(string path) =>
            Record(_journal, $"fs mkdir {path}");

        public void MoveFile(string source, string destination, bool overwrite) =>
            Record(_journal, $"fs move {source} -> {destination}");

        public IDisposable OpenExclusiveLock(string path)
        {
            Record(_journal, $"fs lock {path}");
            return NoopDisposable.Instance;
        }
    }
}
