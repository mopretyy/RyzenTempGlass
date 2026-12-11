using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace RyzenTempGlass;

static class IconHelper
{
    public static Icon LoadAppIcon(string? classicRoot = null, Size? size = null)
    {
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            using var stream = asm.GetManifestResourceStream("RyzenTempGlass.CPU.ico");
            if (stream != null)
                return new Icon(stream, size ?? new Size(32, 32));
        }
        catch { }

        if (!string.IsNullOrWhiteSpace(classicRoot))
        {
            var icoPath = Path.Combine(classicRoot, "CPU.ico");
            if (File.Exists(icoPath))
            {
                try { return new Icon(icoPath); } catch { }
            }
        }

        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
            {
                var extracted = Icon.ExtractAssociatedIcon(exe);
                if (extracted != null) return extracted;
            }
        }
        catch { }

        return SystemIcons.Application;
    }
}
