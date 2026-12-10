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
$settings = Join-Path $env:APPDATA 'RyzenTempGlass/settings.json'
$backup = if (Test-Path $settings) { [IO.File]::ReadAllText($settings) } else { $null }
$fixture = Join-Path $env:RUNNER_TEMP 'baseline-fixture'
New-Item -ItemType Directory -Force "$fixture/Ryzen Control Classic",(Split-Path $settings) | Out-Null
@'
param([string]$ApplyProfile,[string]$ResultPath)
@{Status='ACTIVE';Detail='CI baseline fixture';BrightnessWarning=$false} | ConvertTo-Json | Set-Content -LiteralPath $ResultPath -Encoding UTF8
'@ | Set-Content "$fixture/Ryzen Control Classic/Ryzen Temp Menu.ps1"
@{ RyzenAdjPath=$fixture; WidgetEnabled=$true } | ConvertTo-Json | Set-Content $settings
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
 # On a fresh Windows runner WebView can finish painting after the top-level window is ready.
 for ($i=0; $i -lt 30; $i++) {
   Shot 'before-main' $bounds
   if ((Get-Item review/before-main.png).Length -gt 8000) { break }
   Start-Sleep -Seconds 1
 }
 [CaptureNative]::SetCursorPos(($r.Left+100),($r.Top+[int]($bounds.Height*.65))) | Out-Null
 [CaptureNative]::mouse_event(2,0,0,0,[UIntPtr]::Zero)
 [CaptureNative]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 Start-Sleep -Seconds 6
 [CaptureNative]::SetCursorPos(0,0) | Out-Null
 Shot 'before-main' $bounds
 Shot 'before-desktop' ([Windows.Forms.Screen]::PrimaryScreen.Bounds)
 [CaptureNative]::SetCursorPos(($r.Right-90),($r.Top+23)) | Out-Null
 [CaptureNative]::mouse_event(2,0,0,0,[UIntPtr]::Zero)
 [CaptureNative]::mouse_event(4,0,0,0,[UIntPtr]::Zero)
 Start-Sleep -Milliseconds 700
 [CaptureNative]::SetCursorPos(0,0) | Out-Null
 Start-Sleep -Milliseconds 400
 Shot 'before-settings' $bounds
} finally {
 if (!$p.HasExited) { Stop-Process -Id $p.Id -Force }
 # Ensure baseline WebView children no longer hold the single-instance mutex.
 Start-Sleep -Seconds 1
 Remove-Item baseline-src,baseline-dist,baseline.tar -Recurse -Force
 if ($null -ne $backup) { [IO.File]::WriteAllText($settings,$backup) } else { Remove-Item $settings -Force }
 Remove-Item $fixture -Recurse -Force
}
