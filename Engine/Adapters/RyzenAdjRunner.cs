using System;
using System.Collections.Generic;
using System.IO;

namespace RyzenTempGlass.Engine;

public sealed class RyzenAdjRunner : IRyzenAdj
{
    readonly EnginePaths _paths;
    readonly IProcessRunner _runner;
    readonly IEngineFileSystem _files;
    readonly int _timeoutMs;
    readonly object _gate = new();
    bool _provisioned;

    public RyzenAdjRunner(EnginePaths paths, IProcessRunner? runner = null, IEngineFileSystem? files = null, int timeoutMs = 30000)
    {
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _runner = runner ?? new SystemProcessRunner();
        _files = files ?? PhysicalFileSystem.Instance;
        _timeoutMs = timeoutMs;
    }

    string ExecutablePath => Path.Combine(_paths.EngineDirectory, "ryzenadj.exe");

    public bool IsAvailable
    {
        get
        {
            try
            {
                EnsureProvisioned();
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    public RyzenAdjResult Run(IReadOnlyList<string> arguments)
    {
        EnsureProvisioned();
        var executable = ExecutablePath;
        ProcessResult result;
        try
        {
            result = _runner.Run(executable, arguments, _paths.EngineDirectory, _timeoutMs);
        }
        catch (EngineException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new EngineException($"Could not run ryzenadj: {ex.Message}", ex);
        }

        var parts = new List<string>(2);
        if (!string.IsNullOrEmpty(result.StdOut)) parts.Add(result.StdOut);
        if (!string.IsNullOrEmpty(result.StdErr)) parts.Add(result.StdErr);
        return new RyzenAdjResult(result.ExitCode, string.Join("\n", parts));
    }

    void EnsureProvisioned()
    {
        lock (_gate)
        {
            if (_provisioned) return;
            try
            {
                BinaryProvisioner.ExtractAll(_paths.EngineDirectory, _files);
                _provisioned = true;
            }
            catch (EngineException)
            {
                throw;
            }
            catch (Exception ex)
            {
                throw new EngineException($"Could not prepare ryzenadj: {ex.Message}", ex);
            }
        }
    }
}
