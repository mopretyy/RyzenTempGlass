using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

namespace RyzenTempGlass.Engine;

public sealed class ProfileEngine
{
    public EngineServices Services { get; }
    public EnginePaths Paths { get; }
    public ModeConfig Modes { get; }
    public EngineLog Log { get; }

    readonly object _initGate = new();
    bool _initialized;

    public ProfileEngine(EngineServices services, EnginePaths paths, ModeConfig? modes = null)
    {
        Services = services;
        Paths = paths;
        Modes = modes ?? ModeConfig.Load(services.Files, paths.ModesPath);
        Log = new EngineLog(services.Files, paths.LogPath);
    }

    public void EnsureInitialized()
    {
        lock (_initGate)
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                var result = LegacyMigration.Run(Services, Paths, Modes);
                if (!result.AlreadyMigrated && result.Notes.Count > 0)
                    Log.Write("Legacy migration: " + string.Join("; ", result.Notes));
            }
            catch (Exception ex)
            {
                Log.Write("Legacy migration failed: " + ex.Message);
            }
        }
    }

    public EngineApplyResult Apply(string key)
    {
        if (key is not ("0" or "1" or "2" or "3" or "R"))
            return new EngineApplyResult(false, "ERROR", $"Неизвестный профиль: {key}", null, false, 1);
        EnsureInitialized();

        var total = Stopwatch.StartNew();
        var status = "ERROR";
        var detail = "Сбой переключения. Подробности в engine.log.";
        string? activeKey = null;
        var brightnessWarning = false;
        var code = 1;
        var acquired = false;
        Mutex? mutex = null;
        try
        {
            if (Services.UseSwitchMutex)
            {
                mutex = new Mutex(false, @"Local\RyzenTempProfileSwitch");
                try { acquired = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { acquired = true; }
                if (!acquired)
                    return new EngineApplyResult(false, "ERROR", "Другое переключение уже выполняется.", null, false, 1);
            }

            if (!Services.System.IsAdministrator)
            {
                Log.Write("Administrator access required.");
                return new EngineApplyResult(false, "ERROR", "Для смены профиля нужны права администратора.", null, false, 1);
            }

            if (Services.ApplyDelay > TimeSpan.Zero)
                Services.Sleep(Services.ApplyDelay);

            IReadOnlyList<BrightnessPanel> panels = [];
            var brightnessNote = "Brightness was not available from Windows.";
            BrightnessTransition? transition = null;
            var brightnessReportedZero = false;
            try
            {
                panels = Services.Brightness.GetPanels();
                if (panels.Count == 1 && panels[0].CurrentBrightness == 0)
                {
                    brightnessReportedZero = true;
                    brightnessNote = "Brightness unavailable (display off or reported 0%).";
                    panels = [];
                }
                else if (panels.Count == 1)
                {
                    transition = new BrightnessTransition(Services.System.IsOnAc, panels[0].CurrentBrightness);
                }
            }
            catch (Exception ex)
            {
                brightnessNote = ex.Message;
                panels = [];
            }
            brightnessWarning = panels.Count == 0 && !brightnessReportedZero;

            if (transition != null)
                Services.Power.SetValueIndex(transition.Value.Ac, "SCHEME_CURRENT", "SUB_VIDEO", "VIDEONORMALLEVEL", transition.Value.Value);

            code = ApplyKey(key, transition, out var failureDetail);
            if (code is 0 or 2 or 3 or 4)
            {
                status = key == "R" ? "RESTORED" : "ACTIVE";
                detail = code switch
                {
                    2 => "Лимит температуры не подтверждён.",
                    3 => "Режим Lenovo не подтверждён.",
                    4 => "Лимит температуры и режим Lenovo не подтверждены.",
                    _ => key == "R" ? "Предыдущий план восстановлен." : "Профиль применён.",
                };
                activeKey = key == "R" ? null : key;
                var plan = Services.Power.GetActivePlan();
                Log.Write($"Profile key={key}; scheme={plan}");
                if (key is "1" or "2" or "3")
                {
                    Modes.SetSavedProfileKey(key);
                    Modes.Save(Services.Files, Paths.ModesPath);
                }
            }
            else
            {
                status = "ERROR";
                detail = failureDetail ?? "Сбой переключения. Подробности в engine.log.";
            }

            if (panels.Count > 0)
            {
                Services.Sleep(TimeSpan.FromMilliseconds(180));
                try { brightnessNote = ConfirmBrightness(panels); }
                catch (Exception ex)
                {
                    brightnessNote = ex.Message;
                    brightnessWarning = true;
                }
            }
            Log.Write(brightnessNote);
            Log.Write($"Profile and brightness elapsed: {total.ElapsedMilliseconds} ms");
        }
        catch (Exception ex)
        {
            status = "ERROR";
            detail = ex.Message;
            activeKey = null;
            Log.Write("ERROR: " + ex.Message);
            Log.Write($"Profile and brightness elapsed: {total.ElapsedMilliseconds} ms");
        }
        finally
        {
            if (mutex != null)
            {
                if (acquired) { try { mutex.ReleaseMutex(); } catch { } }
                mutex.Dispose();
            }
        }

        return new EngineApplyResult(
            status is "ACTIVE" or "RESTORED",
            status,
            detail,
            activeKey,
            brightnessWarning,
            code);
    }

    int ApplyKey(string key, BrightnessTransition? transition, out string? failureDetail)
    {
        failureDetail = null;
        switch (key)
        {
            case "0":
                return ApplyAutonomy(transition);
            case "R":
                return ApplyRestore(transition);
            default:
                return ApplyTemperature(key, transition);
        }
    }

    int ApplyAutonomy(BrightnessTransition? transition)
    {
        var timer = Stopwatch.StartNew();
        try
        {
            new BatteryMode(Services, Paths, Log, Modes).Enable(transition);
        }
        catch (Exception ex)
        {
            Log.Write(ex.Message);
            Log.Write($"Battery plan elapsed: {timer.ElapsedMilliseconds} ms");
            throw new EngineException("Battery plan could not be activated.", ex);
        }
        Log.Write($"Battery plan elapsed: {timer.ElapsedMilliseconds} ms");

        if (Modes.GetBool("modes.0.ChromeSpeechEnabled", true))
        {
            var chromeTimer = Stopwatch.StartNew();
            try
            {
                var outcome = Services.ChromeSpeech.StopSodaServices();
                foreach (var line in outcome.Lines) Log.Write(line);
            }
            catch (Exception ex)
            {
                Log.Write(ex.Message);
            }
            Log.Write($"Chrome speech elapsed: {chromeTimer.ElapsedMilliseconds} ms");
        }

        var lenovoCode = 0;
        if (Modes.GetBool("modes.0.LenovoQuietEnabled", true))
        {
            var lenovoTimer = Stopwatch.StartNew();
            try
            {
                new LenovoQuiet(Services, Paths, Log).Enter();
            }
            catch (Exception ex)
            {
                Log.Write(ex.Message);
                lenovoCode = 3;
            }
            Log.Write($"Lenovo quiet mode elapsed: {lenovoTimer.ElapsedMilliseconds} ms");
        }
        return lenovoCode;
    }

    int ApplyRestore(BrightnessTransition? transition)
    {
        if (Services.Files.FileExists(Paths.StatePath))
        {
            var timer = Stopwatch.StartNew();
            try
            {
                new BatteryMode(Services, Paths, Log, Modes).Restore(transition);
            }
            catch (Exception ex)
            {
                Log.Write(ex.Message);
                Log.Write($"Battery restore elapsed: {timer.ElapsedMilliseconds} ms");
                throw new EngineException("Windows power plan could not be restored.", ex);
            }
            Log.Write($"Battery restore elapsed: {timer.ElapsedMilliseconds} ms");
        }

        var lenovoTimer = Stopwatch.StartNew();
        try
        {
            new LenovoQuiet(Services, Paths, Log).Leave();
            Log.Write($"Lenovo restore elapsed: {lenovoTimer.ElapsedMilliseconds} ms");
            return 0;
        }
        catch (Exception ex)
        {
            Log.Write(ex.Message);
            Log.Write($"Lenovo restore elapsed: {lenovoTimer.ElapsedMilliseconds} ms");
            return 3;
        }
    }

    int ApplyTemperature(string key, BrightnessTransition? transition)
    {
        if (Services.Files.FileExists(Paths.StatePath))
        {
            var timer = Stopwatch.StartNew();
            try
            {
                new BatteryMode(Services, Paths, Log, Modes).Restore(transition);
            }
            catch (Exception ex)
            {
                Log.Write(ex.Message);
                Log.Write($"Battery restore elapsed: {timer.ElapsedMilliseconds} ms");
                throw new EngineException("Windows power plan could not be restored.", ex);
            }
            Log.Write($"Battery restore elapsed: {timer.ElapsedMilliseconds} ms");
        }

        var fanWarning = false;
        var lenovoTimer = Stopwatch.StartNew();
        try
        {
            new LenovoQuiet(Services, Paths, Log).Leave();
        }
        catch (Exception ex)
        {
            Log.Write(ex.Message);
            fanWarning = true;
        }
        Log.Write($"Lenovo restore elapsed: {lenovoTimer.ElapsedMilliseconds} ms");

        var temperature = Modes.GetInt($"modes.{key}.TemperatureC", 75);
        var tctl = Modes.GetNullableInt($"modes.{key}.TctlTempC") ?? temperature;
        var maxCpu = Modes.GetInt($"modes.{key}.CpuMaxPercent", 100);
        var boost = Modes.GetInt($"modes.{key}.BoostMode", 2);
        var stapm = Modes.GetNullableInt($"modes.{key}.StapmLimitMw");
        var fast = Modes.GetNullableInt($"modes.{key}.FastLimitMw");
        var slow = Modes.GetNullableInt($"modes.{key}.SlowLimitMw");
        var profileName = temperature switch { 60 => "Cool", 95 => "Turbo", _ => "Balanced" };

        // The saved temperature request is written before the preset is applied, like the legacy flow.
        Modes.SetSavedProfileKey(key);
        Modes.Save(Services.Files, Paths.ModesPath);

        var presetTimer = Stopwatch.StartNew();
        try
        {
            Services.Power.SetValueIndex(true, "SCHEME_CURRENT", "SUB_PROCESSOR", "PROCTHROTTLEMAX", maxCpu);
            Services.Power.SetValueIndex(false, "SCHEME_CURRENT", "SUB_PROCESSOR", "PROCTHROTTLEMAX", maxCpu);
            Services.Power.SetValueIndex(true, "SCHEME_CURRENT", "SUB_PROCESSOR", "PERFBOOSTMODE", boost);
            Services.Power.SetValueIndex(false, "SCHEME_CURRENT", "SUB_PROCESSOR", "PERFBOOSTMODE", boost);
            Services.Power.SetActive("SCHEME_CURRENT");
        }
        catch (Exception ex)
        {
            Log.Write("WindowsProfile=Failed");
            Log.Write(ex.Message);
            throw new EngineException("Windows settings failed.", ex);
        }
        Log.Write($"Windows{profileName}Mode=Applied");
        Log.Write($"CPU maximum={maxCpu}% PERFBOOSTMODE={boost} (AC and DC)");

        if (!Services.RyzenAdj.IsAvailable)
        {
            Log.Write("Missing ryzenadj.exe.");
            throw new EngineException("Missing ryzenadj.exe.");
        }

        var args = new List<string>();
        if (stapm is int s && s > 0) args.Add($"--stapm-limit={s}");
        if (fast is int f && f > 0) args.Add($"--fast-limit={f}");
        if (slow is int sl && sl > 0) args.Add($"--slow-limit={sl}");
        args.Add($"--tctl-temp={tctl}");

        var write = Services.RyzenAdj.Run(args);
        Log.Write($"ExitCode={write.ExitCode}");
        var info = Services.RyzenAdj.Run(["--info"]);
        Log.Write($"InfoExitCode={info.ExitCode}");
        Log.Write(info.Output);

        var parsed = RyzenAdjInfo.Parse(info.Output);
        var resultCode = 0;
        if (info.ExitCode == 0 && parsed.ConfirmsTctl(tctl))
        {
            Log.Write($"CoreTemperatureLimitConfirmed={tctl}");
        }
        else
        {
            Log.Write("CoreTemperatureLimit=Unconfirmed");
            resultCode = 2;
        }

        if (stapm is int sm && sm > 0)
            Log.Write(parsed.ConfirmsStapm(sm / 1000m) ? $"StapmLimitConfirmed={sm}" : "StapmLimit=Unconfirmed");
        if (fast is int fm && fm > 0)
            Log.Write(parsed.ConfirmsFast(fm / 1000m) ? $"FastLimitConfirmed={fm}" : "FastLimit=Unconfirmed");
        if (slow is int slm && slm > 0)
            Log.Write(parsed.ConfirmsSlow(slm / 1000m) ? $"SlowLimitConfirmed={slm}" : "SlowLimit=Unconfirmed");

        if (fanWarning)
        {
            Log.Write("Lenovo previous mode unconfirmed.");
            resultCode = resultCode == 2 ? 4 : 3;
        }
        Log.Write($"Windows and RyzenAdj preset elapsed: {presetTimer.ElapsedMilliseconds} ms");
        return resultCode;
    }

    internal string ConfirmBrightness(IReadOnlyList<BrightnessPanel> savedPanels)
    {
        var validPanels = savedPanels.Where(p => p.CurrentBrightness > 0).ToList();
        if (validPanels.Count == 0)
            return "Brightness unavailable (display off or reported 0%).";
        var current = Services.Brightness.GetPanels();
        var restored = false;
        foreach (var saved in validPanels)
        {
            var panel = current.FirstOrDefault(p => string.Equals(p.InstanceName, saved.InstanceName, StringComparison.OrdinalIgnoreCase));
            if (panel == null)
                throw new EngineException("The internal display disconnected during the switch.");
            if (panel.CurrentBrightness == saved.CurrentBrightness) continue;
            if (saved.CurrentBrightness == 0) continue;
            Services.Brightness.SetBrightness(saved.InstanceName, saved.CurrentBrightness);
            restored = true;
        }
        if (restored)
        {
            var pending = validPanels.ToList();
            for (var attempt = 0; attempt < 5 && pending.Count > 0; attempt++)
            {
                Services.Sleep(TimeSpan.FromMilliseconds(120));
                var verified = Services.Brightness.GetPanels();
                pending = pending.Where(saved =>
                    !verified.Any(v => string.Equals(v.InstanceName, saved.InstanceName, StringComparison.OrdinalIgnoreCase) &&
                                       v.CurrentBrightness == saved.CurrentBrightness)).ToList();
            }
            if (pending.Count > 0)
                throw new EngineException("Windows did not confirm the restored brightness.");
        }
        var values = string.Join(", ", validPanels.Select(p => p.CurrentBrightness + "%"));
        return restored ? "Brightness restored to " + values + "." : "Brightness unchanged at " + values + ".";
    }

    public string? DetectActiveProfile()
    {
        EnsureInitialized();
        var active = Services.Power.GetActivePlan();
        if (string.IsNullOrWhiteSpace(active)) return null;
        var state = EngineState.Load(Services.Files, Paths.StatePath);
        var battery = EngineState.NormalizeGuid(state?.BatteryPlan);
        if (battery != null && string.Equals(battery, active, StringComparison.OrdinalIgnoreCase))
            return "0";
        return EngineLog.MatchProfileLog(Log.ReadAll(), active);
    }

    public bool ShouldApplyStartupProfile(out string? key)
    {
        key = null;
        EnsureInitialized();
        if (!Modes.ApplyTemperatureProfileOnAc) return false;
        if (!Services.System.IsOnAc) return false;
        var saved = Modes.SavedProfileKey;
        if (saved is not ("1" or "2" or "3")) return false;
        try
        {
            var active = Services.Power.GetActivePlan();
            if (string.IsNullOrWhiteSpace(active)) return false;
            var state = EngineState.Load(Services.Files, Paths.StatePath);
            var battery = EngineState.NormalizeGuid(state?.BatteryPlan);
            if (battery != null && string.Equals(battery, active, StringComparison.OrdinalIgnoreCase))
                return false;
        }
        catch
        {
            return false;
        }
        key = saved;
        return true;
    }

    public EngineApplyResult? ApplyStartupProfileIfNeeded()
    {
        if (!ShouldApplyStartupProfile(out var key) || key == null) return null;
        Log.Write($"Startup profile: applying saved profile {key} on AC.");
        return Apply(key);
    }

    public bool ShouldApplyAutonomyOnBattery()
    {
        if (!Modes.ApplyAutonomyOnBattery) return false;
        if (Services.System.IsOnAc) return false;
        EnsureInitialized();
        try
        {
            return DetectActiveProfile() != "0";
        }
        catch
        {
            return false;
        }
    }

    public EngineApplyResult? ApplyAutonomyOnBatteryIfNeeded()
    {
        if (!ShouldApplyAutonomyOnBattery()) return null;
        Log.Write("Battery switch: applying autonomy.");
        return Apply("0");
    }
}
