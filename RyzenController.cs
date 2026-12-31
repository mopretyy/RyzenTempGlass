using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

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

public sealed class RyzenController
{
    public static readonly IReadOnlyList<ProfileDefinition> Profiles =
    [
        new("0", "Автономия", "От батареи", Color.FromArgb(102, 221, 181)),
        new("1", "Тихий режим", "Без шума", Color.FromArgb(128, 202, 255)),
        new("2", "Баланс", "Обычный", Color.FromArgb(185, 171, 255)),
        new("3", "Мощность", "Для игр", Color.FromArgb(255, 189, 133))
    ];

    static readonly string PowerShellExe = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.System),
        @"WindowsPowerShell\v1.0\powershell.exe");

    readonly TimeSpan _scriptTimeout;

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

    public event Action? StateChanged;
    public event Action<ApplyResult>? ProfileApplied;
    public event Action? SettingsChanged;

    public RyzenController(AppSettings settings, TimeSpan? scriptTimeout = null, bool previewOnly = false)
    {
        Settings = settings;
        PreviewOnly = previewOnly;
        _scriptTimeout = scriptTimeout ?? TimeSpan.FromSeconds(60);
        _uiContext = SynchronizationContext.Current;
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
            var (appRoot, classicRoot) = Settings.ResolvePaths();
            var activeScheme = GetActivePowerPlan();
            if (string.IsNullOrEmpty(activeScheme))
                return;

            var battStatePath = Path.Combine(appRoot, "RyzenBattery.state.json");
            var logPath = Path.Combine(classicRoot, "Ryzen Last Result.log");
            RestoreDetectedProfile(activeScheme,
                File.Exists(battStatePath) ? File.ReadAllText(battStatePath, Encoding.UTF8) : null,
                File.Exists(logPath) ? File.ReadAllLines(logPath) : []);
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

        var menuScript = Settings.GetMenuScriptPath();
        if (!File.Exists(menuScript))
        {
            var missing = new ApplyResult(
                false,
                "ERROR",
                $"Не найден скрипт: {menuScript}. Укажите папку RyzenAdj в настройках.",
                ActiveProfile,
                false);
            LastMessage = missing.Detail;
            LastMessageIsError = true;
            NotifyStateChanged();
            NotifyProfileApplied(missing);
            return missing;
        }

        // Latest-wins coalescing queue: if a switch is already running, immediately
        // retarget UI/BusyKey to the new selection and run it right after the atomic
        // in-flight script finishes (skipping any intermediate superseded clicks).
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
            var scriptPath = Settings.GetMenuScriptPath();
            var result = await RunProfileScriptAsync(scriptPath, currentKey).ConfigureAwait(false);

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

    async Task<ApplyResult> RunProfileScriptAsync(string menuScript, string key)
    {
        if (!File.Exists(menuScript))
        {
            return new ApplyResult(
                false,
                "ERROR",
                $"Не найден скрипт: {menuScript}. Укажите папку RyzenAdj в настройках.",
                ActiveProfile,
                false);
        }

        var resultFile = Path.Combine(Path.GetTempPath(), $"RyzenTempGlass-{Guid.NewGuid():N}.json");
        try
        {
            var args = $"-NoLogo -NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass" +
                       $" -File \"{menuScript}\"" +
                       $" -ApplyProfile {key}" +
                       $" -ResultPath \"{resultFile}\"";

            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = PowerShellExe,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true
                }
            };

            // Starting Windows PowerShell can block for hundreds of milliseconds.
            // Keep that startup work off the UI thread; no artificial switching delay.
            await Task.Run(() => proc.Start()).ConfigureAwait(false);
            var stderrTask = proc.StandardError.ReadToEndAsync();

            using var cts = new CancellationTokenSource(_scriptTimeout);
            try
            {
                await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                throw new TimeoutException("Скрипт не ответил за 60 сек и был остановлен.");
            }

            var exitCode = proc.ExitCode;
            var stderr = (await stderrTask.ConfigureAwait(false)).Trim();

            if (exitCode == 0 && File.Exists(resultFile))
            {
                var jsonText = await File.ReadAllTextAsync(resultFile, Encoding.UTF8).ConfigureAwait(false);
                var parsed = ParseApplyResultJson(jsonText, key, ActiveProfile);
                if (parsed.Success)
                    ActiveProfile = parsed.ActiveKey;
                return parsed;
            }

            var errSuffix = string.IsNullOrWhiteSpace(stderr) ? "" : $": {stderr}";
            return new ApplyResult(
                false,
                "ERROR",
                $"Нет ответа от скрипта (exitCode={exitCode}){errSuffix}",
                ActiveProfile,
                false);
        }
        catch (Exception ex)
        {
            return new ApplyResult(false, "ERROR", ex.Message, ActiveProfile, false);
        }
        finally
        {
            try { if (File.Exists(resultFile)) File.Delete(resultFile); } catch { }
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

    static string? GetActivePowerPlan()
    {
        try
        {
            using var proc = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "powercfg.exe"),
                    Arguments = "/getactivescheme",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true
                }
            };
            proc.Start();
            var output = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(5000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return null;
            }
            return ParseActiveSchemeGuid(output);
        }
        catch
        {
            return null;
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
}
