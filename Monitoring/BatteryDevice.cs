using System;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace RyzenTempGlass.Monitoring;

internal sealed class BatteryDevice : IDisposable
{
    const uint DigcfPresent = 0x02;
    const uint DigcfDeviceInterface = 0x10;
    const uint GenericRead = 0x80000000;
    const uint GenericWrite = 0x40000000;
    const uint FileShareRead = 0x01;
    const uint FileShareWrite = 0x02;
    const uint OpenExisting = 3;

    const uint IoctlBatteryQueryTag = 0x294040;
    const uint IoctlBatteryQueryInformation = 0x294044;
    const uint IoctlBatteryQueryStatus = 0x29404C;

    const uint BatteryInformationLevel = 0;
    const uint PowerStateOnline = 0x1;
    const uint PowerStateDischarging = 0x2;
    const uint PowerStateCharging = 0x4;

    const int ReopenCooldownMs = 3000;
    const int MaxInterfaces = 32;
    const int BatteryInformationSize = 36;
    const int FullChargedCapacityOffset = 16;

    static readonly Guid BatteryInterfaceClass = new("72631e54-78a4-11d0-bcf7-00aa00b7b32a");

    readonly object _gate = new();
    SafeFileHandle? _handle;
    uint _tag;
    uint _fullChargedCapacity;
    long _lastOpenAttemptMs;
    bool _disposed;

    public BatterySample? Read()
    {
        lock (_gate)
        {
            if (_disposed) return null;
            try
            {
                if (_handle == null && !TryOpen()) return null;
                if (_handle == null) return null;

                if (!TryQueryTag(_handle, out uint tag))
                {
                    Invalidate();
                    return null;
                }

                if (tag != _tag)
                {
                    _tag = tag;
                    _fullChargedCapacity = 0;
                    if (CanReopen() && !TryOpen()) return null;
                    if (_handle == null) return null;
                }

                if (_fullChargedCapacity == 0)
                {
                    if (!TryQueryInformation(_handle, _tag, out uint fullChargedCapacity))
                    {
                        Invalidate();
                        return null;
                    }
                    _fullChargedCapacity = fullChargedCapacity;
                }

                if (!TryQueryStatus(_handle, _tag, out uint powerState, out uint capacity, out uint voltage, out int rate))
                {
                    Invalidate();
                    return null;
                }

                bool onAc = (powerState & PowerStateOnline) != 0;
                bool discharging = (powerState & PowerStateDischarging) != 0;
                bool charging = (powerState & PowerStateCharging) != 0;

                double? dischargeRateMw = rate < 0 ? -(double)rate : (discharging ? rate : null);
                double? chargeRateMw = rate > 0 ? rate : null;

                return new BatterySample(
                    Present: true,
                    OnAc: onAc,
                    Charging: charging,
                    Discharging: discharging,
                    DischargeRateMw: dischargeRateMw,
                    ChargeRateMw: chargeRateMw,
                    RemainingCapacityMwh: capacity > 0 ? capacity : null,
                    FullCapacityMwh: _fullChargedCapacity > 0 ? _fullChargedCapacity : null,
                    VoltageMv: voltage > 0 ? voltage : null);
            }
            catch
            {
                Invalidate();
                return null;
            }
        }
    }

    bool CanReopen()
    {
        long now = Environment.TickCount64;
        return _lastOpenAttemptMs == 0 || now - _lastOpenAttemptMs >= ReopenCooldownMs;
    }

