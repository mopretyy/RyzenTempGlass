using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RyzenTempGlass.Engine;

public static class SimulatedEngineServices
{
    const string DefaultPlanId = "6e59c313-d68f-4c35-b174-3c5076d221a2";
    const string DefaultPlanName = "Сбалансированная";

    public static EngineServices Create(string rootDirectory, TimeSpan? applyDelay = null, IEngineFileSystem? files = null, bool isAdministrator = true, bool isOnAc = true)
    {
        var gate = new object();
        return new EngineServices
        {
            Power = new SimulatedPowerCfg(gate),
            RyzenAdj = new SimulatedRyzenAdj(gate),
            Brightness = new SimulatedBrightness(gate),
            Lenovo = new SimulatedLenovo(gate),
            ChromeSpeech = new SimulatedChromeSpeech(),
            Hwinfo = new SimulatedHwinfo(),
            GpuPrefs = new SimulatedGpuPrefs(gate),
            Dgpu = new SimulatedDgpu(),
            System = new SimulatedSystemInfo(isAdministrator, isOnAc),
            ScheduledTasks = new SimulatedScheduledTasks(),
            Files = files ?? CreateMemoryFileSystem(rootDirectory),
            Sleep = static delay => { if (delay > TimeSpan.Zero) Thread.Sleep(delay); },
            UseSwitchMutex = false,
            ApplyDelay = applyDelay ?? TimeSpan.Zero,
            Journal = [],
            Delay = null,
        };
    }

    static MemoryFileSystem CreateMemoryFileSystem(string rootDirectory)
    {
        var fs = new MemoryFileSystem();
        if (!string.IsNullOrWhiteSpace(rootDirectory)) fs.CreateDirectory(rootDirectory);
        return fs;
    }

    static string NormalizeGuid(string value)
    {
        var trimmed = value.Trim();
        if (string.Equals(trimmed, "SCHEME_CURRENT", StringComparison.OrdinalIgnoreCase)) return "SCHEME_CURRENT";
        return Guid.TryParse(trimmed, out var guid) ? guid.ToString("D") : trimmed;
    }

    sealed class SimulatedPowerCfg : IPowerCfg
    {
        readonly object _gate;
        readonly Dictionary<string, string> _plans = new(StringComparer.OrdinalIgnoreCase)
        {
            [DefaultPlanId] = DefaultPlanName,
        };
        readonly Dictionary<(string Plan, string SubGroup, string Setting, bool Ac), int> _values = new();
        string _active = DefaultPlanId;

        public SimulatedPowerCfg(object gate)
        {
            _gate = gate;
        }

        public string GetActivePlan()
        {
            lock (_gate) return _active;
        }

        public string GetPlanList()
        {
            lock (_gate) return string.Join("\n", _plans.Select(kv => $"{kv.Key} ({kv.Value})"));
        }

        public string QueryScheme(string plan) => "";

        public void DuplicateScheme(string source, string destination)
        {
            lock (_gate)
            {
                var src = NormalizeGuid(source);
                var dst = NormalizeGuid(destination);
                _plans[dst] = _plans[src];
            }
        }

        public void RenameScheme(string plan, string name)
        {
            lock (_gate) _plans[NormalizeGuid(plan)] = name;
        }

        public void SetActive(string plan)
        {
            var normalized = NormalizeGuid(plan);
            if (string.Equals(normalized, "SCHEME_CURRENT", StringComparison.OrdinalIgnoreCase)) return;
            lock (_gate)
            {
                if (!_plans.ContainsKey(normalized)) throw new EngineException("unknown plan");
                _active = normalized;
            }
        }

        public void SetValueIndex(bool ac, string plan, string subGroup, string setting, int value)
        {
            lock (_gate) _values[(NormalizeGuid(plan), subGroup, setting, ac)] = value;
        }

        public void DeleteScheme(string plan)
        {
            lock (_gate) _plans.Remove(NormalizeGuid(plan));
        }
    }

    sealed class SimulatedRyzenAdj : IRyzenAdj
    {
        readonly object _gate;
        decimal _stapm = 15m;
        decimal _fast = 18m;
        decimal _slow = 15m;
        decimal _tctl = 95m;

        public SimulatedRyzenAdj(object gate)
        {
            _gate = gate;
        }

        public bool IsAvailable => true;

