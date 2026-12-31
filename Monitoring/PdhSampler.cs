using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace RyzenTempGlass.Monitoring;

internal sealed class PdhSampler : IDisposable
{
    const uint PdhFmtDouble = 0x00000200;
    const uint PdhMoreData = 0x800007D2;
    const uint PdhCstatusValidData = 0x00000000;
    const uint PdhCstatusNewData = 0x00000001;
    const long PdhRetryIntervalTicks = 30L * 10_000_000L;

    const string ApuCounterPath = @"\Energy Meter(rapl_package0_pkg)\Power";
    const string ApuWildcardCounterPath = @"\Energy Meter(*)\Power";
    const string GpuEngineCounterPath = @"\GPU Engine(*)\Utilization Percentage";

    IntPtr _query;
    IntPtr _apuCounter;
    IntPtr _gpuCounter;
    bool _apuWildcard;
    long _nextApuAttemptTicks;
    long _nextGpuAttemptTicks;
    bool _disposed;

    public void Collect()
    {
        if (!EnsureQuery()) return;
        EnsureApuCounter();
        EnsureGpuCounter();
        TryCollect();
    }

    public double? ReadApuMilliwatts()
    {
        if (_disposed || _apuCounter == IntPtr.Zero) return null;

        double? value;
        if (_apuWildcard)
        {
            value = null;
            foreach (var (name, itemValue) in ReadArray(_apuCounter))
            {
                if (name.IndexOf("pkg", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    value = itemValue;
                    break;
                }
            }
        }
        else
        {
            value = ReadSingle(_apuCounter);
        }

        if (value is double mw && (double.IsNaN(mw) || double.IsInfinity(mw) || mw < 0)) return null;
        return value;
    }

    public IReadOnlyList<(string Name, double Value)>? ReadGpuEngines()
    {
        if (_disposed || _gpuCounter == IntPtr.Zero) return null;
        return ReadArray(_gpuCounter);
    }

    bool EnsureQuery()
    {
        if (_disposed) return false;
        if (_query != IntPtr.Zero) return true;
        try
        {
            uint status = PdhOpenQueryW(null, IntPtr.Zero, out IntPtr query);
            if (status != 0 || query == IntPtr.Zero) return false;
            _query = query;
            return true;
        }
        catch
        {
            return false;
        }
    }

    void EnsureApuCounter()
    {
        if (_apuCounter != IntPtr.Zero) return;
        long now = DateTime.UtcNow.Ticks;
        if (now < _nextApuAttemptTicks) return;
        _nextApuAttemptTicks = now + PdhRetryIntervalTicks;

        _apuCounter = TryAddSingle(ApuCounterPath);
        if (_apuCounter != IntPtr.Zero)
        {
            _apuWildcard = false;
            return;
        }

        _apuCounter = TryAddSingle(ApuWildcardCounterPath);
        _apuWildcard = _apuCounter != IntPtr.Zero;
    }

    void EnsureGpuCounter()
    {
        if (_gpuCounter != IntPtr.Zero) return;
        long now = DateTime.UtcNow.Ticks;
        if (now < _nextGpuAttemptTicks) return;
        _nextGpuAttemptTicks = now + PdhRetryIntervalTicks;
        _gpuCounter = TryAddSingle(GpuEngineCounterPath);
    }

    IntPtr TryAddSingle(string path)
    {
        try
        {
            uint status = PdhAddEnglishCounterW(_query, path, IntPtr.Zero, out IntPtr counter);
            if (status != 0 || counter == IntPtr.Zero)
            {
                if (counter != IntPtr.Zero) PdhRemoveCounter(counter);
                return IntPtr.Zero;
            }
            return counter;
        }
        catch
        {
            return IntPtr.Zero;
        }
    }

    bool TryCollect()
    {
        try
        {
            return PdhCollectQueryData(_query) == 0;
        }
        catch
        {
            return false;
        }
    }

    static double? ReadSingle(IntPtr counter)
    {
        try
        {
            uint status = PdhGetFormattedCounterValue(counter, PdhFmtDouble, out _, out PdhFmtCounterValue value);
            if (status != 0) return null;
            if (value.CStatus != PdhCstatusValidData && value.CStatus != PdhCstatusNewData) return null;
            return value.DoubleValue;
        }
        catch
        {
            return null;
        }
    }

    static IReadOnlyList<(string Name, double Value)> ReadArray(IntPtr counter)
    {
        IntPtr buffer = IntPtr.Zero;
        try
        {
            uint size = 0;
            uint itemCount = 0;
            uint status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, out itemCount, IntPtr.Zero);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (status != PdhMoreData || size == 0 || itemCount == 0) return Array.Empty<(string, double)>();
                buffer = Marshal.AllocHGlobal((int)size);
                uint allocatedSize = size;
                status = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref allocatedSize, out itemCount, buffer);
                if (status != PdhMoreData) break;
                Marshal.FreeHGlobal(buffer);
                buffer = IntPtr.Zero;
                size = allocatedSize;
            }
            if (status != 0 || itemCount == 0 || buffer == IntPtr.Zero) return Array.Empty<(string, double)>();

            int stride = Marshal.SizeOf<PdhFmtCounterValueItem>();
            var list = new List<(string, double)>((int)itemCount);
            for (int i = 0; i < itemCount; i++)
            {
                var item = Marshal.PtrToStructure<PdhFmtCounterValueItem>(buffer + i * stride);
                if (item.CStatus != PdhCstatusValidData && item.CStatus != PdhCstatusNewData) continue;
                string? name = item.SzName != IntPtr.Zero ? Marshal.PtrToStringUni(item.SzName) : null;
                if (string.IsNullOrEmpty(name)) continue;
                list.Add((name!, item.DoubleValue));
            }
            return list;
        }
        catch
        {
            return Array.Empty<(string, double)>();
        }
        finally
        {
            if (buffer != IntPtr.Zero) Marshal.FreeHGlobal(buffer);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try
        {
            if (_apuCounter != IntPtr.Zero) PdhRemoveCounter(_apuCounter);
            if (_gpuCounter != IntPtr.Zero) PdhRemoveCounter(_gpuCounter);
            if (_query != IntPtr.Zero) PdhCloseQuery(_query);
        }
        catch
        {
        }
        _apuCounter = IntPtr.Zero;
        _gpuCounter = IntPtr.Zero;
        _query = IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PdhFmtCounterValue
    {
        public uint CStatus;
        public double DoubleValue;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct PdhFmtCounterValueItem
    {
        public IntPtr SzName;
        public uint CStatus;
        public double DoubleValue;
    }

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhOpenQueryW(string? szDataSource, IntPtr dwUserData, out IntPtr phQuery);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhAddEnglishCounterW(IntPtr hQuery, string szFullCounterPath, IntPtr dwUserData, out IntPtr phCounter);

    [DllImport("pdh.dll")]
    static extern uint PdhCollectQueryData(IntPtr hQuery);

    [DllImport("pdh.dll")]
    static extern uint PdhGetFormattedCounterValue(IntPtr hCounter, uint dwFormat, out uint lpdwType, out PdhFmtCounterValue value);

    [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
    static extern uint PdhGetFormattedCounterArrayW(IntPtr hCounter, uint dwFormat, ref uint lpdwBufferSize, out uint lpdwItemCount, IntPtr itemBuffer);

    [DllImport("pdh.dll")]
    static extern uint PdhRemoveCounter(IntPtr hCounter);

    [DllImport("pdh.dll")]
    static extern uint PdhCloseQuery(IntPtr hQuery);
}
