using System;
using System.Runtime.InteropServices;

namespace RyzenTempGlass.Engine;

public sealed class DgpuService : IDgpu
{
    const uint DnHasProblem = 0x00000400;
    const uint DnStarted = 0x00000008;
    const uint CmLocateDevNodeNormal = 0;
    const uint NoFlags = 0;

    [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern uint CM_Locate_DevNodeW(out uint devInst, [MarshalAs(UnmanagedType.LPWStr)] string deviceId, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint devInst, uint flags);

    [DllImport("cfgmgr32.dll", ExactSpelling = true)]
    static extern uint CM_Enable_DevNode(uint devInst, uint flags);

    public void EnsureEnabled(string instanceId)
    {
        var locate = CM_Locate_DevNodeW(out var devInst, instanceId, CmLocateDevNodeNormal);
        if (locate != 0)
            throw new EngineException($"Could not re-enable the NVIDIA GPU: device not found ({instanceId}, code {locate}).");

        var statusResult = CM_Get_DevNode_Status(out var status, out _, devInst, NoFlags);
        if (statusResult != 0) status = 0;
        if ((status & DnHasProblem) != 0 || (status & DnStarted) == 0)
        {
            var enable = CM_Enable_DevNode(devInst, NoFlags);
            if (enable != 0)
                throw new EngineException($"Could not re-enable the NVIDIA GPU: enable failed (code {enable}).");
        }
    }
}
