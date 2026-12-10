@echo off
setlocal
cd /d "%~dp0"

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [ERROR] .NET SDK not found. Install .NET 10 SDK: https://dotnet.microsoft.com/download/dotnet/10.0
    exit /b 1
)

echo Restoring and publishing RyzenTempGlass (win-x64)...
dotnet publish RyzenTempGlass.csproj -c Release -r win-x64 -p:PublishSingleFile=true --self-contained false -o dist
if errorlevel 1 (
    echo [ERROR] Build failed.
    exit /b 1
)

echo.
echo Done! Output in "%~dp0dist\Ryzen Temp.exe"
endlocal
