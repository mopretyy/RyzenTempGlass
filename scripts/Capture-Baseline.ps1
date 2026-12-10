$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class CaptureNative {
 [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left,Top,Right,Bottom; }
 [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
 [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
 [DllImport("user32.dll")] public static extern bool SetCursorPos(int x,int y);
 [DllImport("user32.dll")] public static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);
}
'@
function Shot($name, $rect) {
 $image = New-Object Drawing.Bitmap $rect.Width,$rect.Height
 $g = [Drawing.Graphics]::FromImage($image)
 try { $g.CopyFromScreen($rect.Location,[Drawing.Point]::Empty,$rect.Size); $image.Save((Join-Path $env:GITHUB_WORKSPACE "review/$name.png")) }
 finally { $g.Dispose(); $image.Dispose() }
}
New-Item -ItemType Directory -Force review,baseline-src | Out-Null
git archive b57b316 -o baseline.tar
tar -xf baseline.tar -C baseline-src
dotnet publish baseline-src/RyzenTempGlass.csproj -c Release -r win-x64 --self-contained false -o baseline-dist | Out-Host
if ($LASTEXITCODE -ne 0) { throw "Baseline publish failed" }
$p = Start-Process -FilePath "$PWD/baseline-dist/Ryzen Temp.exe" -PassThru
try {
 Start-Sleep -Seconds 12
 $p.Refresh()
 if ($p.HasExited) { throw "Baseline app exited" }
 $h = $p.MainWindowHandle
 [CaptureNative]::SetForegroundWindow($h) | Out-Null
 Start-Sleep -Milliseconds 700
 $r = New-Object CaptureNative+Rect
 [CaptureNative]::GetWindowRect($h,[ref]$r) | Out-Null
 $bounds = New-Object Drawing.Rectangle $r.Left,$r.Top,($r.Right-$r.Left),($r.Bottom-$r.Top)
 Shot 'before-main' $bounds
 Shot 'before-desktop' ([Windows.Forms.Screen]::PrimaryScreen.Bounds)
 [CaptureNative]::SetCursorPos(($r.Left+365),($r.Top+23)) | Out-Null
 [CaptureNative]::mouse_event(2,0,0,0,[UIntPtr]::Zero)
 [CaptureNative]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 Start-Sleep -Milliseconds 700
 Shot 'before-settings' $bounds
} finally {
 if (!$p.HasExited) { Stop-Process -Id $p.Id -Force }
 # Ensure baseline WebView children no longer hold the single-instance mutex.
 Start-Sleep -Seconds 1
 Remove-Item baseline-src,baseline-dist,baseline.tar -Recurse -Force
}
