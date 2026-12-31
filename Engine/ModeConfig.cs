using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace RyzenTempGlass.Engine;

public sealed class ModeConfig
{
    sealed record FieldDef(string Path, string Label, string Unit, int Min, int Max, int Step, string Group, string Type, bool Nullable = false);

    const string GroupAutonomy = "Автономия";
    const string GroupQuiet = "Тихий режим";
    const string GroupBalance = "Баланс";
    const string GroupPower = "Мощность";
    const string GroupStartup = "Запуск";

    public const int CurrentVersion = 3;
    const int V1AutonomyStapmMw = 15000;
    const int V1AutonomyFastMw = 18000;
    const int V1AutonomySlowMw = 15000;
    const int V2AutonomyStapmMw = 9000;
    const int V2AutonomyFastMw = 10000;
    const int V2AutonomySlowMw = 9000;
    const int DefaultAutonomyStapmMw = 8000;
    const int DefaultAutonomyFastMw = 8500;
    const int DefaultAutonomySlowMw = 8000;

    static readonly Regex TemperaturePathRegex = new(@"^modes\.([123])\.(TemperatureC|TctlTempC)$", RegexOptions.Compiled);
    static readonly FieldDef[] Fields = BuildFields();
    static readonly Dictionary<string, FieldDef> FieldsByPath = Fields.ToDictionary(f => f.Path, StringComparer.Ordinal);

    public JsonObject Json { get; }

    public ModeConfig(JsonObject json)
    {
        Json = json ?? throw new ArgumentNullException(nameof(json));
    }

    public static ModeConfig CreateDefault()
    {
        var json = new JsonObject
        {
            ["version"] = CurrentVersion,
            ["startup"] = new JsonObject
            {
                ["applyTemperatureProfileOnAc"] = true,
                ["applyAutonomyOnBattery"] = true,
                ["savedProfileKey"] = "2",
            },
            ["modes"] = new JsonObject
            {
                ["0"] = new JsonObject
                {
                    ["CpuMinPercentDc"] = 5,
                    ["CpuMaxPercentDc"] = 30,
                    ["CpuMaxPercentAc"] = 100,
                    ["BoostModeDc"] = 0,
                    ["BoostModeAc"] = 2,
                    ["EppDc"] = 100,
                    ["EnergySaverBrightnessDc"] = 100,
                    ["EnergySaverBatteryThresholdDc"] = 100,
                    ["DisplayIdleSecondsDc"] = 120,
                    ["WifiPowerSavingDc"] = 2,
                    ["PcieAspmDc"] = 2,
                    ["UsbSelectiveSuspendDc"] = 1,
                    ["EnergySaverPolicyDc"] = 1,
                    ["AmdPowerPlayDc"] = 0,
                    ["MinCoresDc"] = 10,
                    ["IdleDemoteDc"] = 20,
                    ["IdlePromoteDc"] = 40,
                    ["NvmeIdleTimeoutDc"] = 100,
                    ["DiskIdleTimeoutA"] = 50,
                    ["DiskIdleTimeoutB"] = 1000,
                    ["DiskIdleTimeoutC"] = 100,
                    ["StapmLimitMw"] = DefaultAutonomyStapmMw,
                    ["FastLimitMw"] = DefaultAutonomyFastMw,
                    ["SlowLimitMw"] = DefaultAutonomySlowMw,
                    ["HwinfoSensorIntervalMs"] = 10000,
                    ["HwinfoEcScanRate"] = 10,
                    ["HwinfoGpuI2C"] = 0,
                    ["HwinfoGpuI2CNvapi"] = 0,
                    ["HwinfoRestart"] = true,
                    ["GpuPrefsEnabled"] = true,
                    ["LenovoQuietEnabled"] = true,
                    ["ChromeSpeechEnabled"] = true,
                },
                ["1"] = new JsonObject
                {
                    ["TemperatureC"] = 60,
                    ["CpuMaxPercent"] = 50,
                    ["BoostMode"] = 0,
                    ["StapmLimitMw"] = 18000,
                    ["FastLimitMw"] = 22000,
                    ["SlowLimitMw"] = 18000,
                    ["TctlTempC"] = 60,
                },
                ["2"] = new JsonObject
                {
                    ["TemperatureC"] = 75,
                    ["CpuMaxPercent"] = 100,
                    ["BoostMode"] = 2,
                    ["StapmLimitMw"] = null,
                    ["FastLimitMw"] = null,
                    ["SlowLimitMw"] = null,
                    ["TctlTempC"] = 75,
                },
                ["3"] = new JsonObject
                {
                    ["TemperatureC"] = 95,
                    ["CpuMaxPercent"] = 100,
                    ["BoostMode"] = 2,
                    ["StapmLimitMw"] = 45000,
                    ["FastLimitMw"] = 54000,
                    ["SlowLimitMw"] = 45000,
                    ["TctlTempC"] = 95,
                },
            },
        };
        return new ModeConfig(json);
    }

