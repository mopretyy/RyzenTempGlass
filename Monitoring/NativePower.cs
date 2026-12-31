using System;
using System.Runtime.InteropServices;

namespace RyzenTempGlass.Monitoring;

internal static class NativePower
{
    public static BatterySample? ReadBattery(BatteryDevice? device)
    {
        if (device != null)
        {
            try
            {
                BatterySample? sample = device.Read();
                if (sample is BatterySample s && s.Present) return s;
            }
            catch
            {
            }
        }
        return ReadBattery();
    }

    public static BatterySample? ReadBattery()
    {
        try
        {
            int size = Marshal.SizeOf<SystemBatteryState>();
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                uint status = CallNtPowerInformation(SystemBatteryStateLevel, IntPtr.Zero, 0, buffer, (uint)size);
                if (status != 0) return Fallback();
                var state = Marshal.PtrToStructure<SystemBatteryState>(buffer);
                if (state.BatteryPresent == 0) return Fallback();

                bool onAc = state.AcOnLine != 0;
                bool charging = state.Charging != 0;
                bool discharging = state.Discharging != 0;
                long signedRate = unchecked((int)state.Rate);
                double? rate = signedRate == 0 || signedRate == int.MinValue ? null : Math.Abs(signedRate);
                return new BatterySample(
                    Present: true,
                    OnAc: onAc,
                    Charging: charging,
                    Discharging: discharging,
                    DischargeRateMw: discharging ? rate : null,
                    ChargeRateMw: charging ? rate : null,
                    RemainingCapacityMwh: state.RemainingCapacity > 0 ? state.RemainingCapacity : null,
                    FullCapacityMwh: state.MaxCapacity > 0 ? state.MaxCapacity : null,
                    VoltageMv: null);
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch
        {
            return Fallback();
        }
    }

    static BatterySample? Fallback()
    {
        try
        {
            if (!GetSystemPowerStatus(out SystemPowerStatus status)) return null;
            if (status.BatteryPercent == 255 || (status.BatteryFlag & 128) != 0) return null;
            bool onAc = status.AcLineStatus == 1;
            bool charging = (status.BatteryFlag & 8) != 0 || (onAc && status.BatteryPercent < 100);
            bool discharging = !onAc;
            return new BatterySample(
                Present: true,
                OnAc: onAc,
                Charging: charging,
                Discharging: discharging,
                DischargeRateMw: null,
                ChargeRateMw: null,
                RemainingCapacityMwh: null,
                FullCapacityMwh: null,
                VoltageMv: null);
        }
        catch
        {
            return null;
        }
    }

    public static int? ReadBatteryPercent()
    {
        try
        {
            if (!GetSystemPowerStatus(out SystemPowerStatus status)) return null;
            if (status.BatteryPercent == 255) return null;
            return Math.Clamp((int)status.BatteryPercent, 0, 100);
        }
        catch
        {
            return null;
        }
    }

    public static bool? ReadOnAc()
    {
        try
        {
            if (!GetSystemPowerStatus(out SystemPowerStatus status)) return null;
            if (status.AcLineStatus == 255) return null;
            return status.AcLineStatus == 1;
        }
        catch
        {
            return null;
        }
    }

    public static ulong[]? ReadSystemTimes()
    {
        try
        {
            return GetSystemTimes(out ulong idle, out ulong kernel, out ulong user)
                ? new[] { idle, kernel, user }
                : null;
        }
        catch
        {
            return null;
        }
    }

    public static MemorySnapshot ReadMemory()
    {
        try
        {
            var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (!GlobalMemoryStatusEx(ref status)) return new MemorySnapshot();
            ulong used = status.TotalPhys > status.AvailPhys ? status.TotalPhys - status.AvailPhys : 0;
            return new MemorySnapshot
            {
                UsedGb = MonitorMath.BytesToGb(used),
                TotalGb = MonitorMath.BytesToGb(status.TotalPhys)
            };
        }
        catch
        {
            return new MemorySnapshot();
        }
    }

    const int SystemBatteryStateLevel = 5;

    [StructLayout(LayoutKind.Sequential)]
    struct SystemBatteryState
    {
        public byte AcOnLine;
        public byte BatteryPresent;
        public byte Charging;
        public byte Discharging;
        public byte Spare1;
        public byte Spare2;
        public byte Spare3;
        public uint MaxCapacity;
        public uint RemainingCapacity;
        public uint Rate;
        public uint EstimatedTime;
        public uint DefaultAlert1;
        public uint DefaultAlert2;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SystemPowerStatus
    {
        public byte AcLineStatus;
        public byte BatteryFlag;
        public byte BatteryPercent;
        public byte Reserved1;
        public uint BatteryTimeRemaining;
        public uint Reserved2;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("powrprof.dll")]
    static extern uint CallNtPowerInformation(int informationLevel, IntPtr inputBuffer, uint inputBufferLength, IntPtr outputBuffer, uint outputBufferLength);

    [DllImport("kernel32.dll")]
    static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

    [DllImport("kernel32.dll")]
    static extern bool GetSystemTimes(out ulong idleTime, out ulong kernelTime, out ulong userTime);

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);
}
