using System;
using System.Globalization;

namespace RyzenTempGlass.Engine;

public sealed class LenovoQuiet
{
    readonly EngineServices _services;
    readonly EnginePaths _paths;
    readonly EngineLog _log;

    public LenovoQuiet(EngineServices services, EnginePaths paths, EngineLog log)
    {
        _services = services;
        _paths = paths;
        _log = log;
    }

    public int Enter()
    {
        var current = _services.Lenovo.GetSmartFanMode();
        if (current != 1 && !_services.Files.FileExists(_paths.LenovoStatePath))
            _services.Files.WriteAllText(_paths.LenovoStatePath, current.ToString(CultureInfo.InvariantCulture));
        SetMode(1);
        _log.Write("Lenovo Quiet mode confirmed.");
        return 0;
    }

    public int Leave()
    {
        if (!_services.Files.FileExists(_paths.LenovoStatePath)) return 0;
        var current = _services.Lenovo.GetSmartFanMode();
        var original = _services.Files.ReadAllText(_paths.LenovoStatePath)?.Trim();
        if (original is not ("2" or "3"))
            throw new EngineException("Saved Lenovo mode is invalid.");
        if (current == 1)
        {
            SetMode(int.Parse(original, CultureInfo.InvariantCulture));
            _log.Write("Previous Lenovo mode restored.");
        }
        else
        {
            _log.Write("Lenovo mode was changed manually and has been preserved.");
        }
        _services.Files.DeleteFile(_paths.LenovoStatePath);
        return 0;
    }

    public string Status()
    {
        var current = _services.Lenovo.GetSmartFanMode();
        var name = current switch
        {
            1 => "Quiet",
            2 => "Balance",
            3 => "Performance",
            _ => ""
        };
        return "Lenovo mode: " + name;
    }

    void SetMode(int mode)
    {
        var current = _services.Lenovo.GetSmartFanMode();
        if (current == mode) return;
        if (mode == 3 && !_services.System.IsOnAc)
            throw new EngineException("Reconnect AC and use R to restore the previous Lenovo Performance mode.");
        var plan = _services.Power.GetActivePlan();
        try
        {
            _services.Lenovo.SetSmartFanMode(mode);
            for (var i = 0; i < 5; i++)
            {
                if (_services.Lenovo.GetSmartFanMode() == mode) return;
                if (i < 4) _services.Sleep(TimeSpan.FromMilliseconds(180));
            }
            throw new EngineException("Lenovo did not confirm the new thermal mode.");
        }
        finally
        {
            var active = _services.Power.GetActivePlan();
            if (!string.Equals(active, plan, StringComparison.OrdinalIgnoreCase))
            {
                _services.Power.SetActive(plan);
                if (!string.Equals(_services.Power.GetActivePlan(), plan, StringComparison.OrdinalIgnoreCase))
                    throw new EngineException("Could not restore the Windows power plan after the Lenovo change.");
            }
        }
    }
}
