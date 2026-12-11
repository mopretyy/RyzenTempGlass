using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace RyzenTempGlass;

/// <summary>
/// Wallpaper-only optics for the desktop child (not DWM/desktop-icon capture).
/// Call on the UI STA. File/layout polling is throttled; pixel work is cached.
/// RenderRegion returns an owned bitmap; Palette returns an independent array.
/// </summary>
internal static class WallpaperGlass
{
    static Bitmap? _desktop, _render;
    static Rectangle _virtual;
    static string _signature = "", _renderKey = "";
    static DateTime _nextPoll;
    static string[] _palette = ["#404040", "#606060", "#808080", "#A0A0A0"];
    static readonly object Gate = new();
    static int _generation;
    internal static int Generation { get { Refresh(); return _generation; } }

    internal static string[] Palette
    {
        get { Refresh(); lock (Gate) return (string[])_palette.Clone(); }
    }

    internal static double SmartDensity(double mean, double std) =>
        Math.Clamp(.08 + mean * 1.1 + std * 1.3, .1, .6);

    /// <summary>Cheap when called repeatedly; changes noticed within five seconds.</summary>
    internal static void Refresh(bool force = false)
    {
        lock (Gate)
        {
            if (!force && DateTime.UtcNow < _nextPoll) return;
            _nextPoll = DateTime.UtcNow.AddSeconds(5);
            try
            {
                var monitors = Screen.AllScreens.Select(s => s.Bounds).ToArray();
                var bounds = SystemInformation.VirtualScreen;
                var files = new List<(Rectangle Bounds, string Path)>();
                int position = 4; // DESKTOP_WALLPAPER_POSITION.FILL
                int background = 0;
                object? com = null;
                try
                {
                    com = Activator.CreateInstance(Type.GetTypeFromCLSID(
                        new Guid("C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"))!);
                    var wp = (IDesktopWallpaper)com!;
                    wp.GetPosition(out position);
                    wp.GetBackgroundColor(out background);
                    wp.GetMonitorDevicePathCount(out uint count);
                    for (uint i = 0; i < count; i++)
                    {
                        wp.GetMonitorDevicePathAt(i, out string id);
                        wp.GetMonitorRECT(id, out NativeRect r);
                        wp.GetWallpaper(id, out string file);
                        files.Add((Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom), file));
                    }
                }
                catch (COMException) { files.Clear(); }
                finally { if (com != null && Marshal.IsComObject(com)) Marshal.ReleaseComObject(com); }
                using var registry = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
                if (files.Count == 0)
                {
                    var name = new StringBuilder(32768);
                    SystemParametersInfo(0x0073, (uint)name.Capacity, name, 0);
                    string path = name.Length > 0 ? name.ToString() : registry?.GetValue("WallPaper") as string ?? "";
                    position = LayoutFromRegistry(registry?.GetValue("WallpaperStyle")?.ToString(),
                        registry?.GetValue("TileWallpaper")?.ToString());
                    files.AddRange(monitors.Select(m => (m, path)));
                }
                string signature = $"{bounds}|{position}|{background}|" + string.Join("|", files.Select(f =>
                    $"{f.Bounds}:{f.Path}:{(File.Exists(f.Path) ? File.GetLastWriteTimeUtc(f.Path).Ticks : 0)}"));
                if (_desktop != null && signature == _signature) return;
                // A capped atlas bounds memory on multi-4K desktops; drawing back into a
                // native-size local crop keeps geometry in physical screen coordinates.
                double scale = Math.Min(1, 3840.0 / Math.Max(1, bounds.Width));
                var atlas = new Bitmap(Math.Max(1, (int)Math.Ceiling(bounds.Width * scale)),
                    Math.Max(1, (int)Math.Ceiling(bounds.Height * scale)), PixelFormat.Format32bppArgb);
                using (var g = Graphics.FromImage(atlas))
                {
                    g.Clear(Color.FromArgb(background & 255, (background >> 8) & 255, (background >> 16) & 255));
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.ScaleTransform((float)scale, (float)scale);
                    g.TranslateTransform(-bounds.X, -bounds.Y);
                    var loaded = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
                    try
                    {
                        foreach (var f in files)
                        {
                            if (!File.Exists(f.Path)) continue;
                            if (!loaded.TryGetValue(f.Path, out var image))
                            {
                                // Decode into memory; never keep the user's wallpaper file locked.
                                using var stream = File.Open(f.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                                using var original = Image.FromStream(stream);
                                image = new Bitmap(original); loaded[f.Path] = image;
                            }
                            DrawWallpaper(g, image, position == 5 ? bounds : f.Bounds, position);
                            if (position == 5) break;
                        }
                    }
                    finally { foreach (var image in loaded.Values) image.Dispose(); }
                }
                var palette = ExtractPalette(atlas);
                _desktop?.Dispose(); _desktop = atlas; _virtual = bounds;
                _palette = palette; _signature = signature; _generation++;
                _render?.Dispose(); _render = null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException
                or ExternalException or InvalidOperationException)
            {
                // Keep the last valid image during a slideshow's transient file replacement.
            }
        }
    }

