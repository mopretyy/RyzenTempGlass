using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using RyzenTempGlass.Engine;
using RyzenTempGlass.Monitoring;

namespace RyzenTempGlass;

public sealed record ProfileDefinition(
    string Key,
    string Name,
    string Note,
    Color Accent);

public sealed record ApplyResult(
    bool Success,
    string Status,
    string Detail,
    string? ActiveKey,
    bool BrightnessWarning);

public sealed record ProcessKillResult(bool Success, string Detail);

public sealed class RyzenController : IDisposable
{
    public static readonly IReadOnlyList<ProfileDefinition> Profiles =
    [
        new("0", "Автономия", "От батареи", Color.FromArgb(102, 221, 181)),
        new("1", "Тихий режим", "Без шума", Color.FromArgb(128, 202, 255)),
        new("2", "Баланс", "Обычный", Color.FromArgb(185, 171, 255)),
        new("3", "Мощность", "Для игр", Color.FromArgb(255, 189, 133))
    ];

    readonly TimeSpan _scriptTimeout;
    readonly EnginePaths _enginePaths;
    readonly EngineServices? _engineServices;
    readonly ModeConfig _previewModes = ModeConfig.CreateDefault();
    readonly object _engineGate = new();
    ProfileEngine? _engine;

    readonly SynchronizationContext? _uiContext;
    readonly object _applyGate = new();
    string? _pendingKey;
    TaskCompletionSource<ApplyResult>? _pendingTcs;

    public AppSettings Settings { get; }
    public string? ActiveProfile { get; private set; }
    public bool IsBusy { get; private set; }
    public string? BusyKey { get; private set; }
    public string? LastMessage { get; private set; }
    public bool LastMessageIsError { get; private set; }
    public bool PreviewOnly { get; }
    public long? LastApplyMilliseconds { get; private set; }
    public MonitorService? Monitor { get; }

    public JsonNode? MonitorJson => Monitor?.ToJson();

    public JsonNode? ModeConfigJson => (PreviewOnly ? _previewModes : EnsureEngine().Modes).ToJson();

    public JsonArray? ModeSchemaJson => (PreviewOnly ? _previewModes : EnsureEngine().Modes).BuildSchema();

    public event Action? StateChanged;
    public event Action<ApplyResult>? ProfileApplied;
    public event Action? SettingsChanged;

    public RyzenController(
        AppSettings settings,
        TimeSpan? scriptTimeout = null,
        bool previewOnly = false,
        EngineServices? engineServices = null,
        EnginePaths? enginePaths = null)
    {
        Settings = settings;
        PreviewOnly = previewOnly;
        _scriptTimeout = scriptTimeout ?? TimeSpan.FromSeconds(60);
        _engineServices = engineServices;
        _enginePaths = enginePaths ?? new EnginePaths(null, ResolveLegacyRoot(settings));
        _uiContext = SynchronizationContext.Current;
        if (!PreviewOnly)
        {
            Monitor = new MonitorService();
            Monitor.Start();
        }
    }

    static string ResolveLegacyRoot(AppSettings settings)
    {
        try
        {
            var root = settings.ResolvePaths().AppRoot;
            if (!string.IsNullOrWhiteSpace(root)) return root;
        }
        catch
        {
        }
        return EnginePaths.DefaultLegacyRoot;
    }

    ProfileEngine EnsureEngine()
    {
        lock (_engineGate)
        {
            if (_engine != null) return _engine;
            var services = _engineServices ?? EngineRuntime.CreateDefault(_enginePaths);
            _engine = new ProfileEngine(services, _enginePaths);
            return _engine;
        }
    }

    public void InitializeEngine()
    {
        if (PreviewOnly) return;
        try { EnsureEngine().EnsureInitialized(); }
        catch { }
    }

    public void SetModeConfigValue(string path, JsonNode? value)
    {
        try
        {
            if (PreviewOnly)
            {
                if (_previewModes.SetValue(path, value))
                {
                    NotifySettingsChanged();
                    NotifyStateChanged();
                }
                return;
            }
            var engine = EnsureEngine();
            if (!engine.Modes.SetValue(path, value)) return;
            engine.Modes.Save(engine.Services.Files, engine.Paths.ModesPath);
            NotifySettingsChanged();
            NotifyStateChanged();
        }
        catch (Exception ex)
        {
            LastMessage = ex.Message;
            LastMessageIsError = true;
            NotifyStateChanged();
        }
    }

    public async Task<ProcessKillResult> KillProcessAsync(int pid)
    {
        if (PreviewOnly)
            return new ProcessKillResult(false, "Просмотр интерфейса: завершение процессов отключено.");
        var monitor = Monitor;
        if (monitor == null)
            return new ProcessKillResult(false, "Мониторинг недоступен.");
        return await Task.Run(() => monitor.KillProcess(pid)).ConfigureAwait(false);
    }

