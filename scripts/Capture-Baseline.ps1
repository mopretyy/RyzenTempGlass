$ErrorActionPreference = 'Stop'
# Compare RC2 with the actual RC1 release, not the obsolete v2 dashboard.
# RC1's explicit --capture path creates a fixture and never touches Ryzen/power plans.
New-Item -ItemType Directory -Force review/before,baseline-src | Out-Null
git archive v4.0.0-rc.1 -o baseline.tar
if ($LASTEXITCODE -ne 0) { throw "RC1 tag unavailable" }
tar -xf baseline.tar -C baseline-src
try {
    dotnet publish baseline-src/RyzenTempGlass.csproj -c Release -r win-x64 --self-contained false -o baseline-dist | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "RC1 publish failed" }
    $p = Start-Process -FilePath "$PWD/baseline-dist/Ryzen Temp.exe" -ArgumentList "--capture `"$PWD/review/before`"" -PassThru
    try {
        if (!$p.WaitForExit(150000)) { Stop-Process -Id $p.Id -Force; throw "RC1 capture timed out" }
        if (!(Test-Path review/before/capture-success.txt)) {
            Get-Content review/before/capture-failure.txt -ErrorAction SilentlyContinue
            throw "RC1 baseline capture failed"
        }
    } finally {
        if (!$p.HasExited) { Stop-Process -Id $p.Id -Force }
    }
    Remove-Item review/before/fixture,review/before/fixture-settings.json -Recurse -Force -ErrorAction SilentlyContinue
} finally {
    Remove-Item baseline-src,baseline-dist,baseline.tar -Recurse -Force -ErrorAction SilentlyContinue
}