    internal static int LayoutFromRegistry(string? style, string? tile) =>
        tile == "1" ? 1 : style switch { "2" => 2, "6" => 3, "10" => 4, "22" => 5, _ => 0 };

    static void DrawWallpaper(Graphics g, Image image, Rectangle screen, int position)
    {
        var state = g.Save();
        g.SetClip(screen);
        if (position == 1)
        {
            using var tiles = new TextureBrush(image, WrapMode.Tile);
            tiles.TranslateTransform(screen.X, screen.Y);
            g.FillRectangle(tiles, screen);
        }
        else
        {
            float w = image.Width, h = image.Height;
            if (position is 3 or 4 or 5)
            {
                float scale = position == 3 ? Math.Min(screen.Width / w, screen.Height / h)
                    : Math.Max(screen.Width / w, screen.Height / h);
                w *= scale; h *= scale;
            }
            else if (position == 2) { w = screen.Width; h = screen.Height; }
            g.DrawImage(image, screen.X + (screen.Width - w) / 2, screen.Y + (screen.Height - h) / 2, w, h);
        }
        g.Restore(state);
    }

    // Four weighted k-means clusters, seeded from actual saturated wallpaper samples.
    // Greyscale and solid backgrounds remain honest greys/solids (no purple fallback).
    internal static string[] ExtractPalette(Bitmap image)
    {
        var samples = new List<Color>();
        for (int y = 0; y < image.Height; y += Math.Max(1, image.Height / 42))
            for (int x = 0; x < image.Width; x += Math.Max(1, image.Width / 64))
                samples.Add(image.GetPixel(x, y));
        var ranked = samples.OrderByDescending(c => c.GetSaturation() * Math.Sqrt(c.GetBrightness())).ToArray();
        var centers = Enumerable.Range(0, 4).Select(i =>
        {
            var c = ranked[Math.Min(ranked.Length - 1, i * ranked.Length / 6)];
            return new double[] { c.R, c.G, c.B };
        }).ToArray();
        for (int iteration = 0; iteration < 12; iteration++)
        {
            var sums = Enumerable.Range(0, 4).Select(_ => new double[4]).ToArray();
            foreach (var c in samples)
            {
                int closest = 0; double best = double.MaxValue;
                for (int k = 0; k < 4; k++)
                {
                    double d = Math.Pow(c.R - centers[k][0], 2) + Math.Pow(c.G - centers[k][1], 2) + Math.Pow(c.B - centers[k][2], 2);
                    if (d < best) { best = d; closest = k; }
                }
                double weight = .1 + c.GetSaturation() * 2;
                sums[closest][0] += c.R * weight; sums[closest][1] += c.G * weight;
                sums[closest][2] += c.B * weight; sums[closest][3] += weight;
            }
            for (int k = 0; k < 4; k++) if (sums[k][3] > 0)
                for (int c = 0; c < 3; c++) centers[k][c] = sums[k][c] / sums[k][3];
        }
        return centers.Select(c => $"#{(int)c[0]:X2}{(int)c[1]:X2}{(int)c[2]:X2}").ToArray();
    }

    /// <summary>
    /// Exact palette swatches stay selected. On wallpaper replacement, resolve the
    /// previous swatch to the nearest NEW wallpaper color rather than retaining its hex.
    /// A user-picked custom color bypasses palette matching.
    /// </summary>
    internal static Color ResolveTint(Color requested, bool wallpaperColor)
    {
        if (!wallpaperColor) return requested;
        Refresh();
        lock (Gate)
            return _palette.Select(ColorTranslator.FromHtml).MinBy(c =>
                Math.Pow(c.R - requested.R, 2) + Math.Pow(c.G - requested.G, 2) + Math.Pow(c.B - requested.B, 2));
    }

