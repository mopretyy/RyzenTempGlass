using System;
using System.Collections.Generic;
using System.Management;

namespace RyzenTempGlass.Engine;

public sealed class WmiBrightness : IBrightness
{
    const string WmiScope = "root\\wmi";

    public IReadOnlyList<BrightnessPanel> GetPanels()
    {
        var panels = new List<BrightnessPanel>();
        try
        {
            using var searcher = new ManagementObjectSearcher(WmiScope, "SELECT InstanceName, CurrentBrightness, Active FROM WmiMonitorBrightness");
            using var results = searcher.Get();
            foreach (ManagementObject monitor in results)
            {
                using (monitor)
                {
                    if (!(monitor["Active"] is bool active && active)) continue;
                    var instanceName = monitor["InstanceName"]?.ToString();
                    if (string.IsNullOrEmpty(instanceName)) continue;
                    var currentBrightness = Convert.ToByte(monitor["CurrentBrightness"]);
                    panels.Add(new BrightnessPanel(instanceName, currentBrightness));
                }
            }
        }
        catch (EngineException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EngineException(ex.Message, ex);
        }
        return panels;
    }

    public void SetBrightness(string instanceName, byte brightness)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(WmiScope, "SELECT InstanceName, Active FROM WmiMonitorBrightnessMethods");
            using var results = searcher.Get();
            foreach (ManagementObject method in results)
            {
                using (method)
                {
                    if (!(method["Active"] is bool active && active)) continue;
                    var name = method["InstanceName"]?.ToString();
                    if (!string.Equals(name, instanceName, StringComparison.OrdinalIgnoreCase)) continue;
                    var response = method.InvokeMethod("WmiSetBrightness", new object[] { (uint)0, brightness });
                    (response as IDisposable)?.Dispose();
                    return;
                }
            }
            throw new EngineException("Windows does not expose a brightness control for this panel.");
        }
        catch (EngineException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EngineException(ex.Message, ex);
        }
    }
}
