using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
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

    [Fact]
    public void MonitorSnapshot_ToJson_MatchesContractExampleExactly()
    {
        var snapshot = new MonitorSnapshot
        {
            OnAc = false,
            Watts = new WattsSnapshot { Battery = 8.4, Apu = 3.6, Charge = null, Total = 8.4 },
            Battery = new BatterySnapshot
            {
                Percent = 31, RemainingWh = 12.3, FullWh = 40.0,
                MinutesLeft = 92, Voltage = 11.9, State = BatteryStates.Discharging
            },
            Cpu = new CpuSnapshot { Percent = 12.3 },
            Gpu = new GpuSnapshot { Percent = 3.0 },
            Memory = new MemorySnapshot { UsedGb = 6.2, TotalGb = 15.4 },
            Processes = new[]
            {
                new ProcessSample { Pid = 1234, Name = "chrome", CpuPercent = 12.3, GpuPercent = 4.5, MemoryMb = 512 }
            }
        };

        string expected =
            "{\"onAc\":false," +
            "\"watts\":{\"battery\":8.4,\"apu\":3.6,\"charge\":null,\"total\":8.4}," +
            "\"battery\":{\"percent\":31,\"remainingWh\":12.3,\"fullWh\":40,\"minutesLeft\":92,\"voltage\":11.9,\"state\":\"discharging\"}," +
            "\"cpu\":{\"percent\":12.3}," +
            "\"gpu\":{\"percent\":3}," +
            "\"memory\":{\"usedGb\":6.2,\"totalGb\":15.4}," +
            "\"processes\":[{\"pid\":1234,\"name\":\"chrome\",\"cpuPercent\":12.3,\"gpuPercent\":4.5,\"memoryMb\":512}]}";

        Assert.Equal(expected, snapshot.ToJson().ToJsonString());
    }

    [Fact]
    public void MonitorSnapshot_ToJson_HasExactKeysAndNoExtras()
    {
        var node = MonitorSnapshot.Empty.ToJson().AsObject();

        Assert.Equal(
            new[] { "onAc", "watts", "battery", "cpu", "gpu", "memory", "processes" },
            node.Select(kv => kv.Key).ToArray());
        Assert.Equal(
            new[] { "battery", "apu", "charge", "total" },
            node["watts"]!.AsObject().Select(kv => kv.Key).ToArray());
        Assert.Equal(
            new[] { "percent", "remainingWh", "fullWh", "minutesLeft", "voltage", "state" },
            node["battery"]!.AsObject().Select(kv => kv.Key).ToArray());
        Assert.Equal(new[] { "percent" }, node["cpu"]!.AsObject().Select(kv => kv.Key).ToArray());
        Assert.Equal(new[] { "percent" }, node["gpu"]!.AsObject().Select(kv => kv.Key).ToArray());
        Assert.Equal(
            new[] { "usedGb", "totalGb" },
            node["memory"]!.AsObject().Select(kv => kv.Key).ToArray());
        Assert.Empty(node["processes"]!.AsArray());

        var full = new MonitorSnapshot
        {
            Processes = new[] { new ProcessSample { Pid = 1, Name = "p" } }
        }.ToJson().AsObject();
        var process = full["processes"]!.AsArray()[0]!.AsObject();
        Assert.Equal(
            new[] { "pid", "name", "cpuPercent", "gpuPercent", "memoryMb" },
            process.Select(kv => kv.Key).ToArray());
    }

    [Fact]
    public void MonitorSnapshot_ToJson_SerializesExpectedValueTypes()
    {
        var snapshot = new MonitorSnapshot
        {
            OnAc = true,
            Watts = new WattsSnapshot { Battery = null, Apu = 3.6, Charge = 20.0, Total = 23.6 },
            Battery = new BatterySnapshot
            {
                Percent = 31, RemainingWh = 12.3, FullWh = 40.0,
                MinutesLeft = 92, Voltage = 11.9, State = BatteryStates.Charging
            },
            Cpu = new CpuSnapshot { Percent = 12.3 },
            Gpu = new GpuSnapshot { Percent = 3.0 },
            Memory = new MemorySnapshot { UsedGb = 6.2, TotalGb = 15.4 },
            Processes = new[]
            {
                new ProcessSample { Pid = 1234, Name = "chrome", CpuPercent = 12.3, GpuPercent = 4.5, MemoryMb = 512 }
            }
        };

        var node = snapshot.ToJson().AsObject();
        Assert.True(node["onAc"]!.GetValue<bool>());
        Assert.Null(node["watts"]!["battery"]);
        Assert.Equal(3.6, node["watts"]!["apu"]!.GetValue<double>());
        Assert.Equal(20.0, node["watts"]!["charge"]!.GetValue<double>());
        Assert.Equal(23.6, node["watts"]!["total"]!.GetValue<double>());
        Assert.Equal(31, node["battery"]!["percent"]!.GetValue<int>());
        Assert.Equal(12.3, node["battery"]!["remainingWh"]!.GetValue<double>());
        Assert.Equal(40.0, node["battery"]!["fullWh"]!.GetValue<double>());
        Assert.Equal(92, node["battery"]!["minutesLeft"]!.GetValue<int>());
        Assert.Equal(11.9, node["battery"]!["voltage"]!.GetValue<double>());
        Assert.Equal("charging", node["battery"]!["state"]!.GetValue<string>());
        Assert.Equal(12.3, node["cpu"]!["percent"]!.GetValue<double>());
        Assert.Equal(3.0, node["gpu"]!["percent"]!.GetValue<double>());
        Assert.Equal(6.2, node["memory"]!["usedGb"]!.GetValue<double>());
        Assert.Equal(15.4, node["memory"]!["totalGb"]!.GetValue<double>());
        var process = node["processes"]!.AsArray()[0]!.AsObject();
        Assert.Equal(1234, process["pid"]!.GetValue<int>());
        Assert.Equal("chrome", process["name"]!.GetValue<string>());
        Assert.Equal(12.3, process["cpuPercent"]!.GetValue<double>());
        Assert.Equal(4.5, process["gpuPercent"]!.GetValue<double>());
        Assert.Equal(512, process["memoryMb"]!.GetValue<int>());
    }

    [Fact]
    public void MonitorSnapshot_ToJson_PreservesProcessOrder()
    {
        var snapshot = new MonitorSnapshot
        {
            Processes = new[]
            {
                new ProcessSample { Pid = 30, Name = "third", CpuPercent = 1, GpuPercent = 2, MemoryMb = 3 },
                new ProcessSample { Pid = 10, Name = "first", CpuPercent = 4, GpuPercent = 5, MemoryMb = 6 },
                new ProcessSample { Pid = 20, Name = "second", CpuPercent = 7, GpuPercent = 8, MemoryMb = 9 }
            }
        };

        var processes = snapshot.ToJson()["processes"]!.AsArray();
        Assert.Equal(3, processes.Count);
        Assert.Equal(new[] { 30, 10, 20 }, processes.Select(p => p!["pid"]!.GetValue<int>()).ToArray());
    }

    [Fact]
    public void MonitorSnapshot_ToJson_NullSubObjectsFallBackToEmptyDefaults()
    {
        var snapshot = new MonitorSnapshot
        {
            OnAc = true,
            Watts = null!,
            Battery = null!,
            Cpu = null!,
            Gpu = null!,
            Memory = null!,
            Processes = null!
        };

        var node = snapshot.ToJson().AsObject();
        Assert.True(node["onAc"]!.GetValue<bool>());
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
    public void MonitorSnapshot_ToJson_SkipsNullProcessesAndNormalizesNullName()
    {
        var snapshot = new MonitorSnapshot
        {
            Processes = new ProcessSample[]
            {
                null!,
                new ProcessSample { Pid = 10, Name = null!, CpuPercent = 1.5, GpuPercent = 2.5, MemoryMb = 100 },
                null!,
                new ProcessSample { Pid = 20, Name = "ok", CpuPercent = 0, GpuPercent = 0, MemoryMb = 0 }
            }
        };

        var processes = snapshot.ToJson()["processes"]!.AsArray();
        Assert.Equal(2, processes.Count);
        Assert.Equal(10, processes[0]!["pid"]!.GetValue<int>());
        Assert.Equal("", processes[0]!["name"]!.GetValue<string>());
        Assert.Equal(1.5, processes[0]!["cpuPercent"]!.GetValue<double>());
        Assert.Equal(2.5, processes[0]!["gpuPercent"]!.GetValue<double>());
        Assert.Equal(100, processes[0]!["memoryMb"]!.GetValue<int>());
        Assert.Equal(20, processes[1]!["pid"]!.GetValue<int>());
        Assert.Equal("ok", processes[1]!["name"]!.GetValue<string>());
    }

    [Fact]
    public void MonitorSnapshot_ToJson_NullBatteryStateBecomesUnknown()
    {
        var snapshot = new MonitorSnapshot
        {
            Battery = new BatterySnapshot { State = null! }
        };

        Assert.Equal("unknown", snapshot.ToJson()["battery"]!["state"]!.GetValue<string>());
    }

    [Fact]
    public void MonitorSnapshot_ToJson_NonFiniteNumbersInBatteryMemoryAndGpuBecomeNull()
    {
        var snapshot = new MonitorSnapshot
        {
            Watts = new WattsSnapshot { Charge = double.NegativeInfinity },
            Battery = new BatterySnapshot
            {
                RemainingWh = double.NaN,
                FullWh = double.PositiveInfinity,
                Voltage = double.NegativeInfinity,
                State = BatteryStates.Charging
            },
            Gpu = new GpuSnapshot { Percent = double.NegativeInfinity },
            Memory = new MemorySnapshot { UsedGb = double.NaN, TotalGb = double.PositiveInfinity }
        };

        var node = snapshot.ToJson().AsObject();
        Assert.Null(node["watts"]!["charge"]);
        Assert.Null(node["battery"]!["remainingWh"]);
        Assert.Null(node["battery"]!["fullWh"]);
        Assert.Null(node["battery"]!["voltage"]);
        Assert.Equal("charging", node["battery"]!["state"]!.GetValue<string>());
        Assert.Null(node["gpu"]!["percent"]);
        Assert.Null(node["memory"]!["usedGb"]);
        Assert.Null(node["memory"]!["totalGb"]);
        Assert.NotNull(node.ToJsonString());
    }

    [Fact]
    public void MonitorSnapshot_Empty_IsSingletonWithIndependentJsonTrees()
    {
        Assert.Same(MonitorSnapshot.Empty, MonitorSnapshot.Empty);
        string baseline = MonitorSnapshot.Empty.ToJson().ToJsonString();

        JsonNode first = MonitorSnapshot.Empty.ToJson();
        JsonNode second = MonitorSnapshot.Empty.ToJson();
        Assert.NotSame(first, second);
        Assert.Equal(baseline, first.ToJsonString());
        Assert.Equal(baseline, second.ToJsonString());

        var mutable = first.AsObject();
        mutable["onAc"] = true;
        mutable["watts"]!.AsObject()["battery"] = 99.0;
        mutable["processes"]!.AsArray().Add(new JsonObject { ["pid"] = 1 });

        Assert.Equal(baseline, MonitorSnapshot.Empty.ToJson().ToJsonString());
        Assert.False(MonitorSnapshot.Empty.OnAc);
        Assert.Null(MonitorSnapshot.Empty.Watts.Battery);
        Assert.Empty(MonitorSnapshot.Empty.Processes);
    }

    [Fact]
    public void MonitorSnapshot_ToJson_ReturnsFreshIndependentTrees()
    {
        var snapshot = new MonitorSnapshot
        {
            OnAc = true,
            Watts = new WattsSnapshot { Battery = 8.4, Apu = 3.6, Total = 8.4 },
            Battery = new BatterySnapshot { Percent = 31, State = BatteryStates.Discharging },
            Cpu = new CpuSnapshot { Percent = 12.3 },
            Gpu = new GpuSnapshot { Percent = 3.0 },
            Memory = new MemorySnapshot { UsedGb = 6.2, TotalGb = 15.4 },
            Processes = new[]
            {
                new ProcessSample { Pid = 1, Name = "p", CpuPercent = 1, GpuPercent = 2, MemoryMb = 3 }
            }
        };

        string before = snapshot.ToJson().ToJsonString();
        JsonNode first = snapshot.ToJson();
        JsonNode second = snapshot.ToJson();
        Assert.NotSame(first, second);
        Assert.Equal(before, first.ToJsonString());
        Assert.Equal(before, second.ToJsonString());

        var mutable = first.AsObject();
        mutable["onAc"] = false;
        mutable["watts"]!.AsObject()["battery"] = 0.0;
        mutable["processes"]!.AsArray().Clear();

        Assert.Equal(before, snapshot.ToJson().ToJsonString());
        Assert.True(snapshot.OnAc);
        Assert.Equal(8.4, snapshot.Watts.Battery);
        Assert.Single(snapshot.Processes);
    }

    [Fact]
    public void BatteryState_CoversAllFourStatesAndPriorities()
    {
        Assert.Equal("unknown", MonitorMath.BatteryState(null));
        Assert.Equal("unknown", MonitorMath.BatteryState(
            new BatterySample(false, false, false, false, null, null, null, null, null)));
        Assert.Equal("unknown", MonitorMath.BatteryState(
            new BatterySample(true, false, false, false, null, null, null, null, null)));
        Assert.Equal("discharging", MonitorMath.BatteryState(
            new BatterySample(true, false, false, true, 8400, null, 12300, 40000, 11900)));
        Assert.Equal("charging", MonitorMath.BatteryState(
            new BatterySample(true, true, true, false, null, 20000, 12300, 40000, 11900)));
        Assert.Equal("full", MonitorMath.BatteryState(
            new BatterySample(true, true, false, false, null, null, 40000, 40000, 11900)));
        Assert.Equal("discharging", MonitorMath.BatteryState(
            new BatterySample(true, true, true, true, 8400, 20000, 12300, 40000, 11900)));
    }

    [Theory]
    [InlineData(0.0, 40000.0, 0)]
    [InlineData(40000.0, 40000.0, 100)]
    [InlineData(50000.0, 40000.0, 100)]
    [InlineData(20000.0, 40000.0, 50)]
    [InlineData(20200.0, 40000.0, 51)]
    [InlineData(19800.0, 40000.0, 50)]
    [InlineData(1000.0, 40000.0, 3)]
    [InlineData(12300.0, 40000.0, 31)]
    [InlineData(12600.0, 40000.0, 32)]
    public void BuildBattery_PercentClampsToRangeAndRoundsAwayFromZero(double remainingMwh, double fullMwh, int expected)
    {
        var sample = new BatterySample(true, false, false, true, 8400, null, remainingMwh, fullMwh, null);

        var battery = MonitorMath.BuildBattery(sample);

        Assert.Equal(expected, battery.Percent);
        Assert.InRange(battery.Percent!.Value, 0, 100);
    }

    [Fact]
    public void BuildBattery_FallbackPercentOnlyWhenComputedPercentUnavailable()
    {
        var noFull = new BatterySample(true, false, false, true, 8400, null, 12300, null, null);
        Assert.Equal(42, MonitorMath.BuildBattery(noFull, 42).Percent);

        var zeroFull = new BatterySample(true, false, false, true, 8400, null, 12300, 0, null);
        Assert.Equal(42, MonitorMath.BuildBattery(zeroFull, 42).Percent);

        var negativeFull = new BatterySample(true, false, false, true, 8400, null, 12300, -100, null);
        Assert.Equal(42, MonitorMath.BuildBattery(negativeFull, 42).Percent);

        var noRemaining = new BatterySample(true, false, false, true, 8400, null, null, 40000, null);
        Assert.Equal(42, MonitorMath.BuildBattery(noRemaining, 42).Percent);
        Assert.Null(MonitorMath.BuildBattery(noRemaining).Percent);

        var computed = new BatterySample(true, false, false, true, 8400, null, 12300, 40000, null);
        Assert.Equal(31, MonitorMath.BuildBattery(computed, 99).Percent);
    }

    [Fact]
    public void BuildBattery_NullOrNotPresentSample_ReportsUnknownWithFallbackPercent()
    {
        var fromNull = MonitorMath.BuildBattery(null, 42);
        Assert.Equal("unknown", fromNull.State);
        Assert.Equal(42, fromNull.Percent);
        Assert.Null(fromNull.RemainingWh);
        Assert.Null(fromNull.FullWh);
        Assert.Null(fromNull.MinutesLeft);
        Assert.Null(fromNull.Voltage);

        var notPresent = new BatterySample(false, true, true, true, 8400, 20000, 12300, 40000, 11900);
        var fromNotPresent = MonitorMath.BuildBattery(notPresent, 42);
        Assert.Equal("unknown", fromNotPresent.State);
        Assert.Equal(42, fromNotPresent.Percent);
        Assert.Null(fromNotPresent.RemainingWh);
        Assert.Null(fromNotPresent.FullWh);
        Assert.Null(fromNotPresent.MinutesLeft);
        Assert.Null(fromNotPresent.Voltage);

        Assert.Null(MonitorMath.BuildBattery(null).Percent);
    }

    [Fact]
    public void BuildBattery_RoundsWhAndVoltageToTenths()
    {
        var sample = new BatterySample(true, false, false, true, 8400, null, 12375, 40250, 11875);

        var battery = MonitorMath.BuildBattery(sample);

        Assert.Equal(12.4, battery.RemainingWh);
        Assert.Equal(40.3, battery.FullWh);
        Assert.Equal(11.9, battery.Voltage);
    }

    [Fact]
    public void BuildBattery_MissingValuesStayNull()
    {
        var sample = new BatterySample(true, false, false, true, 8400, null, null, null, null);

        var battery = MonitorMath.BuildBattery(sample);

        Assert.Null(battery.RemainingWh);
        Assert.Null(battery.FullWh);
        Assert.Null(battery.Voltage);
        Assert.Null(battery.Percent);
        Assert.Null(battery.MinutesLeft);
        Assert.Equal("discharging", battery.State);
    }

    [Fact]
    public void BuildBattery_DischargingWithoutRate_HasNoMinutesLeft()
    {
        var sample = new BatterySample(true, false, false, true, null, null, 12300, 40000, 11900);

        var battery = MonitorMath.BuildBattery(sample);

        Assert.Equal("discharging", battery.State);
        Assert.Equal(31, battery.Percent);
        Assert.Null(battery.MinutesLeft);
    }

    [Fact]
    public void BuildBattery_UnknownOffAcIdle_HasNoMinutesLeft()
    {
        var sample = new BatterySample(true, false, false, false, 8400, 20000, 12300, 40000, 11900);

        var battery = MonitorMath.BuildBattery(sample);

        Assert.Equal("unknown", battery.State);
        Assert.Equal(31, battery.Percent);
        Assert.Null(battery.MinutesLeft);
    }

    [Fact]
    public void BuildBattery_ZeroOrNegativeRemaining_ClampsPercentAndSkipsMinutes()
    {
        var zero = new BatterySample(true, false, false, true, 8400, null, 0, 40000, null);
        var b0 = MonitorMath.BuildBattery(zero);
        Assert.Equal(0, b0.Percent);
        Assert.Equal(0.0, b0.RemainingWh);
        Assert.Null(b0.MinutesLeft);

        var negative = new BatterySample(true, false, false, true, 8400, null, -500, 40000, null);
        var b1 = MonitorMath.BuildBattery(negative);
        Assert.Equal(0, b1.Percent);
        Assert.Null(b1.MinutesLeft);
    }

    [Theory]
    [InlineData(1.0, 120.0, true, 1)]
    [InlineData(1.0, 80.0, true, 1)]
    [InlineData(1.0, 240.0, true, 0)]
    [InlineData(10.0, 3.0, true, 200)]
    [InlineData(double.NaN, 8.4, true, null)]
    [InlineData(12.3, double.NaN, true, null)]
    [InlineData(double.PositiveInfinity, 8.4, true, null)]
    [InlineData(double.NegativeInfinity, 8.4, true, null)]
    [InlineData(1e308, 1e-300, true, null)]
    public void MinutesLeft_RoundsAndRejectsNonFinite(double? remainingWh, double? dischargeW, bool discharging, int? expected)
    {
        int? actual = MonitorMath.MinutesLeft(remainingWh, dischargeW, discharging);
        if (expected is null) Assert.Null(actual);
        else Assert.Equal(expected, actual);
    }

    [Fact]
    public void BuildWatts_ChargingWithoutApu_TotalEqualsCharge()
    {
        var sample = new BatterySample(true, true, true, false, null, 20000, 12300, 40000, null);

        var watts = MonitorMath.BuildWatts(sample, null);

        Assert.Null(watts.Battery);
        Assert.Null(watts.Apu);
        Assert.Equal(20.0, watts.Charge);
        Assert.Equal(20.0, watts.Total);
    }

    [Fact]
    public void BuildWatts_OnAcFull_TotalIsApuOnly()
    {
        var full = new BatterySample(true, true, false, false, null, null, 40000, 40000, 11900);

        var withApu = MonitorMath.BuildWatts(full, 3600);
        Assert.Null(withApu.Battery);
        Assert.Null(withApu.Charge);
        Assert.Equal(3.6, withApu.Apu);
        Assert.Equal(3.6, withApu.Total);

        var withoutApu = MonitorMath.BuildWatts(full, null);
        Assert.Null(withoutApu.Battery);
        Assert.Null(withoutApu.Charge);
        Assert.Null(withoutApu.Apu);
        Assert.Null(withoutApu.Total);
    }

    [Fact]
    public void BuildWatts_UnknownState_IgnoresRatesAndTotalsApu()
    {
        var sample = new BatterySample(true, false, false, false, 8400, 20000, 12300, 40000, null);

        var watts = MonitorMath.BuildWatts(sample, 3600);
        Assert.Null(watts.Battery);
        Assert.Null(watts.Charge);
        Assert.Equal(3.6, watts.Apu);
        Assert.Equal(3.6, watts.Total);

        var noApu = MonitorMath.BuildWatts(sample, null);
        Assert.Null(noApu.Battery);
        Assert.Null(noApu.Charge);
        Assert.Null(noApu.Apu);
        Assert.Null(noApu.Total);
    }

    [Fact]
    public void BuildWatts_NullOrNotPresentSample_ReportsOnlyApu()
    {
        var fromNull = MonitorMath.BuildWatts(null, 3600);
        Assert.Null(fromNull.Battery);
        Assert.Null(fromNull.Charge);
        Assert.Equal(3.6, fromNull.Apu);
        Assert.Equal(3.6, fromNull.Total);

        var notPresent = new BatterySample(false, false, false, true, 8400, 20000, 12300, 40000, null);
        var fromNotPresent = MonitorMath.BuildWatts(notPresent, 3600);
        Assert.Null(fromNotPresent.Battery);
        Assert.Null(fromNotPresent.Charge);
        Assert.Equal(3.6, fromNotPresent.Apu);
        Assert.Equal(3.6, fromNotPresent.Total);

        var allNull = MonitorMath.BuildWatts(notPresent, null);
        Assert.Null(allNull.Battery);
        Assert.Null(allNull.Apu);
        Assert.Null(allNull.Charge);
        Assert.Null(allNull.Total);
    }

    [Fact]
    public void BuildWatts_StateSelectsMatchingRateOnly()
    {
        var discharging = new BatterySample(true, false, false, true, 8400, 20000, 12300, 40000, null);
        var w1 = MonitorMath.BuildWatts(discharging, 3600);
        Assert.Equal(8.4, w1.Battery);
        Assert.Null(w1.Charge);
        Assert.Equal(8.4, w1.Total);

        var charging = new BatterySample(true, true, true, false, 8400, 20000, 12300, 40000, null);
        var w2 = MonitorMath.BuildWatts(charging, 3600);
        Assert.Null(w2.Battery);
        Assert.Equal(20.0, w2.Charge);
        Assert.Equal(23.6, w2.Total);
    }

    [Fact]
    public void BuildWatts_RoundsComponentsToTenths()
    {
        var discharging = new BatterySample(true, false, false, true, 8460, null, 12300, 40000, null);
        var w = MonitorMath.BuildWatts(discharging, 3640);
        Assert.Equal(8.5, w.Battery);
        Assert.Equal(3.6, w.Apu);
        Assert.Equal(8.5, w.Total);

        var charging = new BatterySample(true, true, true, false, null, 20000, 12300, 40000, null);
        var c = MonitorMath.BuildWatts(charging, 3660);
        Assert.Equal(20.0, c.Charge);
        Assert.Equal(3.7, c.Apu);
        Assert.Equal(23.7, c.Total);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void BuildWatts_NonFiniteApuBecomesNull(double apuMw)
    {
        var discharging = new BatterySample(true, false, false, true, 8400, null, 12300, 40000, null);
        var w = MonitorMath.BuildWatts(discharging, apuMw);
        Assert.Null(w.Apu);
        Assert.Equal(8.4, w.Battery);
        Assert.Equal(8.4, w.Total);

        var charging = new BatterySample(true, true, true, false, null, 20000, 12300, 40000, null);
        var c = MonitorMath.BuildWatts(charging, apuMw);
        Assert.Null(c.Apu);
        Assert.Equal(20.0, c.Charge);
        Assert.Equal(20.0, c.Total);
    }

    [Fact]
    public void ComputeCpuPercent_ZeroAndFullLoad()
    {
        Assert.Equal(0.0, MonitorMath.ComputeCpuPercent(100, 100, 100, 200, 200, 100));
        Assert.Equal(100.0, MonitorMath.ComputeCpuPercent(100, 100, 100, 100, 200, 200));
        Assert.Equal(50.0, MonitorMath.ComputeCpuPercent(0, 0, 0, 100, 100, 100));
    }

    [Theory]
    [InlineData(100UL, 200UL, 100UL, 200UL, 100UL, 200UL)] // kernel reset
    [InlineData(100UL, 200UL, 100UL, 200UL, 300UL, 50UL)]  // user reset
    [InlineData(200UL, 200UL, 100UL, 100UL, 300UL, 200UL)] // idle reset
    public void ComputeCpuPercent_AnyCounterResetReturnsNull(
        ulong idlePrev, ulong kernelPrev, ulong userPrev,
        ulong idleNow, ulong kernelNow, ulong userNow)
    {
        Assert.Null(MonitorMath.ComputeCpuPercent(idlePrev, kernelPrev, userPrev, idleNow, kernelNow, userNow));
    }

    [Fact]
    public void ComputeCpuPercent_ZeroIntervalOrIdleAboveTotalReturnsNull()
    {
        Assert.Null(MonitorMath.ComputeCpuPercent(100, 200, 100, 100, 200, 100));
        Assert.Null(MonitorMath.ComputeCpuPercent(100, 100, 100, 200, 100, 100));
        Assert.Null(MonitorMath.ComputeCpuPercent(0, 0, 0, 500, 200, 100));
    }

    [Fact]
    public void ComputeCpuPercent_RoundsToTenths()
    {
        Assert.Equal(33.3, MonitorMath.ComputeCpuPercent(0, 0, 0, 200, 200, 100));
        Assert.Equal(66.7, MonitorMath.ComputeCpuPercent(0, 0, 0, 100, 200, 100));
    }

    [Fact]
    public void ComputeProcessCpuPercent_SumsKernelAndUserAndClamps()
    {
        Assert.Equal(25.0, MonitorMath.ComputeProcessCpuPercent(5_000_000, 5_000_000, TimeSpan.FromSeconds(1), 4));
        Assert.Equal(100.0, MonitorMath.ComputeProcessCpuPercent(0, 40_000_000, TimeSpan.FromSeconds(1), 4));
        Assert.Equal(100.0, MonitorMath.ComputeProcessCpuPercent(0, 80_000_000, TimeSpan.FromSeconds(1), 4));
        Assert.Equal(3.3, MonitorMath.ComputeProcessCpuPercent(0, 1_000_000, TimeSpan.FromSeconds(1), 3));
        Assert.Equal(100.0, MonitorMath.ComputeProcessCpuPercent(0, 20_000_000, TimeSpan.FromMilliseconds(500), 4));
        Assert.Equal(0.0, MonitorMath.ComputeProcessCpuPercent(0, 0, TimeSpan.FromSeconds(1), 4));
        Assert.Equal(0.0, MonitorMath.ComputeProcessCpuPercent(0, 10_000_000, TimeSpan.FromSeconds(-1), 4));
        Assert.Equal(0.0, MonitorMath.ComputeProcessCpuPercent(0, 10_000_000, TimeSpan.FromSeconds(1), -1));
    }

    [Fact]
    public void ComputeProcessCpuPercent_SingleCoreFullScale()
    {
        Assert.Equal(100.0, MonitorMath.ComputeProcessCpuPercent(0, 10_000_000, TimeSpan.FromSeconds(1), 1));
        Assert.Equal(50.0, MonitorMath.ComputeProcessCpuPercent(0, 5_000_000, TimeSpan.FromSeconds(1), 1));
        Assert.Equal(10.0, MonitorMath.ComputeProcessCpuPercent(0, 1_000_000, TimeSpan.FromSeconds(1), 1));
    }

    [Fact]
    public void AggregateGpuByPid_IsCaseInsensitiveAndRoundsAfterSumming()
    {
        var totals = MonitorMath.AggregateGpuByPid(new[]
        {
            ("PID_100_luid_0x0_eng_0_engtype_3D", 2.0),
            ("pid_100_luid_0x0_eng_1_engtype_Copy", 3.0),
            ("Pid_100_eng_2", 1.25)
        });

        Assert.Single(totals);
        Assert.Equal(6.3, totals[100], 3);
    }

    [Fact]
    public void AggregateGpuByPid_IgnoresNonFiniteNegativeZeroAndInvalidNames()
    {
        var totals = MonitorMath.AggregateGpuByPid(new (string, double)[]
        {
            ("pid_1_eng_0", double.NaN),
            ("pid_1_eng_1", double.PositiveInfinity),
            ("pid_1_eng_2", double.NegativeInfinity),
            ("pid_1_eng_3", -10.0),
            ("pid_1_eng_4", 0.0),
            ("pid_1_eng_5", 4.2),
            ("pid_2_eng_0", -0.0),
            (null!, 50.0),
            ("pid_3_eng_0", 1.0)
        });

        Assert.Equal(2, totals.Count);
        Assert.Equal(4.2, totals[1], 3);
        Assert.False(totals.ContainsKey(2));
        Assert.Equal(1.0, totals[3], 3);
    }

    [Fact]
    public void AggregateGpuByPid_ClampsEachPidToHundred()
    {
        var totals = MonitorMath.AggregateGpuByPid(new[]
        {
            ("pid_10_eng_0", 99.96),
            ("pid_11_eng_0", 33.34),
            ("pid_11_eng_1", 33.34),
            ("pid_12_eng_0", 70.0),
            ("pid_12_eng_1", 70.0)
        });

        Assert.Equal(100.0, totals[10], 3);
        Assert.Equal(66.7, totals[11], 3);
        Assert.Equal(100.0, totals[12], 3);
    }

    [Fact]
    public void AggregateGpuByPid_EmptyInputReturnsEmpty()
    {
        Assert.Empty(MonitorMath.AggregateGpuByPid(Array.Empty<(string, double)>()));
        Assert.Empty(MonitorMath.AggregateGpuByPid(new[] { ("garbage", 10.0), ("pid_0_eng_0", 5.0) }));
    }

    [Fact]
    public void GpuPercentForPid_NullOrMissingReturnsZero()
    {
        Assert.Equal(0.0, MonitorMath.GpuPercentForPid(null, 123));
        Assert.Equal(0.0, MonitorMath.GpuPercentForPid(new Dictionary<int, double>(), 123));
        Assert.Equal(0.0, MonitorMath.GpuPercentForPid(new Dictionary<int, double> { [1] = 50.0 }, 123));
        Assert.Equal(0.0, MonitorMath.GpuPercentForPid(new Dictionary<int, double> { [123] = 0.0 }, 123));
        Assert.Equal(6.8, MonitorMath.GpuPercentForPid(new Dictionary<int, double> { [123] = 6.75 }, 123));
        Assert.Equal(12.3, MonitorMath.GpuPercentForPid(new Dictionary<int, double> { [123] = 12.34 }, 123));
    }

    [Theory]
    [InlineData("pid_12_", 12)]
    [InlineData("pid_00042", 42)]
    [InlineData("pid_2147483647", 2147483647)]
    [InlineData("PId_7_eng_0", 7)]
    [InlineData("a_pid_9_luid", 9)]
    [InlineData("prefix_pid_123_suffix", 123)]
    [InlineData("pid_1_pid_2", 1)]
    [InlineData("pid_2147483648", null)]
    [InlineData("pid_99999999999999999999", null)]
    [InlineData("pid__9", null)]
    [InlineData("pid_-5", null)]
    [InlineData("pid_5.0", null)]
    [InlineData("pid_7 ", null)]
    [InlineData("pid_00", null)]
    [InlineData("PID", null)]
    [InlineData("pid", null)]
    [InlineData("xpid_", null)]
    public void ParsePidFromInstance_HandlesEdgeCases(string? name, int? expected)
    {
        Assert.Equal(expected, MonitorMath.ParsePidFromInstance(name));
    }

    [Fact]
    public void SelectTopProcesses_EmptyNullAndInvalidInputsReturnEmpty()
    {
        Assert.Empty(MonitorMath.SelectTopProcesses(null));
        Assert.Empty(MonitorMath.SelectTopProcesses(Array.Empty<ProcessSample>()));
        Assert.Empty(MonitorMath.SelectTopProcesses(new[]
        {
            new ProcessSample { Pid = 0, Name = "idle" },
            new ProcessSample { Pid = -5, Name = "bad" },
            null!
        }));
        Assert.Empty(MonitorMath.SelectTopProcesses(new[] { new ProcessSample { Pid = 1, Name = "p" } }, 0));
        Assert.Empty(MonitorMath.SelectTopProcesses(new[] { new ProcessSample { Pid = 1, Name = "p" } }, -1));
    }

    [Fact]
    public void SelectTopProcesses_RespectsCountParameter()
    {
        var list = Enumerable.Range(1, 8)
            .Select(i => new ProcessSample { Pid = i, Name = "p" + i, CpuPercent = i, GpuPercent = 0, MemoryMb = 0 })
            .ToArray();

        Assert.Equal(new[] { 8, 7 }, MonitorMath.SelectTopProcesses(list, 2).Select(p => p.Pid).ToArray());
        Assert.Equal(8, MonitorMath.SelectTopProcesses(list, 100).Count);
        Assert.Equal(new[] { 8, 7, 6, 5, 4 }, MonitorMath.SelectTopProcesses(list).Select(p => p.Pid).ToArray());
    }

    [Fact]
    public void SelectTopProcesses_OrdersByCombinedCpuAndGpu()
    {
        var list = new List<ProcessSample>
        {
            new() { Pid = 1, Name = "cpu5", CpuPercent = 5, GpuPercent = 0, MemoryMb = 10 },
            new() { Pid = 2, Name = "gpu5", CpuPercent = 0, GpuPercent = 5, MemoryMb = 10 },
            new() { Pid = 3, Name = "mixed7", CpuPercent = 3, GpuPercent = 4, MemoryMb = 10 },
            new() { Pid = 4, Name = "cpu6", CpuPercent = 6, GpuPercent = 0, MemoryMb = 10 },
            new() { Pid = 5, Name = "gpu05", CpuPercent = 0, GpuPercent = 0.5, MemoryMb = 10 }
        };

        var top = MonitorMath.SelectTopProcesses(list);

        Assert.Equal(new[] { 3, 4, 1, 2, 5 }, top.Select(p => p.Pid).ToArray());
    }

    [Fact]
    public void SelectTopProcesses_TieBreaksByMemoryThenPid()
    {
        var list = new List<ProcessSample>
        {
            new() { Pid = 30, Name = "c", CpuPercent = 4, GpuPercent = 0, MemoryMb = 100 },
            new() { Pid = 10, Name = "a", CpuPercent = 2, GpuPercent = 2, MemoryMb = 100 },
            new() { Pid = 20, Name = "b", CpuPercent = 0, GpuPercent = 4, MemoryMb = 500 },
            new() { Pid = 5, Name = "d", CpuPercent = 4, GpuPercent = 0, MemoryMb = 100 }
        };

        var top = MonitorMath.SelectTopProcesses(list);

        Assert.Equal(new[] { 20, 5, 10, 30 }, top.Select(p => p.Pid).ToArray());
    }

    [Fact]
    public void SelectTopProcesses_DoesNotMutateInput()
    {
        var list = new List<ProcessSample>
        {
            new() { Pid = 1, Name = "a", CpuPercent = 1, GpuPercent = 0, MemoryMb = 10 },
            new() { Pid = 2, Name = "b", CpuPercent = 9, GpuPercent = 0, MemoryMb = 10 },
            new() { Pid = 3, Name = "c", CpuPercent = 5, GpuPercent = 0, MemoryMb = 10 }
        };
        var snapshot = list.ToArray();

        _ = MonitorMath.SelectTopProcesses(list, 2);

        Assert.Equal(snapshot, list);
    }

    [Theory]
    [InlineData(0UL, 0.0)]
    [InlineData(1UL, 0.0)]
    [InlineData(536870912UL, 0.5)]
    [InlineData(1073741824UL, 1.0)]
    [InlineData(2415919104UL, 2.3)]
    [InlineData(6657199309UL, 6.2)]
    [InlineData(16535624090UL, 15.4)]
    [InlineData(17179869184UL, 16.0)]
    public void BytesToGb_ConvertsAndRounds(ulong bytes, double expected)
    {
        Assert.Equal(expected, MonitorMath.BytesToGb(bytes));
    }

    [Theory]
    [InlineData(0.25, 0.3)]
    [InlineData(2.25, 2.3)]
    [InlineData(-2.25, -2.3)]
    [InlineData(2.24, 2.2)]
    [InlineData(2.26, 2.3)]
    [InlineData(12.34, 12.3)]
    [InlineData(12.36, 12.4)]
    [InlineData(0.0, 0.0)]
    public void Round1_RoundsHalfAwayFromZero(double value, double expected)
    {
        Assert.Equal(expected, MonitorMath.Round1(value));
    }

    [Fact]
    public void Round1_NullableOverloadPreservesNull()
    {
        Assert.Null(MonitorMath.Round1((double?)null));
        Assert.Equal(2.3, MonitorMath.Round1((double?)2.25)!.Value);
        Assert.True(double.IsNaN(MonitorMath.Round1(double.NaN)));
    }

    [Fact]
    public void ClampPercent_RejectsNonFiniteAndClampsToRange()
    {
        Assert.Null(MonitorMath.ClampPercent(null));
        Assert.Null(MonitorMath.ClampPercent(double.NaN));
        Assert.Null(MonitorMath.ClampPercent(double.PositiveInfinity));
        Assert.Null(MonitorMath.ClampPercent(double.NegativeInfinity));
        Assert.Equal(0.0, MonitorMath.ClampPercent(-10.0));
        Assert.Equal(0.0, MonitorMath.ClampPercent(-0.04));
        Assert.Equal(0.0, MonitorMath.ClampPercent(0.0));
        Assert.Equal(0.0, MonitorMath.ClampPercent(0.04));
        Assert.Equal(0.3, MonitorMath.ClampPercent(0.25));
        Assert.Equal(12.3, MonitorMath.ClampPercent(12.25));
        Assert.Equal(99.9, MonitorMath.ClampPercent(99.94));
        Assert.Equal(100.0, MonitorMath.ClampPercent(99.96));
        Assert.Equal(100.0, MonitorMath.ClampPercent(100.0));
        Assert.Equal(100.0, MonitorMath.ClampPercent(150.0));
    }

    [Fact]
    public void MonitorService_ToJson_BeforeStartMatchesEmptySnapshot()
    {
        using var service = new MonitorService();

        Assert.Same(MonitorSnapshot.Empty, service.Snapshot);
        JsonNode first = service.ToJson();
        JsonNode second = service.ToJson();

        Assert.NotSame(first, second);
        Assert.Equal(MonitorSnapshot.Empty.ToJson().ToJsonString(), first.ToJsonString());
        Assert.Equal(first.ToJsonString(), second.ToJsonString());
    }

    [Fact]
    public void MonitorService_StartStopRestartAndDispose_AreSafe()
    {
        var service = new MonitorService();
        service.Stop();
        service.Start();
        service.Start();
        service.Stop();
        service.Stop();
        service.Start();
        service.Stop();

        service.Dispose();
        service.Dispose();
        service.Stop();
        service.Start();

        Assert.NotNull(service.Snapshot);
        Assert.NotNull(service.ToJson());
        Assert.NotNull(service.ToJson().ToJsonString());
    }

    [Fact]
    public void MonitorService_PublicApi_MatchesContract()
    {
        Type serviceType = typeof(MonitorService);

        Assert.True(serviceType.IsSealed);
        Assert.Contains(typeof(IDisposable), serviceType.GetInterfaces());
        ConstructorInfo[] constructors = serviceType.GetConstructors();
        Assert.Single(constructors);
        Assert.Empty(constructors[0].GetParameters());

        string[] declaredPublic = serviceType
            .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => m is not ConstructorInfo && !(m is MethodInfo method && method.IsSpecialName))
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(new[] { "Dispose", "KillProcess", "RefreshNow", "Snapshot", "Start", "Stop", "ToJson" }, declaredPublic);

        PropertyInfo snapshot = serviceType.GetProperty("Snapshot")!;
        Assert.Equal(typeof(MonitorSnapshot), snapshot.PropertyType);
        Assert.Null(snapshot.SetMethod);
        Assert.Equal(typeof(JsonNode), serviceType.GetMethod("ToJson", Type.EmptyTypes)!.ReturnType);
        Assert.Equal(typeof(void), serviceType.GetMethod("Start", Type.EmptyTypes)!.ReturnType);
        Assert.Equal(typeof(void), serviceType.GetMethod("Stop", Type.EmptyTypes)!.ReturnType);
        Assert.Equal(typeof(void), serviceType.GetMethod("Dispose", Type.EmptyTypes)!.ReturnType);
        Assert.Equal(typeof(void), serviceType.GetMethod("RefreshNow", Type.EmptyTypes)!.ReturnType);
        Assert.Equal(typeof(ProcessKillResult), serviceType.GetMethod("KillProcess", new[] { typeof(int) })!.ReturnType);

        Assert.True(typeof(MonitorSnapshot).IsSealed);
        Assert.Equal(typeof(JsonNode), typeof(MonitorSnapshot).GetMethod("ToJson", Type.EmptyTypes)!.ReturnType);
    }

    [Fact]
    public void MonitorSnapshot_ToJson_NonFiniteProcessValuesBecomeNullInsteadOfThrowing()
    {
        var snapshot = new MonitorSnapshot
        {
            Processes = new[]
            {
                new ProcessSample { Pid = 10, Name = "bad", CpuPercent = double.NaN, GpuPercent = double.PositiveInfinity, MemoryMb = 64 },
                new ProcessSample { Pid = 11, Name = "ok", CpuPercent = 1.5, GpuPercent = 2.5, MemoryMb = 32 }
            }
        };

        string json = snapshot.ToJson().ToJsonString();
        var processes = snapshot.ToJson()["processes"]!.AsArray();

        Assert.Null(processes[0]!["cpuPercent"]);
        Assert.Null(processes[0]!["gpuPercent"]);
        Assert.Equal(64, processes[0]!["memoryMb"]!.GetValue<int>());
        Assert.Equal(1.5, processes[1]!["cpuPercent"]!.GetValue<double>());
        Assert.Equal(2.5, processes[1]!["gpuPercent"]!.GetValue<double>());
        Assert.Contains("\"cpuPercent\":null", json);
        Assert.Contains("\"gpuPercent\":null", json);
    }

    [Fact]
    public void BuildBattery_ClampsOutOfRangeFallbackPercent()
    {
        var sample = new BatterySample(true, false, false, true, 9000, null, null, null, null);

        Assert.Equal(100, MonitorMath.BuildBattery(sample, fallbackPercent: 150).Percent);
        Assert.Equal(0, MonitorMath.BuildBattery(sample, fallbackPercent: -5).Percent);
        Assert.Equal(100, MonitorMath.BuildBattery(null, fallbackPercent: 999).Percent);
    }

    [Fact]
    public void GpuPercentForPid_NonFiniteValueReturnsZero()
    {
        Assert.Equal(0.0, MonitorMath.GpuPercentForPid(new Dictionary<int, double> { [123] = double.NaN }, 123));
        Assert.Equal(0.0, MonitorMath.GpuPercentForPid(new Dictionary<int, double> { [123] = double.PositiveInfinity }, 123));
        Assert.Equal(0.0, MonitorMath.GpuPercentForPid(new Dictionary<int, double> { [123] = double.NegativeInfinity }, 123));
    }

    [Fact]
    public void MilliwattsToWatts_RejectsNegativeAndNonFiniteValues()
    {
        Assert.Null(MonitorMath.MilliwattsToWatts(-100));
        Assert.Null(MonitorMath.MilliwattsToWatts(double.NaN));
        Assert.Null(MonitorMath.MilliwattsToWatts(double.PositiveInfinity));
        Assert.Equal(8.4, MonitorMath.MilliwattsToWatts(8400));
    }

    [Fact]
    public void BuildWatts_NegativeRatesAreTreatedAsMissing()
    {
        var discharging = new BatterySample(true, false, false, true, -8400, null, 12300, 40000, null);
        var w = MonitorMath.BuildWatts(discharging, 3600);
        Assert.Null(w.Battery);
        Assert.Equal(3.6, w.Apu);
        Assert.Equal(3.6, w.Total);

        var charging = new BatterySample(true, true, true, false, null, -20000, 12300, 40000, null);
        var c = MonitorMath.BuildWatts(charging, 3600);
        Assert.Null(c.Charge);
        Assert.Equal(3.6, c.Total);
    }

    [Fact]
    public void MonitorService_RefreshNow_PopulatesSnapshotWithoutStart()
    {
        using var service = new MonitorService();
        Assert.Same(MonitorSnapshot.Empty, service.Snapshot);

        service.RefreshNow();

        Assert.NotSame(MonitorSnapshot.Empty, service.Snapshot);
        Assert.NotNull(service.Snapshot.Battery);
        Assert.NotEmpty(service.Snapshot.Processes);
        Assert.IsType<JsonArray>(service.ToJson()["processes"]);
    }

    [Fact]
    public void MonitorService_RefreshNow_AfterDisposeIsNoOp()
    {
        var service = new MonitorService();
        service.Dispose();

        service.RefreshNow();

        Assert.Same(MonitorSnapshot.Empty, service.Snapshot);
    }

    [Fact]
    public void KillProcess_TerminatesSpawnedProcess_AndRefreshesSnapshot()
    {
        using var service = new MonitorService();
        using var process = StartSleeper();
        Assert.False(process.HasExited);

        ProcessKillResult result = service.KillProcess(process.Id);

        Assert.True(result.Success);
        Assert.Equal("Процесс завершён", result.Detail);
        Assert.True(process.WaitForExit(2000));
        Assert.NotSame(MonitorSnapshot.Empty, service.Snapshot);
        Assert.NotEmpty(service.Snapshot.Processes);
    }

    [Fact]
    public void KillProcess_MissingPid_ReportsAlreadyExited()
    {
        using var service = new MonitorService();

        ProcessKillResult result = service.KillProcess(FindMissingPid());

        Assert.True(result.Success);
        Assert.Equal("Процесс уже завершён", result.Detail);
    }

    [Fact]
    public void KillProcess_ForbidsSelfAndSystemPids()
    {
        using var service = new MonitorService();

        ProcessKillResult self = service.KillProcess(Environment.ProcessId);
        Assert.False(self.Success);
        Assert.Contains("само приложение", self.Detail);

        foreach (int pid in new[] { -10, 0, 1, 2, 3, 4 })
        {
            ProcessKillResult result = service.KillProcess(pid);
            Assert.False(result.Success);
            Assert.Contains("Системный процесс", result.Detail);
        }
    }

    static Process StartSleeper()
    {
        string ping = System.IO.Path.Combine(Environment.SystemDirectory, "ping.exe");
        var info = new System.Diagnostics.ProcessStartInfo(ping, "-n 60 127.0.0.1")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        return Process.Start(info)!;
    }

    static int FindMissingPid()
    {
        for (int pid = 50000; pid < 60000; pid++)
        {
            try
            {
                using var existing = Process.GetProcessById(pid);
            }
            catch (ArgumentException)
            {
                return pid;
            }
            catch (InvalidOperationException)
            {
                return pid;
            }
        }
        throw new InvalidOperationException("Не найден свободный PID для теста.");
    }
}
