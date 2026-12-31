using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using RyzenTempGlass.Monitoring;
using Xunit;

namespace RyzenTempGlass.Tests;

public class MonitoringTests
{
    [Theory]
    [InlineData("pid_1234_luid_0x00000000_0x0000C1C1_phys_0_eng_0_engtype_3D", 1234)]
    [InlineData("pid_42_luid_0x00000000_0x0000C1C1_phys_0_eng_1_engtype_VideoDecode", 42)]
    [InlineData("pid_7_eng_0", 7)]
    [InlineData("pid_999", 999)]
    [InlineData("PID_55_luid_0x0", 55)]
    [InlineData("gpu_engine_pid_88_luid_0x0", 88)]
    public void ParsePidFromInstance_ReadsPid(string name, int expected)
    {
        Assert.Equal(expected, MonitorMath.ParsePidFromInstance(name));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("pid_")]
    [InlineData("pid_0_luid_0x0")]
    [InlineData("pid_abc_luid")]
    [InlineData("pid_12abc_luid")]
    [InlineData("engtype_3D")]
    public void ParsePidFromInstance_RejectsInvalidNames(string? name)
    {
        Assert.Null(MonitorMath.ParsePidFromInstance(name));
    }

    [Fact]
    public void AggregateGpuByPid_SumsEnginesOfSameProcess()
    {
        var totals = MonitorMath.AggregateGpuByPid(new[]
        {
            ("pid_100_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 4.5),
            ("pid_100_luid_0x0_0x1_phys_0_eng_1_engtype_Copy", 2.25),
            ("pid_200_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 10.0),
            ("pid_300_luid_0x0_0x1_phys_0_eng_0_engtype_3D", -5.0),
            ("garbage", 50.0),
            ("pid_400_luid_0x0_0x1_phys_0_eng_0_engtype_3D", double.NaN)
        });

        Assert.Equal(6.8, totals[100], 3);
        Assert.Equal(10.0, totals[200], 3);
        Assert.False(totals.ContainsKey(300));
        Assert.False(totals.ContainsKey(400));
        Assert.Equal(2, totals.Count);
    }

    [Fact]
    public void AggregateGpuByPid_ClampsTotalToHundred()
    {
        var totals = MonitorMath.AggregateGpuByPid(new[]
        {
            ("pid_10_eng_0", 80.0),
            ("pid_10_eng_1", 70.0)
        });
        Assert.Equal(100.0, totals[10], 3);
    }

    [Fact]
    public void AggregateGpuByPid_HandlesNullInput()
    {
        Assert.Empty(MonitorMath.AggregateGpuByPid(null));
    }

    [Theory]
    [InlineData(12.3, 8.4, true, 88)] // 12.3 / 8.4 * 60 = 87.857
    [InlineData(40.0, 10.0, true, 240)]
    [InlineData(12.3, 0.0, true, null)]
    [InlineData(12.3, -1.0, true, null)]
    [InlineData(0.0, 8.4, true, null)]
    [InlineData(12.3, 8.4, false, null)]
    [InlineData(null, 8.4, true, null)]
    [InlineData(12.3, null, true, null)]
    public void MinutesLeft_ComputesEstimate(double? remainingWh, double? dischargeW, bool discharging, int? expected)
    {
        int? actual = MonitorMath.MinutesLeft(remainingWh, dischargeW, discharging);
        if (expected is null) Assert.Null(actual);
        else Assert.Equal(expected, actual);
    }

    [Fact]
    public void BuildBattery_Discharging_ComputesPercentAndMinutes()
    {
        var sample = new BatterySample(
            Present: true, OnAc: false, Charging: false, Discharging: true,
            DischargeRateMw: 8400, ChargeRateMw: null,
            RemainingCapacityMwh: 12300, FullCapacityMwh: 40000, VoltageMv: 11900);

        var battery = MonitorMath.BuildBattery(sample);

        Assert.Equal(31, battery.Percent);
        Assert.Equal(12.3, battery.RemainingWh);
        Assert.Equal(40.0, battery.FullWh);
        Assert.Equal(88, battery.MinutesLeft);
        Assert.Equal(11.9, battery.Voltage);
        Assert.Equal("discharging", battery.State);
    }

    [Fact]
    public void BuildBattery_ChargingOrOnAc_HasNoMinutesLeft()
    {
        var charging = new BatterySample(true, true, true, false, null, 20000, 12300, 40000, 11900);
        var b1 = MonitorMath.BuildBattery(charging);
        Assert.Equal("charging", b1.State);
        Assert.Null(b1.MinutesLeft);

        var full = new BatterySample(true, true, false, false, null, null, 40000, 40000, 11900);
        var b2 = MonitorMath.BuildBattery(full);
        Assert.Equal("full", b2.State);
        Assert.Null(b2.MinutesLeft);
        Assert.Equal(100, b2.Percent);
    }

    [Fact]
    public void BuildBattery_NoBattery_ReportsUnknown()
    {
        var snapshot = MonitorMath.BuildBattery(null);
        Assert.Equal("unknown", snapshot.State);
        Assert.Null(snapshot.Percent);
        Assert.Null(snapshot.MinutesLeft);
    }

    [Fact]
    public void BuildBattery_UsesFallbackPercentWhenCapacitiesMissing()
    {
        var sample = new BatterySample(true, false, false, true, 9000, null, null, null, null);
        var battery = MonitorMath.BuildBattery(sample, fallbackPercent: 31);
        Assert.Equal(31, battery.Percent);
        Assert.Equal("discharging", battery.State);
        Assert.Null(battery.MinutesLeft);
    }

    [Fact]
    public void BuildWatts_Discharging_TotalEqualsBatteryDraw()
    {
        var sample = new BatterySample(true, false, false, true, 8400, null, 12300, 40000, null);
        var watts = MonitorMath.BuildWatts(sample, 3600);

        Assert.Equal(8.4, watts.Battery);
        Assert.Equal(3.6, watts.Apu);
        Assert.Null(watts.Charge);
        Assert.Equal(8.4, watts.Total);
    }

    [Fact]
    public void BuildWatts_OnAcCharging_TotalIsChargePlusApu()
    {
        var sample = new BatterySample(true, true, true, false, null, 20000, 12300, 40000, null);
        var watts = MonitorMath.BuildWatts(sample, 3600);

        Assert.Null(watts.Battery);
        Assert.Equal(20.0, watts.Charge);
        Assert.Equal(3.6, watts.Apu);
        Assert.Equal(23.6, watts.Total);
    }

    [Fact]
    public void BuildWatts_NoData_AllNull()
    {
        var watts = MonitorMath.BuildWatts(null, null);
        Assert.Null(watts.Battery);
        Assert.Null(watts.Apu);
        Assert.Null(watts.Charge);
        Assert.Null(watts.Total);
    }

    [Fact]
    public void ComputeCpuPercent_UsesSystemTimesDeltas()
    {
        // GetSystemTimes: kernel time includes idle time.
        // idle delta = 300, kernel delta = 500 (incl. idle), user delta = 300 -> busy 500 / 800 = 62.5%.
        double? percent = MonitorMath.ComputeCpuPercent(
            idlePrev: 100, kernelPrev: 200, userPrev: 100,
            idleNow: 400, kernelNow: 700, userNow: 400);
        Assert.Equal(62.5, percent);
    }

    [Fact]
    public void ComputeCpuPercent_HandlesCounterResets()
    {
        Assert.Null(MonitorMath.ComputeCpuPercent(500, 600, 400, 100, 200, 100));
        Assert.Null(MonitorMath.ComputeCpuPercent(100, 200, 100, 100, 200, 100));
    }

    [Fact]
    public void ComputeProcessCpuPercent_NormalizesByProcessorCount()
    {
        double percent = MonitorMath.ComputeProcessCpuPercent(0, 10_000_000, TimeSpan.FromSeconds(1), 4);
        Assert.Equal(25.0, percent);

        Assert.Equal(0.0, MonitorMath.ComputeProcessCpuPercent(0, 10_000_000, TimeSpan.Zero, 4));
        Assert.Equal(0.0, MonitorMath.ComputeProcessCpuPercent(0, 10_000_000, TimeSpan.FromSeconds(1), 0));
    }

    [Fact]
    public void SelectTopProcesses_RanksByLoadAndKeepsTopFive()
    {
        var list = new List<ProcessSample>
        {
            new() { Pid = 1, Name = "a", CpuPercent = 1, GpuPercent = 0, MemoryMb = 100 },
            new() { Pid = 2, Name = "b", CpuPercent = 10, GpuPercent = 0, MemoryMb = 50 },
            new() { Pid = 3, Name = "c", CpuPercent = 2, GpuPercent = 9, MemoryMb = 10 },
            new() { Pid = 4, Name = "d", CpuPercent = 0, GpuPercent = 0, MemoryMb = 900 },
            new() { Pid = 5, Name = "e", CpuPercent = 5, GpuPercent = 0, MemoryMb = 20 },
            new() { Pid = 6, Name = "f", CpuPercent = 3, GpuPercent = 0, MemoryMb = 30 },
            new() { Pid = 0, Name = "idle", CpuPercent = 99, GpuPercent = 0, MemoryMb = 0 }
        };

        var top = MonitorMath.SelectTopProcesses(list);

        Assert.Equal(5, top.Count);
        Assert.Equal(new[] { 3, 2, 5, 6, 1 }, new[] { top[0].Pid, top[1].Pid, top[2].Pid, top[3].Pid, top[4].Pid });
    }

    [Fact]
    public void MonitorSnapshot_ToJson_UsesCamelCaseAndKeepsNulls()
    {
        var snapshot = new MonitorSnapshot
        {
            OnAc = false,
            Watts = new WattsSnapshot { Battery = 8.4, Apu = 3.6, Charge = null, Total = 8.4 },
            Battery = new BatterySnapshot
            {
                Percent = 31, RemainingWh = 12.3, FullWh = 40.0,
                MinutesLeft = 88, Voltage = 11.9, State = BatteryStates.Discharging
            },
            Cpu = new CpuSnapshot { Percent = 12.3 },
            Gpu = new GpuSnapshot { Percent = 3.0 },
            Memory = new MemorySnapshot { UsedGb = 6.2, TotalGb = 15.4 },
            Processes = new[]
            {
                new ProcessSample { Pid = 1234, Name = "chrome", CpuPercent = 12.3, GpuPercent = 4.5, MemoryMb = 512 }
            }
        };

        string json = snapshot.ToJson().ToJsonString();

        Assert.Contains("\"onAc\":false", json);
        Assert.Contains("\"watts\":{", json);
        Assert.Contains("\"battery\":8.4", json);
        Assert.Contains("\"apu\":3.6", json);
        Assert.Contains("\"charge\":null", json);
        Assert.Contains("\"total\":8.4", json);
        Assert.Contains("\"percent\":31", json);
        Assert.Contains("\"remainingWh\":12.3", json);
        Assert.Contains("\"fullWh\":40", json);
        Assert.Contains("\"minutesLeft\":88", json);
        Assert.Contains("\"voltage\":11.9", json);
        Assert.Contains("\"state\":\"discharging\"", json);
        Assert.Contains("\"cpu\":{\"percent\":12.3}", json);
        Assert.Contains("\"gpu\":{\"percent\":3}", json);
        Assert.Contains("\"usedGb\":6.2", json);
        Assert.Contains("\"totalGb\":15.4", json);
        Assert.Contains("\"pid\":1234", json);
        Assert.Contains("\"name\":\"chrome\"", json);
        Assert.Contains("\"cpuPercent\":12.3", json);
        Assert.Contains("\"gpuPercent\":4.5", json);
        Assert.Contains("\"memoryMb\":512", json);
    }

    [Fact]
    public void MonitorSnapshot_ToJson_EmptySnapshotHasAllSections()
    {
        var node = MonitorSnapshot.Empty.ToJson().AsObject();

        Assert.NotNull(node);
        Assert.False(node["onAc"]!.GetValue<bool>());
        Assert.Null(node["watts"]!["battery"]);
        Assert.Null(node["watts"]!["apu"]);
        Assert.Null(node["watts"]!["charge"]);
        Assert.Null(node["watts"]!["total"]);
        Assert.Null(node["battery"]!["percent"]);
        Assert.Null(node["battery"]!["remainingWh"]);
        Assert.Null(node["battery"]!["fullWh"]);
        Assert.Null(node["battery"]!["minutesLeft"]);
        Assert.Null(node["battery"]!["voltage"]);
        Assert.Equal("unknown", node["battery"]!["state"]!.GetValue<string>());
        Assert.Null(node["cpu"]!["percent"]);
        Assert.Null(node["gpu"]!["percent"]);
        Assert.Null(node["memory"]!["usedGb"]);
        Assert.Null(node["memory"]!["totalGb"]);
        Assert.Empty(node["processes"]!.AsArray());
    }

    [Fact]
    public void MonitorSnapshot_ToJson_NonFiniteNumbersBecomeNull()
    {
        var snapshot = new MonitorSnapshot
        {
            Watts = new WattsSnapshot { Battery = double.NaN, Apu = double.PositiveInfinity, Total = 1.0 },
            Cpu = new CpuSnapshot { Percent = double.NaN }
        };
        var node = snapshot.ToJson().AsObject();
        Assert.Null(node["watts"]!["battery"]);
        Assert.Null(node["watts"]!["apu"]);
        Assert.Equal(1.0, node["watts"]!["total"]!.GetValue<double>());
        Assert.Null(node["cpu"]!["percent"]);
    }

    [Fact]
    public void MonitorSnapshot_Empty_HasSafeDefaults()
    {
        var empty = MonitorSnapshot.Empty;
        Assert.False(empty.OnAc);
        Assert.NotNull(empty.Watts);
        Assert.NotNull(empty.Battery);
        Assert.NotNull(empty.Cpu);
        Assert.NotNull(empty.Gpu);
        Assert.NotNull(empty.Memory);
        Assert.Empty(empty.Processes);
    }

    [Fact]
    public void MonitorService_StartsAndStopsWithoutThrowing()
    {
        using var service = new MonitorService();
        Assert.NotNull(service.Snapshot);
        Assert.NotNull(service.ToJson());
        service.Start();
        service.Start();
        service.Stop();
        service.Stop();
    }
}