    bool TryOpen()
    {
        if (_disposed) return false;
        if (!CanReopen()) return false;
        _lastOpenAttemptMs = Environment.TickCount64;
        CloseHandle();
        _tag = 0;
        _fullChargedCapacity = 0;

        Guid interfaceClass = BatteryInterfaceClass;
        IntPtr infoSet = SetupDiGetClassDevsW(
            ref interfaceClass, IntPtr.Zero, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
        if (infoSet == IntPtr.Zero || infoSet == new IntPtr(-1)) return false;

        try
        {
            for (uint index = 0; index < MaxInterfaces; index++)
            {
                var data = new SpDeviceInterfaceData
                {
                    CbSize = (uint)Marshal.SizeOf<SpDeviceInterfaceData>()
                };
                if (!SetupDiEnumDeviceInterfaces(infoSet, IntPtr.Zero, ref interfaceClass, index, ref data))
                    break;

                string? path = GetInterfacePath(infoSet, ref data);
                if (string.IsNullOrEmpty(path)) continue;

                SafeFileHandle handle = CreateFileW(
                    path!,
                    GenericRead | GenericWrite,
                    FileShareRead | FileShareWrite,
                    IntPtr.Zero,
                    OpenExisting,
                    0,
                    IntPtr.Zero);
                if (handle.IsInvalid)
                {
                    handle.Dispose();
                    continue;
                }

                if (!TryQueryTag(handle, out uint tag))
                {
                    handle.Dispose();
                    continue;
                }

                _handle = handle;
                _tag = tag;
                return true;
            }
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(infoSet);
        }

        return false;
    }

    static string? GetInterfacePath(IntPtr infoSet, ref SpDeviceInterfaceData data)
    {
        SetupDiGetDeviceInterfaceDetailW(infoSet, ref data, IntPtr.Zero, 0, out uint requiredSize, IntPtr.Zero);
        if (requiredSize == 0 || requiredSize > 64 * 1024) return null;

        IntPtr detail = Marshal.AllocHGlobal((int)requiredSize);
        try
        {
            Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
            if (!SetupDiGetDeviceInterfaceDetailW(infoSet, ref data, detail, requiredSize, out _, IntPtr.Zero))
                return null;
            return Marshal.PtrToStringUni(IntPtr.Add(detail, 4));
        }
        finally
        {
            Marshal.FreeHGlobal(detail);
        }
    }

    static bool TryQueryTag(SafeFileHandle handle, out uint tag)
    {
        tag = 0;
        byte[] input = new byte[4];
        byte[] output = new byte[4];
        if (!DeviceIoControl(handle, IoctlBatteryQueryTag, input, input.Length, output, output.Length, out int returned, IntPtr.Zero))
            return false;
        if (returned < 4) return false;
        tag = BinaryPrimitives.ReadUInt32LittleEndian(output);
        return true;
    }

    static bool TryQueryInformation(SafeFileHandle handle, uint tag, out uint fullChargedCapacity)
    {
        fullChargedCapacity = 0;
        byte[] input = new byte[12];
        BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(0, 4), tag);
        BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(4, 4), BatteryInformationLevel);
        byte[] output = new byte[BatteryInformationSize];
        if (!DeviceIoControl(handle, IoctlBatteryQueryInformation, input, input.Length, output, output.Length, out int returned, IntPtr.Zero))
            return false;
        if (returned < FullChargedCapacityOffset + 4) return false;
        fullChargedCapacity = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(FullChargedCapacityOffset, 4));
        return true;
    }

    static bool TryQueryStatus(SafeFileHandle handle, uint tag, out uint powerState, out uint capacity, out uint voltage, out int rate)
    {
        powerState = 0;
        capacity = 0;
        voltage = 0;
        rate = 0;
        byte[] input = new byte[20];
        BinaryPrimitives.WriteUInt32LittleEndian(input.AsSpan(0, 4), tag);
        byte[] output = new byte[16];
        if (!DeviceIoControl(handle, IoctlBatteryQueryStatus, input, input.Length, output, output.Length, out int returned, IntPtr.Zero))
            return false;
        if (returned < 16) return false;
        powerState = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(0, 4));
        capacity = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(4, 4));
        voltage = BinaryPrimitives.ReadUInt32LittleEndian(output.AsSpan(8, 4));
        rate = BinaryPrimitives.ReadInt32LittleEndian(output.AsSpan(12, 4));
        return true;
    }

    void CloseHandle()
    {
        SafeFileHandle? handle = _handle;
        _handle = null;
        if (handle == null) return;
        try
        {
            handle.Dispose();
        }
        catch
        {
        }
    }

    void Invalidate()
    {
        CloseHandle();
        _tag = 0;
        _fullChargedCapacity = 0;
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            Invalidate();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SpDeviceInterfaceData
    {
        public uint CbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr hwndParent, uint flags);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr deviceInfoSet, IntPtr deviceInfoData, ref Guid interfaceClassGuid, uint memberIndex, ref SpDeviceInterfaceData deviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr deviceInfoSet, ref SpDeviceInterfaceData deviceInterfaceData, IntPtr deviceInterfaceDetailData, uint deviceInterfaceDetailDataSize, out uint requiredSize, IntPtr deviceInfoData);

    [DllImport("setupapi.dll", ExactSpelling = true, SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string fileName, uint desiredAccess, uint shareMode, IntPtr securityAttributes, uint creationDisposition, uint flagsAndAttributes, IntPtr templateFile);

    [DllImport("kernel32.dll", ExactSpelling = true, SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle device, uint ioControlCode, byte[]? inBuffer, int inBufferSize, byte[]? outBuffer, int outBufferSize, out int bytesReturned, IntPtr overlapped);
}
