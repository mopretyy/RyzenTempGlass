using System;

namespace RyzenTempGlass.Engine;

public static class EngineRuntime
{
    public static EngineServices CreateDefault(EnginePaths paths, TimeSpan? applyDelay = null, IEngineFileSystem? files = null, IProcessRunner? runner = null)
    {
        var fs = files ?? PhysicalFileSystem.Instance;
        var r = runner ?? new SystemProcessRunner();
        var sys = new SystemInfoService();
        return new EngineServices
        {
            Power = new PowerCfgAdapter(r),
            RyzenAdj = new RyzenAdjRunner(paths, r, fs),
            Brightness = new WmiBrightness(),
            Lenovo = new WmiLenovo(),
            ChromeSpeech = new ChromeSpeechService(),
            Hwinfo = new HwinfoService(sys),
            GpuPrefs = new RegistryGpuPrefs(),
            Dgpu = new DgpuService(),
            System = sys,
            ScheduledTasks = new ScheduledTasksService(r),
            Files = fs,
            ApplyDelay = applyDelay ?? TimeSpan.Zero,
        };
    }
}
