using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;

namespace RyzenTempGlass.Engine;

public sealed class SystemProcessRunner : IProcessRunner
{
    public ProcessResult Run(string fileName, IReadOnlyList<string> arguments, string? workingDirectory = null, int timeoutMs = 30000)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        if (!string.IsNullOrWhiteSpace(workingDirectory))
            startInfo.WorkingDirectory = workingDirectory;
        foreach (var argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception ex)
        {
            throw new EngineException($"Could not start {fileName}: {ex.Message}", ex);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        if (!process.WaitForExit(timeoutMs))
        {
            try { process.Kill(entireProcessTree: true); } catch { }
            try { process.WaitForExit(2000); } catch { }
            var timedOutStdout = ReadToEnd(stdoutTask);
            var timedOutStderr = ReadToEnd(stderrTask);
            return new ProcessResult(-1, timedOutStdout, timedOutStderr + " timeout");
        }

        var stdout = ReadToEnd(stdoutTask);
        var stderr = ReadToEnd(stderrTask);
        return new ProcessResult(process.ExitCode, stdout, stderr);
    }

    static string ReadToEnd(Task<string> task)
    {
        try
        {
            return task.Wait(5000) ? task.Result : "";
        }
        catch
        {
            return "";
        }
    }
}