    public static ProfileDefinition? FindProfile(string? key) =>
        Profiles.FirstOrDefault(p => p.Key == key);

    public void UpdateSettings(Action<AppSettings> update, bool refreshProfile = false)
    {
        update(Settings);
        Settings.Save();
        if (refreshProfile)
            RestoreActiveProfile();
        NotifySettingsChanged();
        NotifyStateChanged();
    }

    public void RestoreActiveProfile()
    {
        if (PreviewOnly) return; // No powercfg or owner files in visual preview.
        try
        {
            var engine = EnsureEngine();
            engine.EnsureInitialized();
            var activeScheme = engine.Services.Power.GetActivePlan();
            if (string.IsNullOrEmpty(activeScheme))
                return;
            var batteryJson = engine.Services.Files.ReadAllText(engine.Paths.StatePath);
            RestoreDetectedProfile(activeScheme, batteryJson, engine.Log.ReadAll());
        }
        catch
        {
            // Не удалось прочитать состояние — не блокируем запуск.
        }
    }

    // Read-only detection seam: an actual no-match must clear the old highlight.
    // Unknown scheme/read failure is not evidence of a change and preserves it.
    internal void RestoreDetectedProfile(string? activeScheme, string? batteryJson, IEnumerable<string> logLines)
    {
        if (PreviewOnly || string.IsNullOrWhiteSpace(activeScheme)) return;
        var battery = batteryJson == null ? null : ParseBatteryPlan(batteryJson);
        ActiveProfile = battery != null && string.Equals(battery, activeScheme, StringComparison.OrdinalIgnoreCase)
            ? "0" : MatchLastResultLog(logLines, activeScheme);
        NotifyStateChanged();
    }

    public async Task<ApplyResult?> ApplyStartupProfileIfNeededAsync()
    {
        if (PreviewOnly) return null;
        string? key;
        try
        {
            var engine = EnsureEngine();
            if (!engine.ShouldApplyStartupProfile(out key) || key == null) return null;
        }
        catch
        {
            return null;
        }
        return await ApplyProfileAsync(key).ConfigureAwait(false);
    }

    public async Task<ApplyResult?> ApplyAutonomyOnBatteryIfNeededAsync()
    {
        if (PreviewOnly) return null;
        try
        {
            var engine = EnsureEngine();
            if (!engine.ShouldApplyAutonomyOnBattery()) return null;
        }
        catch
        {
            return null;
        }
        return await ApplyProfileAsync("0").ConfigureAwait(false);
    }

    public async Task<ApplyResult> ApplyProfileAsync(string key)
    {
        if (PreviewOnly)
        {
            var blocked = new ApplyResult(false, "PREVIEW",
                "Просмотр интерфейса: режимы отключены. RyzenAdj и питание не изменяются.", ActiveProfile, false);
            SetResultState(blocked);
            return blocked;
        }
        if (key is not ("0" or "1" or "2" or "3" or "R"))
        {
            return new ApplyResult(false, "ERROR", $"Неизвестный профиль: {key}", ActiveProfile, false);
        }

        // Latest-wins coalescing queue: if a switch is already running, immediately
        // retarget UI/BusyKey to the new selection and run it right after the atomic
        // in-flight apply finishes (skipping any intermediate superseded clicks).
        TaskCompletionSource<ApplyResult>? queuedTcs = null;
        lock (_applyGate)
        {
            if (IsBusy)
            {
                if (string.Equals(BusyKey, key, StringComparison.Ordinal) && _pendingTcs != null)
                {
                    queuedTcs = _pendingTcs;
                }
                else
                {
                    _pendingTcs?.TrySetResult(new ApplyResult(true, "SUPERSEDED", "Заменено новым выбором.", ActiveProfile, false));
                    queuedTcs = new TaskCompletionSource<ApplyResult>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _pendingKey = key;
                    _pendingTcs = queuedTcs;
                    BusyKey = key;
                }
            }
            else
            {
                IsBusy = true;
                BusyKey = key;
                _pendingKey = null;
                _pendingTcs = null;
            }
        }

        if (queuedTcs != null)
        {
            NotifyStateChanged();
            return await queuedTcs.Task.ConfigureAwait(false);
        }

        NotifyStateChanged();

        string currentKey = key;
        TaskCompletionSource<ApplyResult>? currentTcs = null;
        ApplyResult firstCallerResult = new(false, "ERROR", "Не выполнено.", ActiveProfile, false);
        bool firstCallerDone = false;

        while (true)
        {
            var elapsed = Stopwatch.StartNew();
            var result = await RunEngineAsync(currentKey).ConfigureAwait(false);

            if (!firstCallerDone)
            {
                firstCallerResult = result;
                firstCallerDone = true;
            }
            currentTcs?.TrySetResult(result);

            string? nextKey;
            TaskCompletionSource<ApplyResult>? nextTcs;
            lock (_applyGate)
            {
                LastApplyMilliseconds = elapsed.ElapsedMilliseconds;
                if (_pendingKey != null)
                {
                    nextKey = _pendingKey;
                    nextTcs = _pendingTcs;
                    _pendingKey = null;
                    _pendingTcs = null;
                    BusyKey = nextKey;
                }
                else
                {
                    nextKey = null;
                    nextTcs = null;
                    IsBusy = false;
                    BusyKey = null;
                }
            }

            if (nextKey != null)
            {
                currentKey = nextKey;
                currentTcs = nextTcs;
                NotifyStateChanged();
                continue;
            }

            SetResultState(result);
            return firstCallerResult;
        }
    }

