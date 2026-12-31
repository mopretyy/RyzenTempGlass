using System;
using System.Collections.Generic;
using System.Linq;

namespace RyzenTempGlass.Monitoring;

internal readonly record struct BatterySample(
    bool Present,
    bool OnAc,
    bool Charging,
    bool Discharging,
    double? DischargeRateMw,
    double? ChargeRateMw,
    double? RemainingCapacityMwh,
    double? FullCapacityMwh,
    double? VoltageMv);

internal static class MonitorMath
{
    public const int MaxProcesses = 5;

    public static double Round1(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);

    public static double? Round1(double? value) => value.HasValue ? Round1(value.Value) : null;

    public static double? MilliwattsToWatts(double? milliwatts)
    {
        if (milliwatts is not double value) return null;
        if (double.IsNaN(value) || double.IsInfinity(value) || value < 0) return null;
        return value / 1000.0;
    }

    public static double? ClampPercent(double? value)
    {
        if (value is not double v || double.IsNaN(v) || double.IsInfinity(v)) return null;
        return Math.Clamp(Round1(v), 0.0, 100.0);
    }

    public static string BatteryState(BatterySample? sample)
    {
        if (sample is not BatterySample s || !s.Present) return BatteryStates.Unknown;
        if (s.Discharging) return BatteryStates.Discharging;
        if (s.Charging) return BatteryStates.Charging;
        if (s.OnAc) return BatteryStates.Full;
        return BatteryStates.Unknown;
    }

    public static BatterySnapshot BuildBattery(BatterySample? sample, int? fallbackPercent = null)
    {
        if (sample is not BatterySample s || !s.Present)
        {
            return new BatterySnapshot
            {
                State = BatteryStates.Unknown,
                Percent = fallbackPercent.HasValue ? Math.Clamp(fallbackPercent.Value, 0, 100) : null
            };
        }

        string state = BatteryState(s);
        double? remainingWh = s.RemainingCapacityMwh.HasValue ? s.RemainingCapacityMwh.Value / 1000.0 : null;
        double? fullWh = s.FullCapacityMwh.HasValue ? s.FullCapacityMwh.Value / 1000.0 : null;

        int? percent = null;
        if (remainingWh.HasValue && fullWh is > 0)
        {
            double raw = remainingWh.Value / fullWh.Value * 100.0;
            if (!double.IsNaN(raw) && !double.IsInfinity(raw))
                percent = (int)Math.Clamp(Math.Round(raw, MidpointRounding.AwayFromZero), 0, 100);
        }
        if (percent == null && fallbackPercent.HasValue)
            percent = Math.Clamp(fallbackPercent.Value, 0, 100);

        double? dischargeW = state == BatteryStates.Discharging ? MilliwattsToWatts(s.DischargeRateMw) : null;
        int? minutesLeft = MinutesLeft(remainingWh, dischargeW, state == BatteryStates.Discharging);

        return new BatterySnapshot
        {
            Percent = percent,
            RemainingWh = Round1(remainingWh),
            FullWh = Round1(fullWh),
            MinutesLeft = minutesLeft,
            Voltage = s.VoltageMv.HasValue ? Round1(s.VoltageMv.Value / 1000.0) : null,
            State = state
        };
    }

    public static WattsSnapshot BuildWatts(BatterySample? sample, double? apuMilliwatts)
    {
        string state = BatteryState(sample);
        double? batteryW = null;
        double? chargeW = null;
        if (sample is BatterySample s)
        {
            if (state == BatteryStates.Discharging)
                batteryW = MilliwattsToWatts(s.DischargeRateMw);
            else if (state == BatteryStates.Charging)
                chargeW = MilliwattsToWatts(s.ChargeRateMw);
        }

        double? apuW = MilliwattsToWatts(apuMilliwatts);

        double? totalW;
        if (batteryW.HasValue)
            totalW = batteryW;
        else if (chargeW.HasValue || apuW.HasValue)
            totalW = (chargeW ?? 0.0) + (apuW ?? 0.0);
        else
            totalW = null;

        return new WattsSnapshot
        {
            Battery = Round1(batteryW),
            Apu = Round1(apuW),
            Charge = Round1(chargeW),
            Total = Round1(totalW)
        };
    }

