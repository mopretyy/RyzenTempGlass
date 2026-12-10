# Ryzen Temp Glass

WinForms + WebView2 "glass" widget for monitoring and tuning a Ryzen CPU/APU on Windows
(reads telemetry, shows a frosted-glass overlay UI, drives RyzenAdj / power plans).

## Stack

- .NET 10 (`net10.0-windows`, `win-x64`), WinForms
- WebView2 (Edge) hosting the UI — the HTML is embedded into the assembly
- `System.Management` (WMI) for CPU/platform data
- The app self-elevates (UAC) on start, because sensor reads and RyzenAdj need admin rights

## Layout

| Path | Purpose |
|---|---|
| `Program.cs` | Entire app logic: entry point, UAC elevation, `GlassWindow`, sensors, RyzenAdj calls, WebView2 host, JS bridge |
| `ui/index.html` | The whole UI (HTML/CSS/JS), embedded as a resource |
| `app.manifest` | Requested execution level / DPI awareness |
| `CPU.ico` | App icon |
| `RyzenTempGlass.csproj` | Project + NuGet references |
| `dist/` | **Prebuilt, ready-to-run output** (not source) — exe, pdb, WebView2 loader + runtimes |

## Build

```powershell
dotnet build -c Release -r win-x64
dotnet publish -c Release -r win-x64 -p:PublishSingleFile=true -o dist
```

Requires the .NET 10 SDK, Windows, and the WebView2 Runtime installed on the machine.
Output assembly name is `Ryzen Temp.exe`.

## Runtime notes (hard-coded paths)

`GlassWindow` expects an external RyzenAdj installation on disk:

- `D:\App\RyzenAdj`
- `D:\App\RyzenAdj\Ryzen Control Classic`

Those absolute paths are baked into `Program.cs` and will need changing for another machine.
