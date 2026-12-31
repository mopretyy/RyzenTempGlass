using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace RyzenTempGlass;

public sealed class AppSettings
{
    public const string DefaultRyzenAdjPath = @"D:\App\RyzenAdj";

    [System.Text.Json.Serialization.JsonIgnore]
    internal string? StoragePath { get; set; }

    public string RyzenAdjPath { get; set; } = DefaultRyzenAdjPath;
    public bool WidgetEnabled { get; set; } = true;
    // Legacy WidgetTopMost in old JSON is intentionally ignored: v3 is desktop-only.
    public int WidgetOpacity { get; set; } = 62;
    public string WidgetMaterial { get; set; } = "crystal";
    public string WidgetStyle { get; set; } = "wallpaper-glass";
    public bool SmartTransparency { get; set; } = true;
    public bool WidgetLabel { get; set; } = true;
    public bool WidgetLocked { get; set; }
    public string WidgetCorner { get; set; } = "free";
    public string? WidgetScreen { get; set; }
    public int WidgetScale { get; set; } = 100;
    public bool WallpaperColor { get; set; } = true;
    public string CustomColor { get; set; } = "#982ed8";
    public string MenuTint { get; set; } = "wallpaper";
    public bool RightClickMenu { get; set; } = true;
    public bool PauseWidgetUnderLoad { get; set; } = true;

    public void NormalizeAppearance()
    {
        if (WidgetCorner is not ("free" or "top-right" or "top-left" or "bottom-right" or "bottom-left")) WidgetCorner = "free";
        WidgetOpacity = Math.Clamp(WidgetOpacity, 25, 90);
        if (WidgetMaterial is not ("crystal" or "frost" or "smoke"))
            WidgetMaterial = "crystal";
        if (WidgetStyle is not ("wallpaper-glass" or "clear-glass" or "revera-glass" or "frost" or "black" or "black-tint" or "buttons" or "windows11"))
            WidgetStyle = "wallpaper-glass";
        if (WidgetScale is not (80 or 100 or 120)) WidgetScale = 100;
        if (MenuTint is not ("wallpaper" or "neutral")) MenuTint = "wallpaper";
        if (CustomColor == null || !System.Text.RegularExpressions.Regex.IsMatch(CustomColor, "^#[0-9a-fA-F]{6}$"))
            CustomColor = "#982ed8";
    }
    public int? WidgetX { get; set; }
    public int? WidgetY { get; set; }

    public static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RyzenTempGlass");

    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static AppSettings Load(string? customPath = null)
    {
        var path = customPath ?? SettingsFilePath;
        try
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                var parsed = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                if (parsed != null)
                {
                    if (string.IsNullOrWhiteSpace(parsed.RyzenAdjPath))
                        parsed.RyzenAdjPath = DefaultRyzenAdjPath;
                    parsed.NormalizeAppearance();
                    parsed.StoragePath = customPath;
                    return parsed;
                }
            }
        }
        catch
        {
            // Повреждённый или недоступный файл настроек — используем значения по умолчанию.
        }
        return new AppSettings();
    }

    public void Save(string? customPath = null)
    {
        var path = customPath ?? StoragePath ?? SettingsFilePath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        NormalizeAppearance();
        var json = JsonSerializer.Serialize(this, JsonOptions);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true);
    }

    public (string AppRoot, string ClassicRoot) ResolvePaths()
    {
        var raw = string.IsNullOrWhiteSpace(RyzenAdjPath)
            ? DefaultRyzenAdjPath
            : RyzenAdjPath.Trim().TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        var directScript = Path.Combine(raw, "Ryzen Temp Menu.ps1");
        var classicDirName = Path.GetFileName(raw);
        if (File.Exists(directScript) ||
            string.Equals(classicDirName, "Ryzen Control Classic", StringComparison.OrdinalIgnoreCase))
        {
            var parent = Directory.GetParent(raw)?.FullName ?? raw;
            return (parent, raw);
        }

        return (raw, Path.Combine(raw, "Ryzen Control Classic"));
    }

    public string GetMenuScriptPath() => Path.Combine(ResolvePaths().ClassicRoot, "Ryzen Temp Menu.ps1");

    public bool ScriptExists()
    {
        using var stream = typeof(Engine.BinaryProvisioner).Assembly.GetManifestResourceStream(
            Engine.BinaryProvisioner.ResourcePrefix + "ryzenadj.exe");
        return stream != null;
    }

    static Rectangle PrimaryArea => Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080);

    public Point GetSafeWidgetLocation(Size widgetSize)
    {
        if (WidgetCorner != "free")
        {
            var screen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName == WidgetScreen) ?? Screen.PrimaryScreen;
            return SurfacePlacement.Corner(screen?.WorkingArea ?? new Rectangle(0, 0, 1920, 1080), widgetSize, WidgetCorner);
        }
        var primary = PrimaryArea;
        var requested = WidgetX.HasValue && WidgetY.HasValue
            ? new Point(WidgetX.Value, WidgetY.Value)
            : new Point(primary.Left + 40, primary.Top + 40);
        return ClampFreePosition(requested, widgetSize, primary);
    }

    internal void SetFreeWidgetLocation(Point requested, Size widgetSize)
    {
        var point = ClampFreePosition(requested, widgetSize, PrimaryArea);
        WidgetX = point.X;
        WidgetY = point.Y;
    }

    static Point ClampFreePosition(Point requested, Size widgetSize, Rectangle primary)
    {
        var areas = Screen.AllScreens.Select(s => s.WorkingArea).ToArray();
        return SurfacePlacement.FreeWidget(areas.Length > 0 ? areas : [primary], widgetSize, requested);
    }
}