    public static ModeConfig Load(IEngineFileSystem fs, string path)
    {
        try
        {
            var text = fs.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text)) return CreateDefault();
            text = text.TrimStart('\uFEFF');

            JsonNode? parsed;
            try
            {
                parsed = JsonNode.Parse(text);
            }
            catch
            {
                return CreateDefault();
            }

            if (parsed is not JsonObject actual) return CreateDefault();

            var defaults = CreateDefault();
            var merged = MergeDefaults(defaults.Json, actual);
            var config = new ModeConfig(merged);
            var migrated = config.MigrateToCurrentVersion(actual);
            config.NormalizeSavedProfileKey();
            if (migrated)
            {
                try { config.Save(fs, path); }
                catch { }
            }
            return config;
        }
        catch
        {
            return CreateDefault();
        }
    }

    public void Save(IEngineFileSystem fs, string path)
    {
        var tmp = path + ".tmp";
        fs.WriteAllText(tmp, Json.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        fs.MoveFile(tmp, path, overwrite: true);
    }

    public JsonObject ToJson() => JsonNode.Parse(Json.ToJsonString()) as JsonObject ?? new JsonObject();

    public JsonArray BuildSchema()
    {
        var schema = new JsonArray();
        foreach (var field in Fields)
        {
            schema.Add(new JsonObject
            {
                ["path"] = field.Path,
                ["label"] = field.Label,
                ["unit"] = field.Unit,
                ["min"] = field.Min,
                ["max"] = field.Max,
                ["step"] = field.Step,
                ["group"] = field.Group,
                ["type"] = field.Type,
            });
        }
        return schema;
    }

    public JsonNode? GetValue(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        JsonNode? current = Json;
        foreach (var part in path.Split('.'))
        {
            if (current is not JsonObject obj) return null;
            if (!obj.TryGetPropertyValue(part, out current)) return null;
        }
        return current;
    }

    public bool SetValue(string path, JsonNode? value)
    {
        if (string.IsNullOrEmpty(path) || !FieldsByPath.TryGetValue(path, out var field)) return false;

        if (field.Type == "bool")
        {
            if (!TryReadBool(value, out var flag)) return false;
            SetPath(path, JsonValue.Create(flag));
            return true;
        }

        if (value is null)
        {
            if (!field.Nullable) return false;
            SetPath(path, null);
            return true;
        }

        if (value is not JsonValue jsonValue || !TryReadDouble(jsonValue, out var number) || double.IsNaN(number)) return false;

        var clamped = number;
        if (clamped < field.Min) clamped = field.Min;
        else if (clamped > field.Max) clamped = field.Max;
        var rounded = (int)Math.Round(clamped);
        if (rounded < field.Min) rounded = field.Min;
        else if (rounded > field.Max) rounded = field.Max;

        string? tctlPath = null;
        int? oldTemperature = null;
        int? oldTctl = null;
        var match = TemperaturePathRegex.Match(path);
        if (match.Success && match.Groups[2].Value == "TemperatureC")
        {
            tctlPath = "modes." + match.Groups[1].Value + ".TctlTempC";
            oldTemperature = AsInt(GetValue(path));
            oldTctl = AsInt(GetValue(tctlPath));
        }

        SetPath(path, JsonValue.Create(rounded));

        if (tctlPath != null && oldTctl == oldTemperature)
            SetPath(tctlPath, JsonValue.Create(rounded));

        return true;
    }

    public int GetInt(string path, int fallback = 0) => AsInt(GetValue(path)) ?? fallback;

    public int? GetNullableInt(string path) => AsInt(GetValue(path));

    public bool GetBool(string path, bool fallback = false) => TryReadBool(GetValue(path), out var value) ? value : fallback;

    public string? GetString(string path, string? fallback = null)
    {
        var node = GetValue(path);
        if (node is JsonValue value && value.TryGetValue<string>(out var text)) return text;
        if (node is JsonValue raw && raw.TryGetValue<JsonElement>(out var element) && element.ValueKind == JsonValueKind.String)
            return element.GetString();
        return fallback;
    }

    public bool HasPath(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;
        JsonNode? current = Json;
        foreach (var part in path.Split('.'))
        {
            if (current is not JsonObject obj) return false;
            if (!obj.TryGetPropertyValue(part, out current)) return false;
        }
        return true;
    }

    public bool ApplyTemperatureProfileOnAc => GetBool("startup.applyTemperatureProfileOnAc", true);

    public bool ApplyAutonomyOnBattery => GetBool("startup.applyAutonomyOnBattery", true);

    public string SavedProfileKey => NormalizeProfileKey(GetString("startup.savedProfileKey"));

    public void SetSavedProfileKey(string key)
    {
        var startup = Json["startup"] as JsonObject;
        if (startup is null)
        {
            startup = new JsonObject();
            Json["startup"] = startup;
        }
        startup["savedProfileKey"] = NormalizeProfileKey(key);
    }

    public static int? AsInt(JsonNode? node)
    {
        if (node is not JsonValue value) return null;
        if (value.TryGetValue<int>(out var intValue)) return intValue;
        if (value.TryGetValue<long>(out var longValue)) return ClampLong(longValue);
        if (value.TryGetValue<double>(out var doubleValue)) return RoundToInt(doubleValue);
        if (value.TryGetValue<decimal>(out var decimalValue)) return RoundDecimal(decimalValue);
        if (value.TryGetValue<float>(out var floatValue)) return RoundToInt(floatValue);
        if (value.TryGetValue<string>(out var text)) return ParseIntString(text);
        if (value.TryGetValue<JsonElement>(out var element))
        {
            if (element.ValueKind == JsonValueKind.Number)
            {
                if (element.TryGetInt32(out var elementInt)) return elementInt;
                if (element.TryGetInt64(out var elementLong)) return ClampLong(elementLong);
                if (element.TryGetDouble(out var elementDouble)) return RoundToInt(elementDouble);
            }
            else if (element.ValueKind == JsonValueKind.String)
            {
                var elementText = element.GetString();
                if (elementText != null) return ParseIntString(elementText);
            }
        }
        return null;
    }

    static FieldDef[] BuildFields()
    {
        var list = new List<FieldDef>();

        void Mode0Number(string name, string label, string unit, int min, int max, int step) =>
            list.Add(new FieldDef($"modes.0.{name}", label, unit, min, max, step, GroupAutonomy, "number"));
        void Mode0Bool(string name, string label) =>
            list.Add(new FieldDef($"modes.0.{name}", label, "", 0, 1, 1, GroupAutonomy, "bool"));

        Mode0Number("CpuMinPercentDc", "Минимальная загрузка CPU (батарея)", "%", 0, 100, 1);
        Mode0Number("CpuMaxPercentDc", "Максимальная загрузка CPU (батарея)", "%", 0, 100, 1);
        Mode0Number("CpuMaxPercentAc", "Максимальная загрузка CPU (сеть)", "%", 0, 100, 1);
        Mode0Number("BoostModeDc", "Режим Boost (батарея)", "", 0, 2, 1);
        Mode0Number("BoostModeAc", "Режим Boost (сеть)", "", 0, 2, 1);
        Mode0Number("EppDc", "EPP (батарея)", "%", 0, 100, 1);
        Mode0Number("EnergySaverBrightnessDc", "Яркость энергосбережения (батарея)", "%", 0, 100, 1);
        Mode0Number("EnergySaverBatteryThresholdDc", "Порог энергосбережения (батарея)", "%", 0, 100, 1);
        Mode0Number("DisplayIdleSecondsDc", "Таймаут отключения экрана (батарея)", "с", 0, 3600, 10);
        Mode0Number("WifiPowerSavingDc", "Энергосбережение Wi-Fi (батарея)", "", 0, 3, 1);
        Mode0Number("PcieAspmDc", "PCIe ASPM (батарея)", "", 0, 2, 1);
        Mode0Number("UsbSelectiveSuspendDc", "USB Selective Suspend (батарея)", "", 0, 2, 1);
        Mode0Number("EnergySaverPolicyDc", "Политика энергосбережения (батарея)", "", 0, 2, 1);
        Mode0Number("AmdPowerPlayDc", "AMD PowerPlay (батарея)", "", 0, 2, 1);
        Mode0Number("MinCoresDc", "Минимальное число ядер (батарея)", "%", 0, 100, 1);
        Mode0Number("IdleDemoteDc", "Idle Demote (батарея)", "%", 0, 100, 1);
        Mode0Number("IdlePromoteDc", "Idle Promote (батарея)", "%", 0, 100, 1);
        Mode0Number("NvmeIdleTimeoutDc", "Таймаут простоя NVMe (батарея)", "с", 0, 3600, 10);
        Mode0Number("DiskIdleTimeoutA", "Таймаут простоя диска A", "с", 0, 60000, 10);
        Mode0Number("DiskIdleTimeoutB", "Таймаут простоя диска B", "с", 0, 60000, 10);
        Mode0Number("DiskIdleTimeoutC", "Таймаут простоя диска C", "с", 0, 60000, 10);
        Mode0Number("StapmLimitMw", "Лимит STAPM", "мВт", 0, 120000, 500);
        Mode0Number("FastLimitMw", "Лимит PPT Fast", "мВт", 0, 120000, 500);
        Mode0Number("SlowLimitMw", "Лимит PPT Slow", "мВт", 0, 120000, 500);
        Mode0Number("HwinfoSensorIntervalMs", "Интервал опроса датчиков HWiNFO", "мс", 500, 60000, 500);
        Mode0Number("HwinfoEcScanRate", "Частота сканирования EC HWiNFO", "", 1, 100, 1);
        Mode0Number("HwinfoGpuI2C", "HWiNFO: опрос GPU по I2C", "", 0, 1, 1);
        Mode0Number("HwinfoGpuI2CNvapi", "HWiNFO: опрос GPU по I2C NVAPI", "", 0, 1, 1);
        Mode0Bool("HwinfoRestart", "Перезапуск HWiNFO");
        Mode0Bool("GpuPrefsEnabled", "Применять настройки GPU");
        Mode0Bool("LenovoQuietEnabled", "Тихий режим Lenovo");
        Mode0Bool("ChromeSpeechEnabled", "Отключать голосовые сервисы Chrome");

        void ModeFields(string mode, string group)
        {
            void Add(string name, string label, string unit, int min, int max, int step, bool nullable = false) =>
                list.Add(new FieldDef($"modes.{mode}.{name}", label, unit, min, max, step, group, "number", nullable));

            Add("TemperatureC", "Целевая температура", "°C", 40, 110, 1);
            Add("CpuMaxPercent", "Максимальная загрузка CPU", "%", 5, 100, 1);
            Add("BoostMode", "Режим Boost", "", 0, 2, 1);
            Add("StapmLimitMw", "Лимит STAPM", "мВт", 0, 120000, 500, nullable: true);
            Add("FastLimitMw", "Лимит PPT Fast", "мВт", 0, 120000, 500, nullable: true);
            Add("SlowLimitMw", "Лимит PPT Slow", "мВт", 0, 120000, 500, nullable: true);
            Add("TctlTempC", "Температурный лимит Tctl", "°C", 40, 110, 1);
        }

        ModeFields("1", GroupQuiet);
        ModeFields("2", GroupBalance);
        ModeFields("3", GroupPower);

        list.Add(new FieldDef("startup.applyTemperatureProfileOnAc", "Применять температурный профиль при работе от сети", "", 0, 1, 1, GroupStartup, "bool"));
        list.Add(new FieldDef("startup.applyAutonomyOnBattery", "Включать «Автономию» при работе от батареи", "", 0, 1, 1, GroupStartup, "bool"));

        return list.ToArray();
    }

    static JsonObject MergeDefaults(JsonObject defaults, JsonObject actual)
    {
        foreach (var pair in actual)
        {
            if (!defaults.TryGetPropertyValue(pair.Key, out var defaultChild))
            {
                defaults[pair.Key] = pair.Value?.DeepClone();
                continue;
            }
            if (defaultChild is JsonObject defaultObject)
            {
                if (pair.Value is JsonObject actualObject)
                    MergeDefaults(defaultObject, actualObject);
                continue;
            }
            defaults[pair.Key] = pair.Value?.DeepClone();
        }
        return defaults;
    }

    bool MigrateToCurrentVersion(JsonObject actual)
    {
        var version = AsInt(actual["version"]);
        if (version is >= CurrentVersion) return false;

        var fromVersion = version ?? 1;
        if (fromVersion < 2)
            MigrateAutonomyLimits(V1AutonomyStapmMw, V1AutonomyFastMw, V1AutonomySlowMw, V2AutonomyStapmMw, V2AutonomyFastMw, V2AutonomySlowMw);
        if (fromVersion < 3)
            MigrateAutonomyLimits(V2AutonomyStapmMw, V2AutonomyFastMw, V2AutonomySlowMw, DefaultAutonomyStapmMw, DefaultAutonomyFastMw, DefaultAutonomySlowMw);

        Json["version"] = CurrentVersion;
        return true;
    }

    void MigrateAutonomyLimits(int oldStapm, int oldFast, int oldSlow, int newStapm, int newFast, int newSlow)
    {
        MigrateLimit("StapmLimitMw", oldStapm, newStapm);
        MigrateLimit("FastLimitMw", oldFast, newFast);
        MigrateLimit("SlowLimitMw", oldSlow, newSlow);
    }

    void MigrateLimit(string name, int oldDefault, int newDefault)
    {
        var path = "modes.0." + name;
        if (AsInt(GetValue(path)) != oldDefault) return;
        SetPath(path, JsonValue.Create(newDefault));
    }

    void NormalizeSavedProfileKey()
    {
        var startup = Json["startup"] as JsonObject;
        if (startup is null)
        {
            startup = new JsonObject();
            Json["startup"] = startup;
        }
        startup["savedProfileKey"] = SavedProfileKey;
    }

    void SetPath(string path, JsonNode? value)
    {
        var parts = path.Split('.');
        var current = Json;
        for (var i = 0; i < parts.Length - 1; i++)
        {
            if (current[parts[i]] is not JsonObject next)
            {
                next = new JsonObject();
                current[parts[i]] = next;
            }
            current = next;
        }
        current[parts[^1]] = value;
    }

    static string NormalizeProfileKey(string? key) => key is "1" or "2" or "3" ? key : "2";

    static bool TryReadBool(JsonNode? node, out bool result)
    {
        result = false;
        if (node is not JsonValue value) return false;
        if (value.TryGetValue<bool>(out var boolValue)) { result = boolValue; return true; }
        if (value.TryGetValue<string>(out var text))
        {
            var trimmed = text.Trim();
            if (string.Equals(trimmed, "true", StringComparison.OrdinalIgnoreCase)) { result = true; return true; }
            if (string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase)) { result = false; return true; }
            return false;
        }
        if (value.TryGetValue<JsonElement>(out var element))
        {
            if (element.ValueKind == JsonValueKind.True) { result = true; return true; }
            if (element.ValueKind == JsonValueKind.False) { result = false; return true; }
            if (element.ValueKind == JsonValueKind.String)
            {
                var elementText = element.GetString()?.Trim();
                if (string.Equals(elementText, "true", StringComparison.OrdinalIgnoreCase)) { result = true; return true; }
                if (string.Equals(elementText, "false", StringComparison.OrdinalIgnoreCase)) { result = false; return true; }
                return false;
            }
        }
        if (TryReadDouble(value, out var number) && !double.IsNaN(number))
        {
            if (number == 0) { result = false; return true; }
            if (number == 1) { result = true; return true; }
        }
        return false;
    }

    static bool TryReadDouble(JsonValue value, out double result)
    {
        result = 0;
        if (value.TryGetValue<double>(out var doubleValue)) { result = doubleValue; return true; }
        if (value.TryGetValue<int>(out var intValue)) { result = intValue; return true; }
        if (value.TryGetValue<long>(out var longValue)) { result = longValue; return true; }
        if (value.TryGetValue<decimal>(out var decimalValue)) { result = (double)decimalValue; return true; }
        if (value.TryGetValue<float>(out var floatValue)) { result = floatValue; return true; }
        if (value.TryGetValue<string>(out var text))
            return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out result);
        if (value.TryGetValue<JsonElement>(out var element))
        {
            if (element.ValueKind == JsonValueKind.Number) return element.TryGetDouble(out result);
            if (element.ValueKind == JsonValueKind.String && element.GetString() is string elementText)
                return double.TryParse(elementText.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out result);
        }
        return false;
    }

    static int ClampLong(long value)
    {
        if (value > int.MaxValue) return int.MaxValue;
        if (value < int.MinValue) return int.MinValue;
        return (int)value;
    }

    static int? RoundToInt(double value)
    {
        if (double.IsNaN(value)) return null;
        if (value >= int.MaxValue) return int.MaxValue;
        if (value <= int.MinValue) return int.MinValue;
        return (int)Math.Round(value);
    }

    static int? RoundDecimal(decimal value)
    {
        if (value >= int.MaxValue) return int.MaxValue;
        if (value <= int.MinValue) return int.MinValue;
        return (int)Math.Round(value);
    }

    static int? ParseIntString(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0) return null;
        if (int.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var integer)) return integer;
        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var number)) return RoundToInt(number);
        return null;
    }
}
