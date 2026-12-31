using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Management;
using System.Text.RegularExpressions;

namespace RyzenTempGlass.Engine;

public sealed class ChromeSpeechService : IChromeSpeech
{
    static readonly Regex SpeechServiceRegex = new(
        @"(?:^|\s)--utility-sub-type=media\.mojom\.SpeechRecognitionService(?:\s|$)",
        RegexOptions.Compiled);
    readonly string _chromePath;
    readonly int _sessionId;

    public ChromeSpeechService(string? chromePath = null, int? sessionId = null)
    {
        _chromePath = string.IsNullOrWhiteSpace(chromePath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Google\\Chrome\\Application\\chrome.exe")
            : chromePath;
        if (sessionId.HasValue)
        {
            _sessionId = sessionId.Value;
        }
        else
        {
            using var current = Process.GetCurrentProcess();
            _sessionId = current.SessionId;
        }
    }

    public ChromeSpeechOutcome StopSodaServices()
    {
        var lines = new List<string>();
        try
        {
            var stopped = 0;
            using var searcher = new ManagementObjectSearcher(
                "root\\cimv2",
                $"SELECT ProcessId, ExecutablePath, CommandLine FROM Win32_Process WHERE Name='chrome.exe' AND SessionId={_sessionId}");
            using var results = searcher.Get();
            foreach (ManagementObject service in results)
            {
                using (service)
                {
                    var executablePath = service["ExecutablePath"]?.ToString();
                    if (!string.Equals(executablePath, _chromePath, StringComparison.OrdinalIgnoreCase)) continue;
                    var commandLine = service["CommandLine"]?.ToString();
                    if (string.IsNullOrEmpty(commandLine) || !SpeechServiceRegex.IsMatch(commandLine)) continue;

                    var pidValue = service["ProcessId"];
                    if (pidValue == null) continue;
                    int pid;
                    try { pid = Convert.ToInt32(pidValue, CultureInfo.InvariantCulture); }
                    catch { continue; }

                    try
                    {
                        using var process = Process.GetProcessById(pid);
                        if (!HasSodaModule(process)) continue;
                        process.Kill();
                        lines.Add($"Chrome SODA speech service stopped (PID {pid}).");
                        stopped++;
                    }
                    catch (ArgumentException) { }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }

            if (stopped == 0)
                lines.Add("No active Chrome SODA speech service found.");
            return new ChromeSpeechOutcome(true, lines);
        }
        catch (Exception ex)
        {
            return new ChromeSpeechOutcome(false, new[] { $"Chrome speech service could not be checked or stopped: {ex.Message}" });
        }
    }

    static bool HasSodaModule(Process process)
    {
        foreach (ProcessModule module in process.Modules)
        {
            if (string.Equals(module.ModuleName, "SODA.dll", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }
}
