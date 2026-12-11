$ErrorActionPreference = 'Stop'
# Compare RC3 with the actual RC2 release, on the same wallpaper/runner.
# RC2's explicit --capture path creates a fixture and never touches Ryzen/power plans.
New-Item -ItemType Directory -Force review/before,baseline-src | Out-Null
git archive v4.0.0-rc.2 -o baseline.tar
if ($LASTEXITCODE -ne 0) { throw "RC2 tag unavailable" }
tar -xf baseline.tar -C baseline-src
try {
    $capture = 'baseline-src/WindowsCapture.cs'
    $source = Get-Content $capture -Raw
    $source = $source.Replace('            Check(DesktopHost.GetParent(widget.Handle)', @'
            controller.UpdateSettings(s => {
                var area = Screen.PrimaryScreen!.WorkingArea;
                s.WidgetX = area.Right - 324 - 12; s.WidgetY = area.Bottom - 60 - 30;
            });
            menu.ShowAndActivate(); await Task.Delay(300);
            Shot("rc3-menu-desktop", screen);
            menu.Hide(); settings.Hide(); MinimizeAllApps(); await Task.Delay(400);
            var clickPoint = widget.DesktopScreenPosition;
            SetCursorPos(clickPoint.X + 270, clickPoint.Y + 30);
            mouse_event(8, 0, 0, 0, UIntPtr.Zero); mouse_event(16, 0, 0, 0, UIntPtr.Zero);
            await Task.Delay(300);
            // Render the actual old menu through RC2's capture seam. This is
            // surface evidence, not a recording of the owner's original click.
            widget.ShowMenuForCapture(new Point(Screen.PrimaryScreen!.WorkingArea.Right - 350,
                Screen.PrimaryScreen!.WorkingArea.Bottom - 310));
            await Task.Delay(300);
            Shot("rc3-widget-clicks", screen);
            System.Windows.Forms.SendKeys.SendWait("{ESC}");
            menu.ShowAndActivate();
            controller.UpdateSettings(s => { s.WidgetX = Screen.PrimaryScreen!.WorkingArea.Left + 80; s.WidgetY = Screen.PrimaryScreen!.WorkingArea.Top + Screen.PrimaryScreen!.WorkingArea.Height / 2 + 12; });
            Check(DesktopHost.GetParent(widget.Handle)
'@)
    Set-Content $capture $source -Encoding utf8
    dotnet publish baseline-src/RyzenTempGlass.csproj -c Release -r win-x64 --self-contained false -o baseline-dist | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "RC2 publish failed" }
    $p = Start-Process -FilePath "$PWD/baseline-dist/Ryzen Temp.exe" -ArgumentList "--capture `"$PWD/review/before`"" -PassThru
    try {
        if (!$p.WaitForExit(150000)) { Stop-Process -Id $p.Id -Force; throw "RC2 capture timed out" }
        if (!(Test-Path review/before/capture-success.txt)) {
            Get-Content review/before/capture-failure.txt -ErrorAction SilentlyContinue
            throw "RC2 baseline capture failed"
        }
    } finally {
        if (!$p.HasExited) { Stop-Process -Id $p.Id -Force }
    }
    Remove-Item review/before/fixture,review/before/fixture-settings.json -Recurse -Force -ErrorAction SilentlyContinue
} finally {
    Remove-Item baseline-src,baseline-dist,baseline.tar -Recurse -Force -ErrorAction SilentlyContinue
}