    async Task<ApplyResult> RunEngineAsync(string key)
    {
        try
        {
            var engine = EnsureEngine();
            engine.EnsureInitialized();
            var task = Task.Run(() => engine.Apply(key));
            EngineApplyResult result;
            try
            {
                result = await task.WaitAsync(_scriptTimeout).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                return new ApplyResult(false, "ERROR",
                    $"Движок не ответил за {_scriptTimeout.TotalSeconds:0} сек и был остановлен.",
                    ActiveProfile, false);
            }
            if (result.Success)
                ActiveProfile = result.ActiveKey;
            return new ApplyResult(result.Success, result.Status, result.Detail, ActiveProfile, result.BrightnessWarning);
        }
        catch (Exception ex)
        {
            return new ApplyResult(false, "ERROR", ex.Message, ActiveProfile, false);
        }
    }

    void SetResultState(ApplyResult result)
    {
        if (result.Success)
        {
            LastMessage = result.BrightnessWarning || Regex.IsMatch(result.Detail, "не подтвержд", RegexOptions.IgnoreCase)
                ? result.Detail
                : null;
            LastMessageIsError = false;
        }
        else
        {
            LastMessage = result.Detail;
            LastMessageIsError = true;
        }

        NotifyStateChanged();
        NotifyProfileApplied(result);
    }

    public static string? ParseBatteryPlan(string json)
    {
        try
        {
            var state = JsonNode.Parse(json);
            return state?["BatteryPlan"]?.GetValue<string>();
        }
        catch
        {
            return null;
        }
    }

    public static string? ParseActiveSchemeGuid(string powercfgOutput)
    {
        var m = Regex.Match(powercfgOutput, @"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
        return m.Success ? m.Value : null;
    }

    public static string? MatchLastResultLog(IEnumerable<string> lines, string activeSchemeGuid)
    {
        foreach (var l in lines.Reverse())
        {
            var m = Regex.Match(l.Trim(), @"^Profile key=([123]); scheme=([0-9a-fA-F\-]+)$");
            if (m.Success && string.Equals(m.Groups[2].Value, activeSchemeGuid, StringComparison.OrdinalIgnoreCase))
                return m.Groups[1].Value;
        }
        return null;
    }

    public static ApplyResult ParseApplyResultJson(string jsonText, string requestedKey, string? previousActiveKey)
    {
        try
        {
            var result = JsonNode.Parse(jsonText);
            var status = result?["Status"]?.GetValue<string>() ?? "ERROR";
            var detail = result?["Detail"]?.GetValue<string>() ?? "";
            var brightnessWarn = result?["BrightnessWarning"]?.GetValue<bool>() ?? false;

            if (status is "ACTIVE" or "RESTORED")
            {
                var nextActive = status == "RESTORED" ? null : requestedKey;
                return new ApplyResult(true, status, detail, nextActive, brightnessWarn);
            }

            return new ApplyResult(false, status, string.IsNullOrWhiteSpace(detail) ? "Не удалось переключить режим." : detail, previousActiveKey, false);
        }
        catch (Exception ex)
        {
            return new ApplyResult(false, "ERROR", $"Ошибка разбора ответа скрипта: {ex.Message}", previousActiveKey, false);
        }
    }

    void NotifyStateChanged()
    {
        if (_uiContext != null && SynchronizationContext.Current != _uiContext)
            _uiContext.Post(_ => StateChanged?.Invoke(), null);
        else
            StateChanged?.Invoke();
    }

    void NotifyProfileApplied(ApplyResult result)
    {
        if (_uiContext != null && SynchronizationContext.Current != _uiContext)
            _uiContext.Post(_ => ProfileApplied?.Invoke(result), null);
        else
            ProfileApplied?.Invoke(result);
    }

    void NotifySettingsChanged()
    {
        if (_uiContext != null && SynchronizationContext.Current != _uiContext)
            _uiContext.Post(_ => SettingsChanged?.Invoke(), null);
        else
            SettingsChanged?.Invoke();
    }

    public void Dispose()
    {
        try
        {
            Monitor?.Stop();
            Monitor?.Dispose();
        }
        catch
        {
        }
    }
}