    public static int? MinutesLeft(double? remainingWh, double? dischargeWatts, bool discharging)
    {
        if (!discharging || !remainingWh.HasValue || !dischargeWatts.HasValue) return null;
        if (remainingWh.Value <= 0 || dischargeWatts.Value <= 0) return null;
        double minutes = remainingWh.Value / dischargeWatts.Value * 60.0;
        if (double.IsNaN(minutes) || double.IsInfinity(minutes)) return null;
        return (int)Math.Clamp(Math.Round(minutes, MidpointRounding.AwayFromZero), 0, int.MaxValue);
    }

    public static double? ComputeCpuPercent(
        ulong idlePrev, ulong kernelPrev, ulong userPrev,
        ulong idleNow, ulong kernelNow, ulong userNow)
    {
        if (kernelNow < kernelPrev || userNow < userPrev || idleNow < idlePrev) return null;
        ulong idle = idleNow - idlePrev;
        ulong kernel = kernelNow - kernelPrev;
        ulong user = userNow - userPrev;
        ulong total = kernel + user;
        if (total == 0 || idle > total) return null;
        double busy = (double)(total - idle) / total * 100.0;
        return Math.Clamp(Round1(busy), 0.0, 100.0);
    }

    public static double ComputeProcessCpuPercent(
        ulong kernelDelta, ulong userDelta, TimeSpan elapsed, int processorCount)
    {
        if (processorCount <= 0 || elapsed <= TimeSpan.Zero) return 0.0;
        double capacity = elapsed.TotalSeconds * processorCount;
        if (capacity <= 0) return 0.0;
        double cpuSeconds = (kernelDelta + userDelta) / 10_000_000.0;
        return Math.Clamp(Round1(cpuSeconds / capacity * 100.0), 0.0, 100.0);
    }

    public static double? BytesToGb(ulong bytes) => Round1(bytes / 1024.0 / 1024.0 / 1024.0);

    public static int? ParsePidFromInstance(string? instanceName)
    {
        if (string.IsNullOrEmpty(instanceName)) return null;
        const string marker = "pid_";
        int start = instanceName!.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start += marker.Length;
        int end = start;
        while (end < instanceName.Length && char.IsDigit(instanceName[end])) end++;
        if (end == start) return null;
        if (end < instanceName.Length && instanceName[end] != '_') return null;
        return int.TryParse(instanceName.AsSpan(start, end - start), out int pid) && pid > 0 ? pid : null;
    }

    public static IReadOnlyDictionary<int, double> AggregateGpuByPid(IEnumerable<(string Name, double Value)>? samples)
    {
        var totals = new Dictionary<int, double>();
        if (samples == null) return totals;
        foreach (var sample in samples)
        {
            int? pid = ParsePidFromInstance(sample.Name);
            if (pid is not int id) continue;
            double value = sample.Value;
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0) continue;
            totals.TryGetValue(id, out double current);
            totals[id] = current + value;
        }

        foreach (int pid in totals.Keys.ToArray())
            totals[pid] = ClampPercent(totals[pid]) ?? 0.0;
        return totals;
    }

    public static double? GpuPercentForPid(IReadOnlyDictionary<int, double>? totals, int pid)
    {
        if (totals != null && totals.TryGetValue(pid, out double value) && !double.IsNaN(value) && !double.IsInfinity(value))
            return Round1(value);
        return 0.0;
    }

    public static IReadOnlyList<ProcessSample> SelectTopProcesses(IEnumerable<ProcessSample>? processes, int count = MaxProcesses)
    {
        if (processes == null || count <= 0) return Array.Empty<ProcessSample>();
        return processes
            .Where(p => p != null && p.Pid > 0)
            .OrderByDescending(p => p.CpuPercent + p.GpuPercent)
            .ThenByDescending(p => p.MemoryMb)
            .ThenBy(p => p.Pid)
            .Take(count)
            .ToArray();
    }
}
