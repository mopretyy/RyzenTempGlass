using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace RyzenTempGlass.Engine;

public sealed class BatteryMode
{
    public const string WifiSubGroup = "19cbb8fa-5279-450e-9fac-8a3d5fedd0c1";
    public const string WifiSetting = "12bbebe6-58d6-4636-95bb-3217ef867c1a";
    public const string UsbSubGroup = "2a737441-1930-4402-8d77-b2bebba308a3";
    public const string UsbSetting = "48e6b7a6-50f5-4782-a5d4-53bb8f07e226";
    public const string AmdPowerGroup = "f693fb01-e858-4f00-b20f-f30e12ac06d6";
    public const string AmdPowerPlay = "191f65b5-d45c-4a4f-8aae-1ab8bfd980e6";
    public const string DiskIdleA = "fc95af4d-40e7-4b6d-835a-56d131dbc80e";
    public const string DiskIdleB = "d3d55efd-c1ff-424e-9dc3-441be7833010";
    public const string DiskIdleC = "dbc9e238-6de9-49e3-92cd-8c2b4946b472";

    static readonly string[] GpuPrefProcessNames =
        ["chrome", "msedge", "msedgewebview2", "Telegram", "Spotify", "steam", "steamwebhelper"];

    sealed record HwinfoKey(string State, string Ini, string ModePath, int DefaultValue);

    static readonly HwinfoKey[] HwinfoAutonomyKeys =
    [
        new("HwinfoSensorInterval", "SensorInterval", "modes.0.HwinfoSensorIntervalMs", 10000),
        new("HwinfoEcScanRate", "EcScanRate", "modes.0.HwinfoEcScanRate", 10),
        new("HwinfoGpuI2C", "GPUI2C", "modes.0.HwinfoGpuI2C", 0),
        new("HwinfoGpuI2CNvapi", "GPUI2CNVAPI", "modes.0.HwinfoGpuI2CNvapi", 0),
    ];

    static readonly (string Ini, string Value)[] HwinfoGpuWakeKeys =
    [
        ("WakeGPUs", "0"),
        ("WakeGPUsExt", "0"),
        ("PollSleepingGPUs", "0"),
        ("NvmlSupport", "0"),
    ];

    readonly EngineServices _services;
    readonly EnginePaths _paths;
    readonly EngineLog _log;
    readonly ModeConfig _modes;

    public BatteryMode(EngineServices services, EnginePaths paths, EngineLog log, ModeConfig modes)
    {
        _services = services;
        _paths = paths;
        _log = log;
        _modes = modes;
    }

    public EngineState? LoadState()
    {
        var state = EngineState.Load(_services.Files, _paths.StatePath);
        if (state == null) return null;
        var previous = EngineState.NormalizeGuid(state.PreviousPlan);
        var battery = EngineState.NormalizeGuid(state.BatteryPlan);
        if (previous == null || battery == null || previous == battery)
            throw new EngineException("Invalid saved power plan.");
        state.PreviousPlan = previous;
        state.BatteryPlan = battery;
        return state;
    }

    public int Enable(BrightnessTransition? brightness)
    {
        using var _ = _services.Files.OpenExclusiveLock(_paths.LockPath);
        var state = LoadState();
        if (state != null)
        {
            if (SameGuid(_services.Power.GetActivePlan(), state.BatteryPlan))
            {
                SetAutonomyPowerSettings(state.BatteryPlan!, brightness);
                SetAutonomyGpuPrefs(state);
                SetAutonomyRyzenLimits();
                SetAutonomyHwinfoPolling(state);
                return 0;
            }
            RestoreBatteryMode(state, brightness);
        }

        state = new EngineState(new JsonObject
        {
            ["PreviousPlan"] = _services.Power.GetActivePlan(),
            ["BatteryPlan"] = Guid.NewGuid().ToString("D"),
        });
        SaveState(state);
        try
        {
            _services.Power.DuplicateScheme(state.PreviousPlan!, state.BatteryPlan!);
            _services.Power.RenameScheme(state.BatteryPlan!, EnginePaths.BatteryPlanName);
            SetAutonomyPowerSettings(state.BatteryPlan!, brightness);
            SetAutonomyGpuPrefs(state);
            SetAutonomyRyzenLimits();
            SetAutonomyHwinfoPolling(state);
        }
        catch
        {
            try { RestoreBatteryMode(state, brightness); }
            catch (Exception restoreError) { _log.Write("Autonomy rollback failed: " + restoreError.Message); }
            throw;
        }
        return 0;
    }

