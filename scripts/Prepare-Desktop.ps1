# Default: synthetic navy contour wallpaper for reproducible visual review, not the owner's wallpaper.
# -Wallpaper <png/jpg>: use that picture instead (owner-desktop preview). -Width/-Height: try that screen size.
param([string]$Wallpaper = '', [int]$Width = 0, [int]$Height = 0)
$ErrorActionPreference='Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class WallpaperNative {
 [DllImport("user32.dll",CharSet=CharSet.Unicode)] public static extern bool SystemParametersInfo(int action,int param,string value,int flags);
}
'@
if ($Width -gt 0 -and $Height -gt 0) {
 Add-Type @'
using System;
using System.Runtime.InteropServices;
public static class DisplayNative {
 [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
 public struct DEVMODE {
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string dmDeviceName;
  public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra; public int dmFields;
  public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
  public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
  [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string dmFormName;
  public short dmLogPixels; public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
  public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
 }
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
 [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int ChangeDisplaySettings(ref DEVMODE dm, int flags);
 public static int Resize(int w, int h) {
  var dm = new DEVMODE(); dm.dmSize = (short)Marshal.SizeOf(typeof(DEVMODE));
  if (!EnumDisplaySettings(null, -1, ref dm)) return -100;
  dm.dmPelsWidth = w; dm.dmPelsHeight = h; dm.dmFields = 0x80000 | 0x100000;
  return ChangeDisplaySettings(ref dm, 0);
 }
}
'@
 # Hosted runners may refuse; the review then simply stays at the runner's own size.
 $code = [DisplayNative]::Resize($Width, $Height)
 Write-Host "ChangeDisplaySettings ${Width}x${Height}: $code"
 Start-Sleep -Milliseconds 800
}
if ($Wallpaper) {
 $source = [Drawing.Image]::FromFile((Resolve-Path $Wallpaper))
 $bitmap = New-Object Drawing.Bitmap $source
 $source.Dispose()
} else {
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
$g.Dispose()
}
$file = Join-Path $env:RUNNER_TEMP 'ryzen-review-wallpaper.bmp'
$bitmap.Save($file,[Drawing.Imaging.ImageFormat]::Bmp)
$bitmap.Dispose()
[WallpaperNative]::SystemParametersInfo(20,0,$file,3) | Out-Null
$shell = New-Object -ComObject Shell.Application
$shell.MinimizeAll()
[Runtime.InteropServices.Marshal]::FinalReleaseComObject($shell) | Out-Null
Start-Sleep -Milliseconds 700
