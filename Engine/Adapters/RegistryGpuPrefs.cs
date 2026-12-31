using System;
using System.Collections.Generic;
using System.Diagnostics;
using Microsoft.Win32;

namespace RyzenTempGlass.Engine;

public sealed class RegistryGpuPrefs : IGpuPrefs
{
    const string PreferencesKeyPath = @"Software\Microsoft\DirectX\UserGpuPreferences";

    public bool KeyExists
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(PreferencesKeyPath);
            return key != null;
        }
    }

    public string? GetValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(PreferencesKeyPath);
        return key?.GetValue(name)?.ToString();
    }

    public void SetValue(string name, string value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(PreferencesKeyPath, writable: true);
        if (key == null) throw new EngineException("Could not open the DirectX GPU preferences registry key.");
        key.SetValue(name, value, RegistryValueKind.String);
    }

    public void RemoveValue(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(PreferencesKeyPath, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }

    public IReadOnlyList<string> FindRunningExecutablePaths(IReadOnlyList<string> processNames)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var paths = new List<string>();
        foreach (var name in processNames)
        {
            if (string.IsNullOrWhiteSpace(name)) continue;
            var processes = Process.GetProcessesByName(name);
            foreach (var process in processes)
            {
                using (process)
                {
                    try
                    {
                        var path = process.MainModule?.FileName;
                        if (!string.IsNullOrWhiteSpace(path) && seen.Add(path))
                            paths.Add(path);
                    }
                    catch
                    {
                    }
                }
            }
        }
        return paths;
    }
}
