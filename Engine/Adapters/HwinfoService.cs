using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace RyzenTempGlass.Engine;

public sealed class HwinfoService : IHwinfo
{
    static readonly Regex SectionRegex = new(@"^\s*\[(.+?)\]\s*$", RegexOptions.Compiled);
    readonly ISystemInfo _system;
    readonly Action<TimeSpan> _sleep;

    public HwinfoService(ISystemInfo system, Action<TimeSpan>? sleep = null)
    {
        _system = system ?? throw new ArgumentNullException(nameof(system));
        _sleep = sleep ?? Thread.Sleep;
    }

    public string? FindIniPath()
    {
        foreach (var root in new[] { _system.ProgramFiles, _system.ProgramFilesX86 })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var path = Path.Combine(root, "HWiNFO64", "HWiNFO64.INI");
            if (File.Exists(path)) return path;
        }
        return null;
    }

    public string? ReadValue(string iniPath, string name)
    {
        if (string.IsNullOrWhiteSpace(iniPath) || !File.Exists(iniPath)) return null;
        var pattern = new Regex(@"^\s*" + Regex.Escape(name) + @"\s*=\s*(.+?)\s*$", RegexOptions.IgnoreCase);
        foreach (var line in File.ReadAllLines(iniPath))
        {
            var match = pattern.Match(line);
            if (match.Success) return match.Groups[1].Value;
        }
        return null;
    }

    public void WriteValue(string iniPath, string name, string? value)
    {
        var entry = !string.IsNullOrEmpty(value) ? name + "=" + value : null;
        var pattern = new Regex(@"^\s*" + Regex.Escape(name) + @"\s*=", RegexOptions.IgnoreCase);
        var lines = File.ReadAllLines(iniPath);
        var result = new List<string>(lines.Length + 1);
        var inSettings = false;
        var written = false;
        foreach (var line in lines)
        {
            var sectionMatch = SectionRegex.Match(line);
            if (sectionMatch.Success)
            {
                if (inSettings && !written && entry != null)
                {
                    result.Add(entry);
                    written = true;
                }
                inSettings = sectionMatch.Groups[1].Value.Equals("Settings", StringComparison.OrdinalIgnoreCase);
                result.Add(line);
                continue;
            }
            if (inSettings && pattern.IsMatch(line))
            {
                if (entry != null && !written)
                {
                    result.Add(entry);
                    written = true;
                }
                continue;
            }
            result.Add(line);
        }
        if (inSettings && !written && entry != null)
            result.Add(entry);
        File.WriteAllText(iniPath, string.Join("\r\n", result) + "\r\n", new UTF8Encoding(false));
    }

    public void RestartSensors()
    {
        var processes = Process.GetProcessesByName("HWiNFO64");
        if (processes.Length == 0) return;
        string? exe = null;
        try
        {
            foreach (var process in processes)
            {
                if (string.IsNullOrEmpty(exe))
                {
                    try { exe = process.MainModule?.FileName; } catch { }
                }
                try { process.Kill(); } catch { }
            }
        }
        finally
        {
            foreach (var process in processes)
                process.Dispose();
        }

        if (string.IsNullOrEmpty(exe))
            exe = Path.Combine(_system.ProgramFiles, "HWiNFO64", "HWiNFO64.EXE");
        _sleep(TimeSpan.FromMilliseconds(800));
        try
        {
            if (File.Exists(exe))
            {
                var started = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
                started?.Dispose();
            }
        }
        catch
        {
        }
    }
}