        public RyzenAdjResult Run(IReadOnlyList<string> arguments)
        {
            lock (_gate)
            {
                var wantsInfo = false;
                if (arguments is not null)
                {
                    foreach (var arg in arguments)
                    {
                        if (string.IsNullOrEmpty(arg)) continue;
                        if (string.Equals(arg, "--info", StringComparison.OrdinalIgnoreCase))
                        {
                            wantsInfo = true;
                            continue;
                        }
                        if (TryReadNumber(arg, "--stapm-limit=", out var stapm)) _stapm = stapm / 1000m;
                        else if (TryReadNumber(arg, "--fast-limit=", out var fast)) _fast = fast / 1000m;
                        else if (TryReadNumber(arg, "--slow-limit=", out var slow)) _slow = slow / 1000m;
                        else if (TryReadNumber(arg, "--tctl-temp=", out var tctl)) _tctl = tctl;
                    }
                }

                if (!wantsInfo) return new RyzenAdjResult(0, "");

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

        static bool TryReadNumber(string arg, string prefix, out decimal value)
        {
            if (arg.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return decimal.TryParse(arg.AsSpan(prefix.Length), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
            value = 0m;
            return false;
        }

        static string Format(decimal value) => value.ToString("0.000", CultureInfo.InvariantCulture);
    }

    sealed class SimulatedBrightness : IBrightness
    {
        readonly object _gate;
        readonly string _instanceName = @"DISPLAY\SIM\1";
        byte _current = 50;

        public SimulatedBrightness(object gate)
        {
            _gate = gate;
        }

        public IReadOnlyList<BrightnessPanel> GetPanels()
        {
            lock (_gate) return new[] { new BrightnessPanel(_instanceName, _current) };
        }

        public void SetBrightness(string instanceName, byte brightness)
        {
            lock (_gate)
            {
                if (string.Equals(instanceName, _instanceName, StringComparison.OrdinalIgnoreCase))
                    _current = brightness;
            }
        }
    }

    sealed class SimulatedLenovo : ILenovo
    {
        readonly object _gate;
        int _mode = 2;

        public SimulatedLenovo(object gate)
        {
            _gate = gate;
        }

        public int GetSmartFanMode()
        {
            lock (_gate) return _mode;
        }

        public void SetSmartFanMode(int mode)
        {
            lock (_gate) _mode = mode;
        }
    }

    sealed class SimulatedChromeSpeech : IChromeSpeech
    {
        public ChromeSpeechOutcome StopSodaServices() =>
            new(true, new[] { "No active Chrome SODA speech service found." });
    }

    sealed class SimulatedHwinfo : IHwinfo
    {
        public string? FindIniPath() => null;
        public string? ReadValue(string iniPath, string name) => null;
        public void WriteValue(string iniPath, string name, string? value) { }
        public void RestartSensors() { }
    }

    sealed class SimulatedGpuPrefs : IGpuPrefs
    {
        readonly object _gate;
        readonly Dictionary<string, string> _prefs = new(StringComparer.OrdinalIgnoreCase);

        public SimulatedGpuPrefs(object gate)
        {
            _gate = gate;
        }

        public bool KeyExists => true;

        public string? GetValue(string name)
        {
            lock (_gate) return _prefs.TryGetValue(name, out var value) ? value : null;
        }

        public void SetValue(string name, string value)
        {
            lock (_gate) _prefs[name] = value;
        }

        public void RemoveValue(string name)
        {
            lock (_gate) _prefs.Remove(name);
        }

        public IReadOnlyList<string> FindRunningExecutablePaths(IReadOnlyList<string> processNames) => [];
    }

    sealed class SimulatedDgpu : IDgpu
    {
        public void EnsureEnabled(string instanceId) { }
    }

    sealed class SimulatedSystemInfo : ISystemInfo
    {
        public SimulatedSystemInfo(bool isAdministrator, bool isOnAc)
        {
            IsAdministrator = isAdministrator;
            IsOnAc = isOnAc;
        }

        public bool IsAdministrator { get; }
        public bool IsOnAc { get; }
        public int SessionId => 1;
        public string ProgramFiles => @"C:\Program Files";
        public string ProgramFilesX86 => @"C:\Program Files (x86)";
    }

    sealed class SimulatedScheduledTasks : IScheduledTasks
    {
        public bool Exists(string taskName) => false;
        public bool IsEnabled(string taskName) => false;
        public void Disable(string taskName) { }
    }
}
