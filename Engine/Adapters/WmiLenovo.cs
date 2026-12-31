using System;
using System.Collections.Generic;
using System.Globalization;
using System.Management;

namespace RyzenTempGlass.Engine;

public sealed class WmiLenovo : ILenovo
{
    const string WmiScope = "root\\wmi";
    const string GameZoneQuery = "SELECT * FROM LENOVO_GAMEZONE_DATA";

    public int GetSmartFanMode()
    {
        var devices = new List<ManagementObject>();
        try
        {
            using var searcher = new ManagementObjectSearcher(WmiScope, GameZoneQuery);
            using var results = searcher.Get();
            foreach (ManagementObject device in results)
                devices.Add(device);

            var selected = SelectDevice(devices);
            using var response = selected.InvokeMethod("GetSmartFanMode", null, null);
            object? data = response?["Data"];
            var mode = -1;
            if (data != null && data != DBNull.Value)
            {
                try { mode = Convert.ToInt32(data, CultureInfo.InvariantCulture); }
                catch { mode = -1; }
            }
            if (mode != 1 && mode != 2 && mode != 3)
                throw new EngineException("Lenovo did not report a standard Quiet, Balance or Performance mode.");
            return mode;
        }
        catch (EngineException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EngineException(ex.Message, ex);
        }
        finally
        {
            foreach (var device in devices)
                device.Dispose();
        }
    }

    public void SetSmartFanMode(int mode)
    {
        var devices = new List<ManagementObject>();
        try
        {
            using var searcher = new ManagementObjectSearcher(WmiScope, GameZoneQuery);
            using var results = searcher.Get();
            foreach (ManagementObject device in results)
                devices.Add(device);

            var selected = SelectDevice(devices);
            var response = selected.InvokeMethod("SetSmartFanMode", new object[] { (uint)mode });
            (response as IDisposable)?.Dispose();
        }
        catch (EngineException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EngineException(ex.Message, ex);
        }
        finally
        {
            foreach (var device in devices)
                device.Dispose();
        }
    }

    static ManagementObject SelectDevice(List<ManagementObject> devices)
    {
        ManagementObject? active = null;
        var activeCount = 0;
        foreach (var device in devices)
        {
            if (device["Active"] is bool flag && flag)
            {
                active = device;
                activeCount++;
            }
        }
        if (activeCount == 1 && active != null) return active;
        if (devices.Count == 1) return devices[0];
        throw new EngineException("The Lenovo firmware interface could not be identified.");
    }
}
