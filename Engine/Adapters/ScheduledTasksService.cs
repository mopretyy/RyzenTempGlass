using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace RyzenTempGlass.Engine;

public sealed class ScheduledTasksService : IScheduledTasks
{
    readonly IProcessRunner _runner;
    readonly string _schtasksPath;

    public ScheduledTasksService(IProcessRunner runner)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _schtasksPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "schtasks.exe");
    }

    public bool Exists(string taskName) =>
        _runner.Run(_schtasksPath, ["/Query", "/TN", taskName], null, 15000).ExitCode == 0;

    public bool IsEnabled(string taskName)
    {
        var result = _runner.Run(_schtasksPath, ["/Query", "/TN", taskName, "/XML"], null, 15000);
        if (result.ExitCode != 0) return false;
        try
        {
            var xml = (result.StdOut ?? "").TrimStart('\uFEFF', ' ', '\t', '\r', '\n');
            if (xml.Length == 0) return false;
            var document = XDocument.Parse(xml);
            var settings = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "Settings");
            XElement? enabled = null;
            if (settings != null)
                enabled = settings.Elements().FirstOrDefault(e => e.Name.LocalName == "Enabled");
            enabled ??= document.Descendants().FirstOrDefault(e => e.Name.LocalName == "Enabled");
            if (enabled == null) return true;
            return bool.TryParse(enabled.Value.Trim(), out var value) && value;
        }
        catch
        {
            return false;
        }
    }

    public void Disable(string taskName)
    {
        var result = _runner.Run(_schtasksPath, ["/Change", "/TN", taskName, "/DISABLE"], null, 15000);
        if (result.ExitCode == 0) return;
        var output = Combine(result.StdOut, result.StdErr);
        throw new EngineException($"schtasks /Change /TN {taskName} /DISABLE failed: {output}");
    }

    static string Combine(string? stdout, string? stderr)
    {
        var hasOut = !string.IsNullOrEmpty(stdout);
        var hasErr = !string.IsNullOrEmpty(stderr);
        if (hasOut && hasErr) return stdout + "\n" + stderr;
        if (hasOut) return stdout!;
        return stderr ?? "";
    }
}
