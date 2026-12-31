using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace RyzenTempGlass.Monitoring;

public static class BatteryStates
{
    public const string Discharging = "discharging";
    public const string Charging = "charging";
    public const string Full = "full";
    public const string Unknown = "unknown";
}

public sealed class WattsSnapshot
{
    public double? Battery { get; init; }
    public double? Apu { get; init; }
    public double? Charge { get; init; }
    public double? Total { get; init; }
}

public sealed class BatterySnapshot
{
    public int? Percent { get; init; }
    public double? RemainingWh { get; init; }
    public double? FullWh { get; init; }
    public int? MinutesLeft { get; init; }
    public double? Voltage { get; init; }
    public string State { get; init; } = BatteryStates.Unknown;
}

public sealed class CpuSnapshot
{
    public double? Percent { get; init; }
}

public sealed class GpuSnapshot
{
    public double? Percent { get; init; }
}

public sealed class MemorySnapshot
{
    public double? UsedGb { get; init; }
    public double? TotalGb { get; init; }
}

public sealed class ProcessSample
{
    public int Pid { get; init; }
    public string Name { get; init; } = "";
    public double CpuPercent { get; init; }
    public double GpuPercent { get; init; }
    public int MemoryMb { get; init; }
}

public sealed class MonitorSnapshot
{
    public static MonitorSnapshot Empty { get; } = new();

    public bool OnAc { get; init; }
    public WattsSnapshot Watts { get; init; } = new();
    public BatterySnapshot Battery { get; init; } = new();
    public CpuSnapshot Cpu { get; init; } = new();
    public GpuSnapshot Gpu { get; init; } = new();
    public MemorySnapshot Memory { get; init; } = new();
    public IReadOnlyList<ProcessSample> Processes { get; init; } = Array.Empty<ProcessSample>();

    public JsonNode ToJson()
    {
        var watts = Watts ?? new WattsSnapshot();
        var battery = Battery ?? new BatterySnapshot();
        var memory = Memory ?? new MemorySnapshot();

        var processes = new JsonArray();
        if (Processes != null)
        {
            foreach (var p in Processes)
            {
                if (p == null) continue;
                processes.Add(new JsonObject
                {
                    ["pid"] = p.Pid,
                    ["name"] = p.Name ?? "",
                    ["cpuPercent"] = Number(p.CpuPercent),
                    ["gpuPercent"] = Number(p.GpuPercent),
                    ["memoryMb"] = p.MemoryMb
                });
            }
        }

        return new JsonObject
        {
            ["onAc"] = OnAc,
            ["watts"] = new JsonObject
            {
                ["battery"] = Number(watts.Battery),
                ["apu"] = Number(watts.Apu),
                ["charge"] = Number(watts.Charge),
                ["total"] = Number(watts.Total)
            },
            ["battery"] = new JsonObject
            {
                ["percent"] = Number(battery.Percent),
                ["remainingWh"] = Number(battery.RemainingWh),
                ["fullWh"] = Number(battery.FullWh),
                ["minutesLeft"] = Number(battery.MinutesLeft),
                ["voltage"] = Number(battery.Voltage),
                ["state"] = battery.State ?? BatteryStates.Unknown
            },
            ["cpu"] = new JsonObject
            {
                ["percent"] = Number(Cpu?.Percent)
            },
            ["gpu"] = new JsonObject
            {
                ["percent"] = Number(Gpu?.Percent)
            },
            ["memory"] = new JsonObject
            {
                ["usedGb"] = Number(memory.UsedGb),
                ["totalGb"] = Number(memory.TotalGb)
            },
            ["processes"] = processes
        };
    }

    static JsonNode? Number(double? value) =>
        value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value)
            ? JsonValue.Create(value.Value)
            : null;

    static JsonNode? Number(int? value) =>
        value.HasValue ? JsonValue.Create(value.Value) : null;
}
