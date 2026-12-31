using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Threading;

namespace RyzenTempGlass.Monitoring;

public sealed class MonitorService : IDisposable
{
    const int SampleIntervalMs = 1000;
    const int CloseGraceMs = 600;
    const int KillWaitMs = 2000;

    readonly object _gate = new();
    readonly object _sampleGate = new();
    CancellationTokenSource? _cts;
    Thread? _thread;
    PdhSampler? _pdh;
    BatteryDevice? _batteryDevice;
    volatile MonitorSnapshot _snapshot = MonitorSnapshot.Empty;
    ulong _prevIdle;
    ulong _prevKernel;
    ulong _prevUser;
    bool _hasSystemTimes;
    Dictionary<int, (ulong Ticks, DateTime Time)> _prevProcessTicks = new();
    volatile bool _disposed;

    public MonitorSnapshot Snapshot => _snapshot;

    public JsonNode ToJson() => _snapshot.ToJson();

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _thread != null) return;
            var cts = new CancellationTokenSource();
            var thread = new Thread(() => SampleLoop(cts.Token))
            {
                IsBackground = true,
                Name = "RyzenTemp.Monitor",
                Priority = ThreadPriority.BelowNormal
            };
            _cts = cts;
            _thread = thread;
            lock (_sampleGate)
            {
                _hasSystemTimes = false;
                _prevProcessTicks = new Dictionary<int, (ulong Ticks, DateTime Time)>();
            }
            thread.Start();
        }
    }

    public void Stop()
    {
        Thread? thread;
        CancellationTokenSource? cts;
        lock (_gate)
        {
            thread = _thread;
            cts = _cts;
        }
        if (thread == null) return;
        try
        {
            cts?.Cancel();
        }
        catch
        {
        }
        if (thread.IsAlive && thread != Thread.CurrentThread)
        {
            try
            {
                thread.Join(SampleIntervalMs * 3 + 500);
            }
            catch
            {
            }
        }
        lock (_gate)
        {
            if (ReferenceEquals(_thread, thread) && !thread.IsAlive)
            {
                _thread = null;
                _cts = null;
                try
                {
                    cts?.Dispose();
                }
                catch
                {
                }
            }
        }
    }

    void SampleLoop(CancellationToken token)
    {
        while (!_disposed && !token.IsCancellationRequested)
        {
            try
            {
                lock (_sampleGate)
                {
                    if (!_disposed && !token.IsCancellationRequested)
                        SampleLocked();
                }
            }
            catch
            {
            }

            try
            {
                if (token.WaitHandle.WaitOne(SampleIntervalMs)) break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
        }
    }

    void SampleLocked()
    {
        _pdh ??= new PdhSampler();
        _batteryDevice ??= new BatteryDevice();
        Sample(_pdh, _batteryDevice);
    }

    public void RefreshNow()
    {
        lock (_sampleGate)
        {
            if (_disposed) return;
            try
            {
                SampleLocked();
            }
            catch
            {
            }
        }
    }

    public ProcessKillResult KillProcess(int pid)
    {
        if (pid <= 4)
            return new ProcessKillResult(false, "Системный процесс защищён");
        if (pid == Environment.ProcessId)
            return new ProcessKillResult(false, "Нельзя завершить само приложение");

        Process process;
        try
        {
            process = Process.GetProcessById(pid);
        }
        catch (ArgumentException)
        {
            return new ProcessKillResult(true, "Процесс уже завершён");
        }
        catch (InvalidOperationException)
        {
            return new ProcessKillResult(true, "Процесс уже завершён");
        }
        catch (Exception ex)
        {
            return new ProcessKillResult(false, $"Не удалось завершить: {ex.Message}");
        }

        using (process)
        {
            try
            {
                if (process.HasExited)
                {
                    RefreshNow();
                    return new ProcessKillResult(true, "Процесс уже завершён");
                }

                bool asked = false;
                try
                {
                    asked = process.CloseMainWindow();
                }
                catch
                {
                }
                if (asked && process.WaitForExit(CloseGraceMs))
                {
                    RefreshNow();
                    return new ProcessKillResult(true, "Процесс завершён");
                }
                if (process.HasExited)
                {
                    RefreshNow();
                    return new ProcessKillResult(true, "Процесс завершён");
                }

                process.Kill();
                process.WaitForExit(KillWaitMs);
                RefreshNow();
                return new ProcessKillResult(true, "Процесс завершён");
            }
            catch (Win32Exception ex)
            {
                return new ProcessKillResult(false, ex.NativeErrorCode == 5
                    ? "Не удалось завершить: доступ запрещён"
                    : $"Не удалось завершить: {ex.Message}");
            }
            catch (InvalidOperationException)
            {
                RefreshNow();
                return new ProcessKillResult(true, "Процесс уже завершён");
            }
            catch (Exception ex)
            {
                return new ProcessKillResult(false, $"Не удалось завершить: {ex.Message}");
            }
        }
    }

    void Sample(PdhSampler pdh, BatteryDevice batteryDevice)
    {
        DateTime now = DateTime.UtcNow;

        BatterySample? battery = NativePower.ReadBattery(batteryDevice);
        int? fallbackPercent = NativePower.ReadBatteryPercent();
        pdh.Collect();
        double? apuMilliwatts = pdh.ReadApuMilliwatts();
        IReadOnlyList<(string Name, double Value)>? gpuEngines = pdh.ReadGpuEngines();

        double? cpuPercent = ReadCpuPercent();
        IReadOnlyDictionary<int, double>? gpuByPid = gpuEngines == null ? null : MonitorMath.AggregateGpuByPid(gpuEngines);
        MemorySnapshot memory = NativePower.ReadMemory();
        IReadOnlyList<ProcessSample> processes = ReadProcesses(now, gpuByPid);

        bool onAc = battery is BatterySample b ? b.OnAc : (NativePower.ReadOnAc() ?? false);
        _snapshot = new MonitorSnapshot
        {
            OnAc = onAc,
            Watts = MonitorMath.BuildWatts(battery, apuMilliwatts),
            Battery = MonitorMath.BuildBattery(battery, fallbackPercent),
            Cpu = new CpuSnapshot { Percent = cpuPercent },
            Gpu = new GpuSnapshot { Percent = gpuByPid == null ? null : TotalGpuPercent(gpuByPid) },
            Memory = memory,
            Processes = MonitorMath.SelectTopProcesses(processes)
        };
    }

    double? ReadCpuPercent()
    {
        ulong[]? times = NativePower.ReadSystemTimes();
        if (times == null) return null;
        ulong idle = times[0], kernel = times[1], user = times[2];
        if (!_hasSystemTimes)
        {
            _prevIdle = idle;
            _prevKernel = kernel;
            _prevUser = user;
            _hasSystemTimes = true;
            return null;
        }

        double? percent = MonitorMath.ComputeCpuPercent(_prevIdle, _prevKernel, _prevUser, idle, kernel, user);
        _prevIdle = idle;
        _prevKernel = kernel;
        _prevUser = user;
        return percent;
    }

    static double? TotalGpuPercent(IReadOnlyDictionary<int, double> gpuByPid)
    {
        if (gpuByPid.Count == 0) return 0.0;
        double total = 0;
        foreach (double value in gpuByPid.Values)
        {
            if (!double.IsNaN(value) && !double.IsInfinity(value) && value > 0) total += value;
        }
        return MonitorMath.ClampPercent(total);
    }

    IReadOnlyList<ProcessSample> ReadProcesses(DateTime now, IReadOnlyDictionary<int, double>? gpuByPid)
    {
        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return Array.Empty<ProcessSample>();
        }

        var currentTicks = new Dictionary<int, (ulong Ticks, DateTime Time)>(processes.Length);
        var result = new List<ProcessSample>(processes.Length);
        int processorCount = Environment.ProcessorCount;

        foreach (Process process in processes)
        {
            try
            {
                int pid = process.Id;
                if (pid <= 4) continue;

                string name;
                try
                {
                    name = process.ProcessName;
                }
                catch
                {
                    continue;
                }

                long workingSet = 0;
                try
                {
                    workingSet = process.WorkingSet64;
                }
                catch
                {
                }

                bool hasTicks = false;
                ulong ticks = 0;
                try
                {
                    ticks = (ulong)Math.Max(0L, process.TotalProcessorTime.Ticks);
                    hasTicks = true;
                }
                catch
                {
                }

                double cpuPercent = 0.0;
                if (hasTicks)
                {
                    if (_prevProcessTicks.TryGetValue(pid, out var prev))
                    {
                        TimeSpan elapsed = now - prev.Time;
                        ulong delta = ticks >= prev.Ticks ? ticks - prev.Ticks : 0;
                        cpuPercent = MonitorMath.ComputeProcessCpuPercent(0, delta, elapsed, processorCount);
                    }
                    currentTicks[pid] = (ticks, now);
                }
                else if (_prevProcessTicks.TryGetValue(pid, out var prev))
                {
                    currentTicks[pid] = prev;
                }

                result.Add(new ProcessSample
                {
                    Pid = pid,
                    Name = name,
                    CpuPercent = cpuPercent,
                    GpuPercent = MonitorMath.GpuPercentForPid(gpuByPid, pid) ?? 0.0,
                    MemoryMb = (int)Math.Clamp(workingSet / 1024L / 1024L, 0, int.MaxValue)
                });
            }
            catch
            {
            }
            finally
            {
                process.Dispose();
            }
        }

        _prevProcessTicks = currentTicks;
        return result;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        Stop();
        lock (_sampleGate)
        {
            _pdh?.Dispose();
            _pdh = null;
            _batteryDevice?.Dispose();
            _batteryDevice = null;
        }
    }
}