    public int Restore(BrightnessTransition? brightness)
    {
        using var _ = _services.Files.OpenExclusiveLock(_paths.LockPath);
        var state = LoadState();
        if (state == null)
        {
            _log.Write("Battery mode is already off.");
            return 0;
        }
        RestoreBatteryMode(state, brightness);
        _log.Write("Autonomy plan removed. Active Windows plan: " + _services.Power.GetActivePlan());
        return 0;
    }

    void SaveState(EngineState state) => state.Save(_services.Files, _paths.StatePath);

    static bool SameGuid(string? left, string? right)
    {
        var a = EngineState.NormalizeGuid(left);
        var b = EngineState.NormalizeGuid(right);
        return a != null && b != null && string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    void SetTransitionDisplayBrightness(string plan, BrightnessTransition? brightness)
    {
        if (brightness == null) return;
        try
        {
            _services.Power.SetValueIndex(brightness.Value.Ac, plan, "SUB_VIDEO", "VIDEONORMALLEVEL", brightness.Value.Value);
        }
        catch (Exception ex)
        {
            _log.Write("Could not copy brightness before switching plans: " + ex.Message);
        }
    }

    void SetAutonomyPowerSettings(string plan, BrightnessTransition? brightness)
    {
        var power = _services.Power;
        int Get(string path, int fallback) => _modes.GetInt(path, fallback);

        power.SetValueIndex(false, plan, "SUB_PROCESSOR", "PROCTHROTTLEMIN", Get("modes.0.CpuMinPercentDc", 5));
        power.SetValueIndex(false, plan, "SUB_PROCESSOR", "PROCTHROTTLEMAX", Get("modes.0.CpuMaxPercentDc", 30));
        power.SetValueIndex(true, plan, "SUB_PROCESSOR", "PROCTHROTTLEMAX", Get("modes.0.CpuMaxPercentAc", 100));
        power.SetValueIndex(true, plan, "SUB_PROCESSOR", "PERFBOOSTMODE", Get("modes.0.BoostModeAc", 2));
        power.SetValueIndex(false, plan, "SUB_PROCESSOR", "PERFBOOSTMODE", Get("modes.0.BoostModeDc", 0));
        power.SetValueIndex(false, plan, "SUB_PROCESSOR", "PERFEPP", Get("modes.0.EppDc", 100));
        power.SetValueIndex(false, plan, "SUB_ENERGYSAVER", "ESBRIGHTNESS", Get("modes.0.EnergySaverBrightnessDc", 100));
        power.SetValueIndex(false, plan, "SUB_ENERGYSAVER", "ESBATTTHRESHOLD", Get("modes.0.EnergySaverBatteryThresholdDc", 100));
        power.SetValueIndex(false, plan, "SUB_VIDEO", "VIDEOIDLE", Get("modes.0.DisplayIdleSecondsDc", 120));
        power.SetValueIndex(false, plan, WifiSubGroup, WifiSetting, Get("modes.0.WifiPowerSavingDc", 2));
        power.SetValueIndex(false, plan, "SUB_PCIEXPRESS", "ASPM", Get("modes.0.PcieAspmDc", 2));
        power.SetValueIndex(false, plan, UsbSubGroup, UsbSetting, Get("modes.0.UsbSelectiveSuspendDc", 1));
        power.SetValueIndex(false, plan, "SUB_ENERGYSAVER", "ESPOLICY", Get("modes.0.EnergySaverPolicyDc", 1));

        var amdSettings = power.QueryScheme(plan);
        if (amdSettings.Contains(AmdPowerPlay, StringComparison.OrdinalIgnoreCase))
        {
            power.SetValueIndex(false, plan, AmdPowerGroup, AmdPowerPlay, Get("modes.0.AmdPowerPlayDc", 0));
            _log.Write("AMD PowerPlay battery optimization configured.");
        }

        power.SetValueIndex(false, plan, "SUB_PROCESSOR", "CPMINCORES", Get("modes.0.MinCoresDc", 10));
        power.SetValueIndex(false, plan, "SUB_PROCESSOR", "IDLEDEMOTE", Get("modes.0.IdleDemoteDc", 20));
        power.SetValueIndex(false, plan, "SUB_PROCESSOR", "IDLEPROMOTE", Get("modes.0.IdlePromoteDc", 40));
        power.SetValueIndex(false, plan, "SUB_DISK", "NVMEPRIMARYIDLETIMEOUT", Get("modes.0.NvmeIdleTimeoutDc", 100));
        power.SetValueIndex(false, plan, "SUB_DISK", DiskIdleA, Get("modes.0.DiskIdleTimeoutA", 50));
        power.SetValueIndex(false, plan, "SUB_DISK", DiskIdleB, Get("modes.0.DiskIdleTimeoutB", 1000));
        power.SetValueIndex(false, plan, "SUB_DISK", DiskIdleC, Get("modes.0.DiskIdleTimeoutC", 100));

        SetTransitionDisplayBrightness(plan, brightness);
        power.SetActive(plan);
        if (!SameGuid(power.GetActivePlan(), plan))
            throw new EngineException("The battery power plan is still inactive.");
        _log.Write("Battery plan active: CPU maximum " +
            Get("modes.0.CpuMaxPercentDc", 30) + "%, boost off, EPP " + Get("modes.0.EppDc", 100) +
            ", Energy Saver threshold set to " + Get("modes.0.EnergySaverBatteryThresholdDc", 100) +
            "%, no automatic Energy Saver dimming, display timeout " + Get("modes.0.DisplayIdleSecondsDc", 120) +
            " s, moderate Wi-Fi and PCIe power saving, Balanced CPU and NVMe idle settings on DC.");
    }

    void SetAutonomyGpuPrefs(EngineState state)
    {
        if (!_services.GpuPrefs.KeyExists) return;
        if (state.Json.ContainsKey("GpuPrefs") && state.Json["GpuPrefs"] is JsonObject) return;

        var saved = new JsonObject();
        foreach (var path in _services.GpuPrefs.FindRunningExecutablePaths(GpuPrefProcessNames))
        {
            var old = _services.GpuPrefs.GetValue(path);
            if (old == null)
            {
                saved[path] = null;
                _services.GpuPrefs.SetValue(path, "GpuPreference=1;");
            }
            else if (!old.Contains("GpuPreference=1", StringComparison.OrdinalIgnoreCase))
            {
                // Existing explicit preference (for example high performance) is left untouched.
            }
        }
        state.Json["GpuPrefs"] = saved;
        SaveState(state);
    }

    void RestoreGpuPrefs(EngineState state)
    {
        if (!state.Json.ContainsKey("GpuPrefs") || state.Json["GpuPrefs"] is not JsonObject prefs) return;
        foreach (var pair in prefs.ToList())
        {
            if (pair.Value == null)
            {
                _services.GpuPrefs.RemoveValue(pair.Key);
            }
            else if (pair.Value is JsonValue value && value.TryGetValue<string>(out var text))
            {
                _services.GpuPrefs.SetValue(pair.Key, text);
            }
            else
            {
                _services.GpuPrefs.SetValue(pair.Key, pair.Value.ToString());
            }
        }
    }

    void SetAutonomyRyzenLimits()
    {
        if (!_services.RyzenAdj.IsAvailable) return;
        if (!_services.System.IsAdministrator)
        {
            _log.Write("RyzenAdj limits not applied: administrator rights are required.");
            return;
        }
        var stapm = _modes.GetInt("modes.0.StapmLimitMw", 15000);
        var fast = _modes.GetInt("modes.0.FastLimitMw", 18000);
        var slow = _modes.GetInt("modes.0.SlowLimitMw", 15000);
        _services.RyzenAdj.Run([$"--stapm-limit={stapm}", $"--fast-limit={fast}", $"--slow-limit={slow}"]);
        var info = _services.RyzenAdj.Run(["--info"]);
        var parsed = RyzenAdjInfo.Parse(info.Output);
        var confirmed = parsed.StapmLimit.HasValue && parsed.StapmLimit.Value == stapm / 1000m;
        if (confirmed)
            _log.Write($"RyzenAdj autonomy limits applied: STAPM {Watts(stapm)} W, fast {Watts(fast)} W, slow {Watts(slow)} W.");
        else
            _log.Write("RyzenAdj autonomy limits not confirmed.");
    }

    static string Watts(int milliwatts) => (milliwatts / 1000m).ToString("0.###", CultureInfo.InvariantCulture);

    void SetAutonomyHwinfoPolling(EngineState state)
    {
        var ini = _services.Hwinfo.FindIniPath();
        if (ini == null) return;
        var changed = false;
        foreach (var key in HwinfoAutonomyKeys)
        {
            if (!state.Has(key.State))
            {
                state.SetString(key.State, _services.Hwinfo.ReadValue(ini, key.Ini));
                changed = true;
            }
        }
        if (changed) SaveState(state);
        if (!_services.System.IsAdministrator)
        {
            _log.Write("HWiNFO polling not changed: administrator rights are required.");
            return;
        }
        foreach (var key in HwinfoAutonomyKeys)
            _services.Hwinfo.WriteValue(ini, key.Ini, _modes.GetInt(key.ModePath, key.DefaultValue).ToString(CultureInfo.InvariantCulture));
        foreach (var key in HwinfoGpuWakeKeys)
            _services.Hwinfo.WriteValue(ini, key.Ini, key.Value);
        if (_modes.GetBool("modes.0.HwinfoRestart", true))
            _services.Hwinfo.RestartSensors();
        _log.Write("HWiNFO polling slowed for autonomy: 10 s global interval, EC every 10 cycles.");
    }

    void RestoreHwinfoPolling(EngineState? state)
    {
        if (state == null) return;
        var saved = HwinfoAutonomyKeys.Where(k => state.Has(k.State)).ToList();
        if (saved.Count == 0) return;
        var ini = _services.Hwinfo.FindIniPath();
        if (ini == null) return;
        if (!_services.System.IsAdministrator)
        {
            _log.Write("HWiNFO polling not restored: administrator rights are required.");
            return;
        }
        foreach (var key in saved)
            _services.Hwinfo.WriteValue(ini, key.Ini, state.GetString(key.State));
        _services.Hwinfo.RestartSensors();
        _log.Write("HWiNFO polling restored.");
    }

    void RestoreBatteryMode(EngineState state, BrightnessTransition? brightness)
    {
        Exception? dgpuError = null;
        var dgpuIds = state.DgpuDisabled;
        if (dgpuIds.Count > 0)
        {
            try
            {
                if (!_services.System.IsAdministrator)
                    throw new EngineException("NVIDIA GPU is still disabled: run as administrator to re-enable it.");
                foreach (var id in dgpuIds)
                    _services.Dgpu.EnsureEnabled(id);
                _log.Write("NVIDIA GPU enabled.");
            }
            catch (Exception ex)
            {
                dgpuError = ex;
            }
        }

        RestoreGpuPrefs(state);
        RestoreHwinfoPolling(state);

        var active = _services.Power.GetActivePlan();
        if (SameGuid(active, state.BatteryPlan))
        {
            SetTransitionDisplayBrightness(state.PreviousPlan!, brightness);
            _services.Power.SetActive(state.PreviousPlan!);
            if (!SameGuid(_services.Power.GetActivePlan(), state.PreviousPlan!))
                throw new EngineException("The previous power plan is still inactive.");
        }

        if (_services.Power.GetPlanList().Contains(state.BatteryPlan!, StringComparison.OrdinalIgnoreCase))
            _services.Power.DeleteScheme(state.BatteryPlan!);

        if (dgpuError != null)
            throw dgpuError;
        _services.Files.DeleteFile(_paths.StatePath);
    }
}
