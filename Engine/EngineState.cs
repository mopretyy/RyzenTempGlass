using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RyzenTempGlass.Engine;

public sealed class EngineState
{
    public JsonObject Json { get; }

    public EngineState(JsonObject json)
    {
        Json = json;
    }

    public static EngineState? Load(IEngineFileSystem fs, string path)
    {
        var text = fs.ReadAllText(path);
        if (string.IsNullOrWhiteSpace(text)) return null;
        try
        {
            var node = JsonNode.Parse(text);
            if (node is not JsonObject obj) return null;
            return new EngineState(obj);
        }
        catch
        {
            return null;
        }
    }

    public void Save(IEngineFileSystem fs, string path)
    {
        var tmp = path + ".tmp";
        fs.WriteAllText(tmp, Json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        fs.MoveFile(tmp, path, overwrite: true);
    }

    public bool Has(string name) => Json.ContainsKey(name);

    public string? GetString(string name) =>
        Json[name] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    public void SetString(string name, string? value) => Json[name] = value;

    public string? PreviousPlan
    {
        get => GetString("PreviousPlan");
        set => Json["PreviousPlan"] = value;
    }

    public string? BatteryPlan
    {
        get => GetString("BatteryPlan");
        set => Json["BatteryPlan"] = value;
    }

    public JsonObject? GpuPrefs => Json["GpuPrefs"] as JsonObject;

    public void SetGpuPrefs(JsonObject prefs) => Json["GpuPrefs"] = prefs;

    public IReadOnlyList<string> DgpuDisabled
    {
        get
        {
            if (Json["DgpuDisabled"] is not JsonArray array) return [];
            var ids = new List<string>();
            foreach (var item in array)
            {
                if (item is JsonValue value && value.TryGetValue<string>(out var id) && !string.IsNullOrWhiteSpace(id))
                    ids.Add(id);
            }
            return ids;
        }
    }

    public static string? NormalizeGuid(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        return Guid.TryParse(raw.Trim(), out var guid) ? guid.ToString("D") : null;
    }
}
