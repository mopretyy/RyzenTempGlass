using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Nodes;

namespace RyzenTempGlass.Engine;

public sealed record MigrationResult(
    bool AlreadyMigrated,
    bool StateImported,
    bool ModesImported,
    bool LenovoStateImported,
    bool LogImported,
    bool LegacyTaskDisabled,
    IReadOnlyList<string> Notes);

public static class LegacyMigration
{
    public const string LegacyProfileTaskName = @"\RyzenProfile";
    public const string AppTaskName = @"\Ryzen Temp";

    public static MigrationResult Run(EngineServices services, EnginePaths paths, ModeConfig modes)
    {
        var files = services.Files;
        var notes = new List<string>();
        if (files.FileExists(paths.MigrationMarkerPath))
            return new MigrationResult(true, false, false, false, false, false, notes);

        var stateImported = false;
        var modesImported = false;
        var lenovoImported = false;
        var logImported = false;
        var taskDisabled = false;

        try
        {
            if (!files.FileExists(paths.StatePath) && files.FileExists(paths.LegacyStatePath))
            {
                var text = files.ReadAllText(paths.LegacyStatePath);
                if (!string.IsNullOrWhiteSpace(text))
                {
                    files.WriteAllText(paths.StatePath, text);
                    stateImported = true;
                    notes.Add("state.json imported from " + paths.LegacyStatePath);
                }
            }
        }
        catch (Exception ex) { notes.Add("state import failed: " + ex.Message); }

        try
        {
            if (!files.FileExists(paths.LenovoStatePath) && files.FileExists(paths.LegacyLenovoStatePath))
            {
                var text = files.ReadAllText(paths.LegacyLenovoStatePath)?.Trim();
                if (!string.IsNullOrWhiteSpace(text))
                {
                    files.WriteAllText(paths.LenovoStatePath, text);
                    lenovoImported = true;
                    notes.Add("lenovo.state imported from " + paths.LegacyLenovoStatePath);
                }
            }
        }
        catch (Exception ex) { notes.Add("lenovo state import failed: " + ex.Message); }

        try
        {
            if (!files.FileExists(paths.ModesPath) && files.FileExists(paths.LegacyProfileConfigPath))
            {
                var text = files.ReadAllText(paths.LegacyProfileConfigPath);
                var temperature = ParseLegacyTemperature(text);
                var key = temperature switch { 60 => "1", 75 => "2", 95 => "3", _ => null };
                if (key != null)
                {
                    modes.SetSavedProfileKey(key);
                    modesImported = true;
                    notes.Add($"modes.json savedProfileKey={key} from legacy Temperature={temperature}");
                }
                else
                {
                    notes.Add("legacy RyzenProfile.config.json has unsupported Temperature; saved profile kept default");
                }
                modes.Save(files, paths.ModesPath);
            }
            else if (!files.FileExists(paths.ModesPath))
            {
                modes.Save(files, paths.ModesPath);
            }
        }
        catch (Exception ex) { notes.Add("modes import failed: " + ex.Message); }

        try
        {
            if (files.FileExists(paths.LegacyLogPath))
            {
                var legacy = files.ReadAllText(paths.LegacyLogPath);
                if (!string.IsNullOrWhiteSpace(legacy))
                {
                    var prefix = legacy.EndsWith('\n') ? legacy : legacy + "\n";
                    files.AppendAllText(paths.LogPath, prefix);
                    logImported = true;
                    notes.Add("legacy log imported into engine.log");
                }
            }
        }
        catch (Exception ex) { notes.Add("legacy log import failed: " + ex.Message); }

        try
        {
            if (services.ScheduledTasks.Exists(LegacyProfileTaskName) &&
                services.ScheduledTasks.IsEnabled(LegacyProfileTaskName))
            {
                services.ScheduledTasks.Disable(LegacyProfileTaskName);
                taskDisabled = true;
                notes.Add("legacy scheduled task " + LegacyProfileTaskName + " disabled");
            }
        }
        catch (Exception ex) { notes.Add("legacy task disable failed: " + ex.Message); }

        try
        {
            var marker = new JsonObject
            {
                ["migratedAt"] = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture),
                ["legacyRoot"] = paths.LegacyRoot,
                ["stateImported"] = stateImported,
                ["modesImported"] = modesImported,
                ["lenovoStateImported"] = lenovoImported,
                ["logImported"] = logImported,
                ["legacyTaskDisabled"] = taskDisabled,
                ["notes"] = new JsonArray(notes.ConvertAll(n => (JsonNode?)JsonValue.Create(n)).ToArray()),
            };
            files.WriteAllText(paths.MigrationMarkerPath, marker.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { notes.Add("migration marker write failed: " + ex.Message); }

        return new MigrationResult(false, stateImported, modesImported, lenovoImported, logImported, taskDisabled, notes);
    }

    public static int? ParseLegacyTemperature(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var node = JsonNode.Parse(json);
            if (node is not JsonObject obj) return null;
            var raw = obj["Temperature"];
            if (raw is JsonValue value)
            {
                if (value.TryGetValue<int>(out var number)) return number;
                if (value.TryGetValue<string>(out var text) && int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)) return parsed;
                if (value.TryGetValue<double>(out var d)) return (int)Math.Round(d);
            }
            return null;
        }
        catch
        {
            return null;
        }
    }
}
