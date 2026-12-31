using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace RyzenTempGlass.Engine;

public sealed class EngineLog
{
    readonly IEngineFileSystem _files;
    readonly string _path;
    readonly object _gate = new();

    public string Path => _path;

    public EngineLog(IEngineFileSystem files, string path)
    {
        _files = files;
        _path = path;
    }

    public void Write(string line)
    {
        if (line == null) return;
        lock (_gate)
            _files.AppendAllText(_path, line + "\n");
    }

    public void WriteRange(IEnumerable<string> lines)
    {
        foreach (var line in lines) Write(line);
    }

    public IReadOnlyList<string> ReadAll()
    {
        lock (_gate)
            return _files.ReadAllLines(_path);
    }

    public static string? MatchProfileLog(IEnumerable<string> lines, string activeSchemeGuid)
    {
        foreach (var line in lines.Reverse())
        {
            var match = Regex.Match(line.Trim(), @"^Profile key=([123]); scheme=([0-9a-fA-F\-]+)$");
            if (match.Success && string.Equals(match.Groups[2].Value, activeSchemeGuid, StringComparison.OrdinalIgnoreCase))
                return match.Groups[1].Value;
        }
        return null;
    }
}