    /// <summary>
    /// Reconstruct a wallpaper region, Gaussian blur, rounded SDF edge displacement,
    /// then four independent circular lenses. No desktop icons/windows are sampled.
    /// Repeated identical calls clone the cache, without decoding/filtering pixels.
    /// </summary>
    internal static Bitmap RenderRegion(Rectangle screenBounds, float radius, string style,
        bool smartTransparency, Color tint, bool wallpaperColor, int manualOpacity = 62)
    {
        Refresh();
        lock (Gate)
        {
            string key = $"{_generation}:{screenBounds}:{radius}:{style}:{smartTransparency}:{tint.ToArgb()}:{wallpaperColor}:{manualOpacity}";
            if (_render != null && key == _renderKey) return (Bitmap)_render.Clone();
            int w = screenBounds.Width, h = screenBounds.Height;
            float scale = h / 60f;
            float sigma = (style == "windows11" ? 22 : style == "frost" ? 9 : 3.5f) * scale;
            int margin = (int)Math.Ceiling(22 * scale + 3 * sigma + 6);
            int cw = w + 2 * margin, ch = h + 2 * margin;
            using var crop = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(crop))
            {
                g.Clear(Color.FromArgb(28, 28, 28));
                if (_desktop != null)
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(_desktop, new Rectangle(0, 0, cw, ch),
                        (screenBounds.X - margin - _virtual.X) * _desktop.Width / (float)_virtual.Width,
                        (screenBounds.Y - margin - _virtual.Y) * _desktop.Height / (float)_virtual.Height,
                        cw * _desktop.Width / (float)_virtual.Width, ch * _desktop.Height / (float)_virtual.Height, GraphicsUnit.Pixel);
                }
            }
            var raw = ReadPixels(crop);
            double mean = 0, square = 0;
            for (int y = margin; y < margin + h; y++)
                for (int x = margin; x < margin + w; x++)
                {
                    int i = (y * cw + x) * 4;
                    double v = (.299 * raw[i + 2] + .587 * raw[i + 1] + .114 * raw[i]) / 255;
                    mean += v; square += v * v;
                }
            mean /= w * h;
            double std = Math.Sqrt(Math.Max(0, square / (w * h) - mean * mean));
            double manualDensity = Math.Clamp(manualOpacity / 100.0, .1, .9);
            double density = smartTransparency ? SmartDensity(mean, std) : manualDensity;
            tint = ResolveTint(tint, wallpaperColor);
            var blurred = Gaussian(raw, cw, ch, sigma);
            var output = new byte[w * h * 4];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                float px = x + .5f, py = y + .5f;
                double d = Distance(px, py, w, h, radius);
                double alpha = Math.Clamp(.5 - d, 0, 1);
                double gx = Distance(px + .5f, py, w, h, radius) - Distance(px - .5f, py, w, h, radius);
                double gy = Distance(px, py + .5f, w, h, radius) - Distance(px, py - .5f, w, h, radius);
                double n = Math.Sqrt(gx * gx + gy * gy) + 1e-6;
                double offset = 6 * scale * Math.Pow(Math.Clamp(1 + d / (16 * scale), 0, 1), 2.2);
                double sx = px + margin + gx / n * offset, sy = py + margin + gy / n * offset;
                double circleAlpha = 0;
                for (int b = 0; b < 4; b++)
                {
                    double dx = px - (30 + 52 * b) * scale, dy = py - 30 * scale;
                    double length = Math.Sqrt(dx * dx + dy * dy), dc = length - 22 * scale;
                    circleAlpha = Math.Max(circleAlpha, Math.Clamp(.5 - dc, 0, 1));
                    if (dc >= 0) continue;
                    double off = 6 * scale * Math.Pow(Math.Clamp(1 + dc / (22 * scale * .85), 0, 1), 2);
                    sx += dx / (length + 1e-6) * off; sy += dy / (length + 1e-6) * off;
                }
                if (style == "windows11") { sx = px + margin; sy = py + margin; }
                if (style == "buttons") alpha = circleAlpha;
                if (style is "black" or "black-tint") alpha *= manualDensity;
                double blue = Sample(blurred, cw, ch, sx, sy, 0),
                    green = Sample(blurred, cw, ch, sx, sy, 1),
                    red = Sample(blurred, cw, ch, sx, sy, 2);
                double grey = .114 * blue + .587 * green + .299 * red;
                for (int c = 0; c < 3; c++)
                {
                    double value = c == 0 ? blue : c == 1 ? green : red;
                    double v = (grey + (value - grey) * 1.3) * 1.06;
                    double color = c == 0 ? tint.B : c == 1 ? tint.G : tint.R;
                    if (style == "windows11")
                    {
                        // Approved Acrylic-like capsule: blurred wallpaper, no lens/refraction.
                        // Neutral 30% tint and strongly reduced saturation, independent of glass controls.
                        double neutral = c == 0 ? 41 : c == 1 ? 35 : 36;
                        v = (grey + (value - grey) * .18) * .70 + neutral * .30;
                    }
                    else if (style == "black") v = 12;
                    else if (style == "black-tint") v = 6 + color * .45;
                    else if (style == "clear-glass")
                    {
                        // The approved clear lens has only a ~2% white veil at
                        // default manual opacity, not a dark capsule material.
                        double veil = density * .032;
                        v = v * (1 - veil) + 255 * veil;
                    }
                    else
                    {
                        // Dark neutral density plus a restrained, actual wallpaper tint.
                        double mix = style == "frost" ? .25 + .65 * density : density;
                        v = v * (1 - mix) + color * .30 * mix;
                    }
                    output[(y * w + x) * 4 + c] = (byte)(Math.Clamp(v, 0, 255) * alpha);
                }
                output[(y * w + x) * 4 + 3] = (byte)(alpha * 255);
            }
            var result = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
            var bits = result.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try { Marshal.Copy(output, 0, bits.Scan0, output.Length); }
            finally { result.UnlockBits(bits); }
            _render?.Dispose(); _render = result; _renderKey = key;
            return (Bitmap)result.Clone();
        }
    }

    static double Distance(double x, double y, double w, double h, double r)
    {
        double qx = Math.Abs(x - w / 2) - (w / 2 - r), qy = Math.Abs(y - h / 2) - (h / 2 - r);
        return Math.Sqrt(Math.Pow(Math.Max(qx, 0), 2) + Math.Pow(Math.Max(qy, 0), 2)) + Math.Min(Math.Max(qx, qy), 0) - r;
    }

    static byte[] ReadPixels(Bitmap bitmap)
    {
        var bytes = new byte[bitmap.Width * bitmap.Height * 4];
        var data = bitmap.LockBits(new Rectangle(Point.Empty, bitmap.Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try { Marshal.Copy(data.Scan0, bytes, 0, bytes.Length); }
        finally { bitmap.UnlockBits(data); }
        return bytes;
    }

    static byte[] Gaussian(byte[] input, int w, int h, float sigma)
    {
        int r = (int)Math.Ceiling(sigma * 3);
        var kernel = Enumerable.Range(-r, 2 * r + 1).Select(x => Math.Exp(-x * x / (2 * sigma * sigma))).ToArray();
        double total = kernel.Sum();
        for (int i = 0; i < kernel.Length; i++) kernel[i] /= total;
        var temp = new float[input.Length]; var result = new byte[input.Length];
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int c = 0; c < 3; c++)
        {
            double value = 0;
            for (int k = -r; k <= r; k++) value += input[(y * w + Math.Clamp(x + k, 0, w - 1)) * 4 + c] * kernel[k + r];
            temp[(y * w + x) * 4 + c] = (float)value;
        }
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) for (int c = 0; c < 3; c++)
        {
            double value = 0;
            for (int k = -r; k <= r; k++) value += temp[(Math.Clamp(y + k, 0, h - 1) * w + x) * 4 + c] * kernel[k + r];
            result[(y * w + x) * 4 + c] = (byte)Math.Clamp(value, 0, 255);
        }
        return result;
    }

    static double Sample(byte[] data, int w, int h, double x, double y, int channel)
    {
        x = Math.Clamp(x - .5, 0, w - 1); y = Math.Clamp(y - .5, 0, h - 1);
        int x0 = (int)x, y0 = (int)y, x1 = Math.Min(x0 + 1, w - 1), y1 = Math.Min(y0 + 1, h - 1);
        double fx = x - x0, fy = y - y0;
        return (data[(y0 * w + x0) * 4 + channel] * (1 - fx) + data[(y0 * w + x1) * 4 + channel] * fx) * (1 - fy)
            + (data[(y1 * w + x0) * 4 + channel] * (1 - fx) + data[(y1 * w + x1) * 4 + channel] * fx) * fy;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool SystemParametersInfo(uint action, uint param, StringBuilder value, uint flags);
    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDesktopWallpaper
    {
        void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
        void GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] out string wallpaper);
        void GetMonitorDevicePathAt(uint index, [MarshalAs(UnmanagedType.LPWStr)] out string monitor);
        void GetMonitorDevicePathCount(out uint count);
        void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitor, out NativeRect rect);
        void SetBackgroundColor(int color);
        void GetBackgroundColor(out int color);
        void SetPosition(int position);
        void GetPosition(out int position);
    }
}
