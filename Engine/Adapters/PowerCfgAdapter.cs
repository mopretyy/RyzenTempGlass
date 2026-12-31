using System;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;

namespace RyzenTempGlass.Engine;

public sealed class PowerCfgAdapter : IPowerCfg
{
    static readonly Regex PlanGuidRegex = new(@"[0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}", RegexOptions.Compiled);
    readonly IProcessRunner _runner;
    readonly string _powerCfgPath;

    public PowerCfgAdapter(IProcessRunner runner, string? powerCfgPath = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _powerCfgPath = string.IsNullOrWhiteSpace(powerCfgPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "powercfg.exe")
            : powerCfgPath;
    }

    public string GetActivePlan()
    {
        var result = _runner.Run(_powerCfgPath, ["/getactivescheme"], null, 30000);
        if (result.ExitCode == 0)
        {
            var match = PlanGuidRegex.Match(result.StdOut ?? "");
            if (!match.Success) match = PlanGuidRegex.Match(result.StdErr ?? "");
            if (match.Success) return Guid.Parse(match.Value).ToString("D");
        }
        throw new EngineException("Could not identify the active Windows power plan.");
    }

    public string GetPlanList() => RunChecked("/list");

    public string QueryScheme(string plan) => RunChecked("/qh", plan);

    public void DuplicateScheme(string source, string destination) => RunChecked("/duplicatescheme", source, destination);

    public void RenameScheme(string plan, string name) => RunChecked("/changename", plan, name);

    public void SetActive(string plan) => RunChecked("/setactive", plan);

    public void SetValueIndex(bool ac, string plan, string subGroup, string setting, int value) =>
        RunChecked(ac ? "/setacvalueindex" : "/setdcvalueindex", plan, subGroup, setting, value.ToString(CultureInfo.InvariantCulture));

    public void DeleteScheme(string plan) => RunChecked("/delete", plan);

    string RunChecked(params string[] arguments)
    {
        var result = _runner.Run(_powerCfgPath, arguments, null, 30000);
        var output = Combine(result.StdOut, result.StdErr);
        if (result.ExitCode != 0)
            throw new EngineException($"powercfg {string.Join(" ", arguments)} failed: {output}");
        return output;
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
