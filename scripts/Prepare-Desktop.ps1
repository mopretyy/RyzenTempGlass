# Synthetic navy contour wallpaper for reproducible visual review, not the owner's wallpaper.
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class WallpaperNative {
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(int action,int param,string value,int flags);
}
'@
$bitmap = New-Object Drawing.Bitmap 1920,1080
$g = [Drawing.Graphics]::FromImage($bitmap)
$g.SmoothingMode='AntiAlias'
$g.Clear([Drawing.Color]::FromArgb(12,20,39))
for ($i=0; $i -lt 37; $i++) {
 $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(85,133,98,220)),1.2
 try {
  $offset=$i*35
  $g.DrawBezier($pen,-500+$offset,1050,150+$offset,-350,600+$offset,1700,2100+$offset,-200)
 } finally { $pen.Dispose() }
}
$file = Join-Path $env:RUNNER_TEMP 'ryzen-review-wallpaper.bmp'
$bitmap.Save($file,[Drawing.Imaging.ImageFormat]::Bmp)
$g.Dispose(); $bitmap.Dispose()
[WallpaperNative]::SystemParametersInfo(20,0,$file,3) | Out-Null
$shell = New-Object -ComObject Shell.Application
$shell.MinimizeAll()
[Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) | Out-Null
Start-Sleep -Milliseconds 700
