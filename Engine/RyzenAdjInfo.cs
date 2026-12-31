using System.Globalization;
using System.Text.RegularExpressions;

namespace RyzenTempGlass.Engine;

public sealed class RyzenAdjInfo
{
    static readonly Regex RowRegex = new(@"^\s*\|\s*([^|]+?)\s*\|\s*([0-9]+(?:\.[0-9]+)?)\s*\|", RegexOptions.Compiled);

    public IReadOnlyDictionary<string, decimal> Values { get; init; } = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
    public decimal? StapmLimit { get; init; }
    public decimal? FastLimit { get; init; }
    public decimal? SlowLimit { get; init; }
    public decimal? TctlTemp { get; init; }
    public int TctlRowCount { get; init; }

    public static RyzenAdjInfo Parse(string? output)
    {
        var values = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in (output ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            var m = RowRegex.Match(raw);
            if (!m.Success) continue;
            var name = m.Groups[1].Value.Trim();
            if (!decimal.TryParse(m.Groups[2].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var value)) continue;
            values[name] = value;
            counts[name] = counts.TryGetValue(name, out var count) ? count + 1 : 1;
        }

        return new RyzenAdjInfo
        {
            Values = values,
            StapmLimit = Lookup(values, "STAPM LIMIT"),
            FastLimit = Lookup(values, "PPT LIMIT FAST", "FAST LIMIT"),
            SlowLimit = Lookup(values, "PPT LIMIT SLOW", "SLOW LIMIT"),
            TctlTemp = Lookup(values, "THM LIMIT CORE"),
            TctlRowCount = counts.TryGetValue("THM LIMIT CORE", out var rows) ? rows : 0,
        };
    }

    static decimal? Lookup(IReadOnlyDictionary<string, decimal> values, params string[] names)
    {
        foreach (var name in names)
            if (values.TryGetValue(name, out var value)) return value;
        return null;
    }

    // Same rule as Apply_Ryzen_Profile.cmd: exactly one THM LIMIT CORE row and it equals the target.
    public bool ConfirmsTctl(decimal target) =>
        TctlRowCount == 1 && TctlTemp.HasValue && TctlTemp.Value == target;

    public bool ConfirmsStapm(decimal watts) =>
        StapmLimit.HasValue && StapmLimit.Value == watts;

    public bool ConfirmsFast(decimal watts) =>
        FastLimit.HasValue && FastLimit.Value == watts;

    public bool ConfirmsSlow(decimal watts) =>
        SlowLimit.HasValue && SlowLimit.Value == watts;
}
