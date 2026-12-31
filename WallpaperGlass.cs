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
    static string _signature = "", _renderKey = "", _reveraCropKey = "";
    static byte[]? _reveraSmooth;
    static int _reveraLw, _reveraLh, _reveraCwFull, _reveraChFull, _reveraMargin;
    static double _reveraMean, _reveraStd;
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
                _render?.Dispose(); _render = null; _reveraSmooth = null; _reveraCropKey = "";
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
        bool smartTransparency, Color tint, bool wallpaperColor, int manualOpacity = 62,
        float reveraPillPos = -1f, float reveraPillSquash = 0f)
    {
        Refresh();
        lock (Gate)
        {
            bool revera = style == "revera-glass";
            string key = revera
                ? $"{_generation}:{screenBounds}:{radius}:{style}:{smartTransparency}:{manualOpacity}:{reveraPillPos:F3}:{reveraPillSquash:F3}"
                : $"{_generation}:{screenBounds}:{radius}:{style}:{smartTransparency}:{tint.ToArgb()}:{wallpaperColor}:{manualOpacity}";
            if (_render != null && key == _renderKey) return (Bitmap)_render.Clone();
            int w = screenBounds.Width, h = screenBounds.Height;
            float scale = h / 60f;
            var output = new byte[w * h * 4];
            if (revera)
            {
                double manualDensity = Math.Clamp(manualOpacity / 100.0, .1, .9);
                RenderReveraLiquidGlass(screenBounds, output, w, h, radius, scale,
                    smartTransparency, manualDensity, reveraPillPos, reveraPillSquash);
            }
            else
            {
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

    // Analytical rounded-rect SDF gradient (Revera / Kyant0 backdrop RoundedRectGradSDF).
    static (double gx, double gy) GradSdRoundedRect(double cx, double cy, double hw, double hh, double r)
    {
        double kx = Math.Abs(cx) - (hw - r);
        double ky = Math.Abs(cy) - (hh - r);
        double sx = cx < 0 ? -1.0 : (cx > 0 ? 1.0 : 0.0);
        double sy = cy < 0 ? -1.0 : (cy > 0 ? 1.0 : 0.0);
        if (kx > 0 || ky > 0)
        {
            double vx = Math.Max(kx, 0), vy = Math.Max(ky, 0);
            double invLen = 1.0 / Math.Sqrt(Math.Max(vx * vx + vy * vy, 1e-12));
            return (sx * vx * invLen, sy * vy * invLen);
        }
        double gradX = ky <= kx ? 1.0 : 0.0;
        return (sx * gradX, sy * (1.0 - gradX));
    }

    /// <summary>
    /// Revera ImmersiveTheme.accentFromPalette port: picks the most chromatic wallpaper
    /// swatch, boosts HSL saturation x1.4 into [0.62, 0.92] and lightness into [0.58, 0.70].
    /// Falls back to Revera's signature coral-pink #FF4F7B on neutral/grey wallpapers.
    /// </summary>
    internal static Color ReveraAccent()
    {
        Refresh();
        Color[] swatches;
        lock (Gate) swatches = _palette.Select(ColorTranslator.FromHtml).ToArray();
        Color? best = null;
        double bestChroma = 0.06;
        foreach (var c in swatches)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double chroma = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            if (chroma >= bestChroma) { bestChroma = chroma; best = c; }
        }
        if (best is not Color chosen) return Color.FromArgb(255, 79, 123);
        double rr = chosen.R / 255.0, gg = chosen.G / 255.0, bb = chosen.B / 255.0;
        double max = Math.Max(rr, Math.Max(gg, bb)), min = Math.Min(rr, Math.Min(gg, bb));
        double l = (max + min) * 0.5;
        double d = max - min;
        double h = 0, s = d == 0 ? 0 : d / (1 - Math.Abs(2 * l - 1));
        if (d > 0)
        {
            if (max == rr) h = ((gg - bb) / d + (gg < bb ? 6 : 0)) / 6.0;
            else if (max == gg) h = ((bb - rr) / d + 2) / 6.0;
            else h = ((rr - gg) / d + 4) / 6.0;
        }
        s = Math.Clamp(s * 1.4, 0.62, 0.92);
        l = Math.Clamp(l, 0.58, 0.70);
        static double HueToRgb(double p, double q, double t)
        {
            if (t < 0) t += 1; if (t > 1) t -= 1;
            if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
            if (t < 0.5) return q;
            if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
            return p;
        }
        double qv = l < 0.5 ? l * (1 + s) : l + s - l * s;
        double pv = 2 * l - qv;
        return Color.FromArgb(255,
            (int)Math.Round(HueToRgb(pv, qv, h + 1.0 / 3.0) * 255),
            (int)Math.Round(HueToRgb(pv, qv, h) * 255),
            (int)Math.Round(HueToRgb(pv, qv, h - 1.0 / 3.0) * 255));
    }

    static byte[] KawasePass(byte[] src, int w, int h, double d)
    {
        var dst = new byte[src.Length];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                double px = x + 0.5, py = y + 0.5;
                int idx = (y * w + x) * 4;
                for (int c = 0; c < 3; c++)
                {
                    double v = Sample(src, w, h, px, py, c) * 0.28
                             + (Sample(src, w, h, px - d, py - d, c) + Sample(src, w, h, px + d, py - d, c)
                              + Sample(src, w, h, px - d, py + d, c) + Sample(src, w, h, px + d, py + d, c)) * 0.18;
                    dst[idx + c] = (byte)Math.Clamp(v, 0, 255);
                }
                dst[idx + 3] = 255;
            }
        }
        return dst;
    }

    static readonly (double ox, double oy)[] Msaa4 =
    [
        (-0.375, -0.125), (0.125, -0.375), (-0.125, 0.375), (0.375, 0.125)
    ];

    static double PillSd(double cx, double cy, double rx, double ry, double r)
    {
        double qx = Math.Abs(cx) - (rx - r), qy = Math.Abs(cy) - (ry - r);
        return Math.Sqrt(Math.Pow(Math.Max(qx, 0), 2) + Math.Pow(Math.Max(qy, 0), 2))
             + Math.Min(Math.Max(qx, qy), 0) - r;
    }

    static void EnsureReveraCrop(Rectangle screenBounds, int w, int h, float scale)
    {
        string cropKey = $"{_generation}:{screenBounds}";
        if (_reveraSmooth != null && cropKey == _reveraCropKey) return;
        // Full 1.0x native resolution (cached!) -> zero pixelation/blockiness in curved refraction.
        int marginFull = (int)Math.Ceiling(42 * scale);
        int cwFull = w + 2 * marginFull, chFull = h + 2 * marginFull;
        using var fullCrop = new Bitmap(cwFull, chFull, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(fullCrop))
        {
            g.Clear(Color.FromArgb(24, 24, 30));
            if (_desktop != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(_desktop, new Rectangle(0, 0, cwFull, chFull),
                    (screenBounds.X - marginFull - _virtual.X) * _desktop.Width / (float)_virtual.Width,
                    (screenBounds.Y - marginFull - _virtual.Y) * _desktop.Height / (float)_virtual.Height,
                    cwFull * _desktop.Width / (float)_virtual.Width, chFull * _desktop.Height / (float)_virtual.Height, GraphicsUnit.Pixel);
            }
        }
        var p0 = ReadPixels(fullCrop);
        double mean = 0, sq = 0; int cnt = 0;
        for (int y = marginFull; y < marginFull + h; y += 2)
            for (int x = marginFull; x < marginFull + w; x += 2)
            {
                int i = (y * cwFull + x) * 4;
                double v = (0.299 * p0[i + 2] + 0.587 * p0[i + 1] + 0.114 * p0[i]) / 255.0;
                mean += v; sq += v * v; cnt++;
            }
        mean /= Math.Max(1, cnt);
        double std = Math.Sqrt(Math.Max(0, sq / Math.Max(1, cnt) - mean * mean));

        // 3 silky full-res Kawase passes (cached once per position) -> zero stair-step artifacts.
        var p1 = KawasePass(p0, cwFull, chFull, 1.0 * scale);
        var p2 = KawasePass(p1, cwFull, chFull, 1.8 * scale);
        _reveraSmooth = KawasePass(p2, cwFull, chFull, 2.5 * scale);
        _reveraLw = cwFull; _reveraLh = chFull;
        _reveraCwFull = cwFull; _reveraChFull = chFull;
        _reveraMargin = marginFull;
        _reveraMean = mean; _reveraStd = std;
        _reveraCropKey = cropKey;
    }

    /// <summary>
    /// Reusable Revera Liquid Glass surface renderer (used by the Tray Popup Menu over live screen).
    /// Produces a PArgb bitmap of size (w + 2*shadowPad) x (h + 2*shadowPad) with soft drop shadow,
    /// full-res Kawase blur, smooth circleMap edge refraction, 4x rotated-grid MSAA corners & 45-deg gleam.
    /// </summary>
    internal static Bitmap RenderGlassPanel(Bitmap screenCrop, int cropOffsetX, int cropOffsetY,
        int w, int h, float radius, float scale, int shadowPad, double tintAlpha = 0.54)
    {
        int sw = screenCrop.Width, sh = screenCrop.Height;
        var p0 = ReadPixels(screenCrop);
        var p1 = KawasePass(p0, sw, sh, 1.4 * scale);
        var p2 = KawasePass(p1, sw, sh, 2.8 * scale);
        var smoothPx = KawasePass(p2, sw, sh, 4.4 * scale);

        int outW = w + shadowPad * 2, outH = h + shadowPad * 2;
        var output = new byte[outW * outH * 4];
        double halfW = w * 0.5, halfH = h * 0.5;
        double minHalf = Math.Min(halfW, halfH);
        double gradRadius = Math.Min(radius * 1.4, minHalf);
        double refrH = Math.Min(minHalf * 0.35, 16.0 * scale);
        double invRefrH = 1.0 / Math.Max(refrH, 1e-6);
        double refrAmt = -11.0 * scale;
        double invArea = 1.0 / Math.Max(halfW * halfH, 1e-6);
        double maxDisp = 1.8 * scale;
        const double cos45 = 0.7071067811865476;
        double shadowSigma = Math.Max(4.0, shadowPad * 0.42);
        double shadowOffY = 3.5 * scale;

        for (int oy = 0; oy < outH; oy++)
        {
            for (int ox = 0; ox < outW; ox++)
            {
                double px = ox - shadowPad + 0.5, py = oy - shadowPad + 0.5;
                double cx = px - halfW, cy = py - halfH;
                double sd = Distance(px, py, w, h, radius);

                // Soft outside ambient drop shadow
                double shSd = Distance(px, py - shadowOffY, w, h, radius);
                double shAlpha = shSd > -1.0 ? Math.Exp(-Math.Pow(Math.Max(0.0, shSd) / shadowSigma, 1.8)) * 0.36 : 0.0;

                if (sd > 1.5)
                {
                    if (shAlpha > 0.002)
                    {
                        int zi = (oy * outW + ox) * 4;
                        output[zi + 3] = (byte)(shAlpha * 255.0);
                    }
                    continue;
                }

                // 4x MSAA for razor-smooth rounded corners & 45-deg specular rim
                double alpha = 0, rimAdd = 0;
                if (Math.Abs(sd) < 2.8 * scale)
                {
                    for (int m = 0; m < 4; m++)
                    {
                        double spx = px + Msaa4[m].ox, spy = py + Msaa4[m].oy;
                        double ssd = Distance(spx, spy, w, h, radius);
                        double sa = Math.Clamp(0.5 - ssd, 0.0, 1.0);
                        alpha += sa;
                        double sed = -ssd;
                        if (sa > 0 && sed >= -0.3 && sed <= 2.4 * scale)
                        {
                            var (sgx, sgy) = GradSdRoundedRect(spx - halfW, spy - halfH, halfW, halfH, gradRadius);
                            double sp = Math.Pow(Math.Clamp(Math.Abs(sgx * cos45 + sgy * cos45), 0.0, 1.0), 1.25);
                            double st = Math.Exp(-Math.Pow((sed - 0.55 * scale) / ((0.52 + 0.28 * sp) * scale), 2.0));
                            rimAdd += (0.07 + 0.58 * sp) * st * sa;
                        }
                    }
                    alpha *= 0.25;
                    rimAdd *= 0.25;
                }
                else
                {
                    alpha = sd < 0 ? 1.0 : 0.0;
                }

                double sx = px + cropOffsetX, sy = py + cropOffsetY;
                double dispX = 0, dispY = 0;
                if (alpha > 0 && -sd < refrH)
                {
                    var (rawGx, rawGy) = GradSdRoundedRect(cx, cy, halfW, halfH, gradRadius);
                    double u = Math.Clamp(1.0 + Math.Min(sd, 0.0) * invRefrH, 0.0, 1.0);
                    double dDisp = (1.0 - Math.Sqrt(Math.Max(0.0, 1.0 - u * u))) * refrAmt;
                    double rdx = dDisp * rawGx, rdy = dDisp * rawGy;
                    sx += rdx; sy += rdy;
                    double dispInt = (cx * cy) * invArea;
                    double rawDx = rdx * dispInt, rawDy = rdy * dispInt;
                    double rawLen = Math.Sqrt(rawDx * rawDx + rawDy * rawDy);
                    if (rawLen > 1e-4)
                    {
                        double cl = maxDisp * Math.Tanh(rawLen / (maxDisp * 1.1));
                        dispX = rawDx * (cl / rawLen);
                        dispY = rawDy * (cl / rawLen);
                    }
                }

                double red = Sample(smoothPx, sw, sh, sx + dispX, sy + dispY, 2);
                double green = Sample(smoothPx, sw, sh, sx, sy, 1);
                double blue = Sample(smoothPx, sw, sh, sx - dispX, sy - dispY, 0);

                double luma = 0.213 * red + 0.715 * green + 0.072 * blue;
                red = Math.Clamp(luma + (red - luma) * 1.45 - 3.0, 0.0, 255.0);
                green = Math.Clamp(luma + (green - luma) * 1.45 - 3.0, 0.0, 255.0);
                blue = Math.Clamp(luma + (blue - luma) * 1.45 - 1.5, 0.0, 255.0);

                double invT = 1.0 - tintAlpha;
                red = red * invT + 20.0 * tintAlpha;
                green = green * invT + 20.0 * tintAlpha;
                blue = blue * invT + 28.0 * tintAlpha;

                double nyPos = Math.Clamp(py / Math.Max(h, 1), 0.0, 1.0);
                double topSheen = Math.Pow(Math.Clamp(1.0 - nyPos * 2.8, 0.0, 1.0), 2.2) * 14.0;
                red = Math.Clamp(red + topSheen + 255.0 * rimAdd, 0.0, 255.0);
                green = Math.Clamp(green + topSheen + 255.0 * rimAdd, 0.0, 255.0);
                blue = Math.Clamp(blue + topSheen * 1.04 + 255.0 * rimAdd * 1.02, 0.0, 255.0);

                // Composite panel premultiplied over outer drop shadow
                double outA = alpha + shAlpha * (1.0 - alpha);
                int idx = (oy * outW + ox) * 4;
                output[idx] = (byte)(blue * alpha);
                output[idx + 1] = (byte)(green * alpha);
                output[idx + 2] = (byte)(red * alpha);
                output[idx + 3] = (byte)(Math.Clamp(outA, 0.0, 1.0) * 255.0);
            }
        }

        var result = new Bitmap(outW, outH, PixelFormat.Format32bppPArgb);
        var bits = result.LockBits(new Rectangle(0, 0, outW, outH), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try { Marshal.Copy(output, 0, bits.Scan0, output.Length); }
        finally { result.UnlockBits(bits); }
        return result;
    }

    /// <summary>
    /// Flagship Revera / iOS 26 Liquid Glass pipeline:
    /// cached 1.0x native 3-pass Kawase backdrop (zero pixelation, fast 60fps animation frames),
    /// 4x rotated-grid MSAA on capsule & GlassSelectionPill rims (zero stair-stepping),
    /// smooth circleMap edge refraction + depthEffect, tanh-clamped jewel dispersion,
    /// optical GlassSelectionPill lens, Rec.709 vibrancy, crystal-obsidian body, and 45-deg gleam.
    /// </summary>
    static void RenderReveraLiquidGlass(Rectangle screenBounds, byte[] output,
        int w, int h, float radius, float scale,
        bool smartTransparency, double manualDensity, float pillPos, float pillSquash)
    {
        EnsureReveraCrop(screenBounds, w, h, scale);
        var smoothPx = _reveraSmooth!;
        int lw = _reveraLw, lh = _reveraLh, marginFull = _reveraMargin;

        double halfW = w * 0.5, halfH = h * 0.5;
        double minHalf = Math.Min(halfW, halfH);
        double gradRadius = Math.Min(radius * 1.5, minHalf);
        double refrH = Math.Min(minHalf * 0.70, 21.0 * scale);
        double invRefrH = 1.0 / Math.Max(refrH, 1e-6);
        double refrAmt = -refrH * 1.38;
        double invArea = 1.0 / Math.Max(halfW * halfH, 1e-6);
        double maxDisp = 2.5 * scale;
        double tintAlpha = smartTransparency
            ? Math.Clamp(0.18 + _reveraMean * 0.42 + _reveraStd * 0.20, 0.20, 0.54)
            : Math.Clamp((manualDensity - 0.08) * 0.72, 0.08, 0.64);
        const double cos45 = 0.7071067811865476;

        bool hasPill = pillPos >= -0.5f;
        double sq = Math.Clamp(pillSquash, -0.08, 0.16);
        double pillCx = (30.0 + 52.0 * pillPos) * scale;
        double pillCy = 30.0 * scale;
        double pillRx = 24.0 * scale * (1.0 + sq);
        double pillRy = 24.0 * scale * (1.0 - sq * 0.45);
        double pillRad = Math.Min(pillRx, pillRy);

        for (int y = 0; y < h; y++)
        {
            double nyPos = (y + 0.5) / h;
            for (int x = 0; x < w; x++)
            {
                double px = x + 0.5, py = y + 0.5;
                double cx = px - halfW, cy = py - halfH;
                double sd = Distance(px, py, w, h, radius);
                if (sd > 1.5)
                {
                    int z = (y * w + x) * 4;
                    output[z] = output[z + 1] = output[z + 2] = output[z + 3] = 0;
                    continue;
                }

                // 4x rotated-grid MSAA for razor-smooth capsule boundary & 45-degree specular rim.
                double alpha = 0, rimAdd = 0;
                if (sd > -3.0 * scale)
                {
                    for (int m = 0; m < 4; m++)
                    {
                        double spx = px + Msaa4[m].ox, spy = py + Msaa4[m].oy;
                        double ssd = Distance(spx, spy, w, h, radius);
                        double sa = Math.Clamp(0.5 - ssd, 0.0, 1.0);
                        alpha += sa;
                        double sed = -ssd;
                        if (sa > 0 && sed >= -0.3 && sed <= 2.6 * scale)
                        {
                            var (sgx, sgy) = GradSdRoundedRect(spx - halfW, spy - halfH, halfW, halfH, gradRadius);
                            double sp = Math.Pow(Math.Clamp(Math.Abs(sgx * cos45 + sgy * cos45), 0.0, 1.0), 1.25);
                            double swRim = (0.56 + 0.34 * sp) * scale;
                            double st = Math.Exp(-Math.Pow((sed - 0.58 * scale) / swRim, 2.0));
                            rimAdd += (0.05 + 0.70 * sp) * st * sa;
                        }
                    }
                    alpha *= 0.25;
                    rimAdd *= 0.25;
                }
                else
                {
                    alpha = 1.0;
                }

                if (alpha <= 0.002)
                {
                    int z = (y * w + x) * 4;
                    output[z] = output[z + 1] = output[z + 2] = output[z + 3] = 0;
                    continue;
                }

                double sx = px + marginFull, sy = py + marginFull;
                double dispX = 0, dispY = 0;
                (double rawGx, double rawGy) = GradSdRoundedRect(cx, cy, halfW, halfH, gradRadius);

                if (-sd < refrH)
                {
                    double sdC = Math.Min(sd, 0.0);
                    double u = Math.Clamp(1.0 + sdC * invRefrH, 0.0, 1.0);
                    double dDisp = (1.0 - Math.Sqrt(Math.Max(0.0, 1.0 - u * u))) * refrAmt;
                    double gx = rawGx, gy = rawGy;
                    double cLen2 = cx * cx + cy * cy;
                    if (cLen2 > 1e-6)
                    {
                        double invC = 1.0 / Math.Sqrt(cLen2);
                        double nx = gx + 0.72 * cx * invC;
                        double ny = gy + 0.72 * cy * invC;
                        double invN = 1.0 / Math.Sqrt(Math.Max(nx * nx + ny * ny, 1e-12));
                        gx = nx * invN; gy = ny * invN;
                    }
                    double rdx = dDisp * gx, rdy = dDisp * gy;
                    sx += rdx; sy += rdy;

                    double dispInt = (cx * cy) * invArea;
                    double rawDx = rdx * dispInt, rawDy = rdy * dispInt;
                    double rawLen = Math.Sqrt(rawDx * rawDx + rawDy * rawDy);
                    if (rawLen > 1e-4)
                    {
                        double clampedLen = maxDisp * Math.Tanh(rawLen / (maxDisp * 1.1));
                        dispX = rawDx * (clampedLen / rawLen);
                        dispY = rawDy * (clampedLen / rawLen);
                    }
                }

                // Local optical refraction + 4x MSAA boundary & specular rim for active GlassSelectionPill.
                double pillAlpha = 0, pillRimAdd = 0;
                if (hasPill)
                {
                    double pcx = px - pillCx, pcy = py - pillCy;
                    double pillSd = PillSd(pcx, pcy, pillRx, pillRy, pillRad);
                    if (pillSd < 1.5)
                    {
                        if (Math.Abs(pillSd) < 2.6 * scale)
                        {
                            for (int m = 0; m < 4; m++)
                            {
                                double spcx = pcx + Msaa4[m].ox, spcy = pcy + Msaa4[m].oy;
                                double spsd = PillSd(spcx, spcy, pillRx, pillRy, pillRad);
                                double spa = Math.Clamp(0.5 - spsd, 0.0, 1.0);
                                pillAlpha += spa;
                                double sped = -spsd;
                                if (spa > 0 && sped >= -0.3 && sped <= 2.4 * scale)
                                {
                                    var (pgx, pgy) = GradSdRoundedRect(spcx, spcy, pillRx, pillRy, pillRad);
                                    double psp = Math.Pow(Math.Clamp(Math.Abs(pgx * cos45 + pgy * cos45), 0.0, 1.0), 1.3);
                                    double pst = Math.Exp(-Math.Pow((sped - 0.54 * scale) / ((0.52 + 0.25 * psp) * scale), 2.0));
                                    pillRimAdd += (0.06 + 0.54 * psp) * pst * spa;
                                }
                            }
                            pillAlpha *= 0.25;
                            pillRimAdd *= 0.25;
                        }
                        else
                        {
                            pillAlpha = 1.0;
                        }

                        if (pillAlpha > 0)
                        {
                            double pRefrH = 9.0 * scale;
                            if (-pillSd < pRefrH)
                            {
                                var (pgx, pgy) = GradSdRoundedRect(pcx, pcy, pillRx, pillRy, pillRad);
                                double pu = Math.Clamp(1.0 + Math.Min(pillSd, 0.0) / pRefrH, 0.0, 1.0);
                                double pDisp = -4.5 * scale * (1.0 - Math.Sqrt(Math.Max(0.0, 1.0 - pu * pu))) * pillAlpha;
                                sx += pDisp * pgx;
                                sy += pDisp * pgy;
                            }
                        }
                    }
                }

                // Sample 1.0x full-res smooth Kawase buffer (zero low-res blockiness!).
                double red = Sample(smoothPx, lw, lh, sx + dispX, sy + dispY, 2);
                double green = Sample(smoothPx, lw, lh, sx, sy, 1);
                double blue = Sample(smoothPx, lw, lh, sx - dispX, sy - dispY, 0);

                // Revera Rec.709 vibrancy boost (sat 1.55).
                double luma = 0.213 * red + 0.715 * green + 0.072 * blue;
                red = Math.Clamp(luma + (red - luma) * 1.55 - 2.5, 0.0, 255.0);
                green = Math.Clamp(luma + (green - luma) * 1.55 - 2.5, 0.0, 255.0);
                blue = Math.Clamp(luma + (blue - luma) * 1.55 - 1.0, 0.0, 255.0);

                // Crystal-obsidian glass body (#151520).
                double invTint = 1.0 - tintAlpha;
                red = red * invTint + 21.0 * tintAlpha;
                green = green * invTint + 21.0 * tintAlpha;
                blue = blue * invTint + 32.0 * tintAlpha;

                // Subtle 3D glass dome top sheen + bottom internal bounce.
                double topSheen = Math.Pow(Math.Clamp(1.0 - nyPos * 2.5, 0.0, 1.0), 2.1) * 18.0;
                double botGlow = Math.Pow(Math.Clamp((nyPos - 0.70) / 0.30, 0.0, 1.0), 2.2) * 8.0;
                red = Math.Clamp(red + topSheen + botGlow, 0.0, 255.0);
                green = Math.Clamp(green + topSheen + botGlow, 0.0, 255.0);
                blue = Math.Clamp(blue + (topSheen + botGlow) * 1.05, 0.0, 255.0);

                // Optical GlassSelectionPill body + 4x-MSAA 45-degree specular rim.
                if (pillAlpha > 0)
                {
                    double pNy = Math.Clamp((py - (pillCy - pillRy)) / Math.Max(2.0 * pillRy, 1.0), 0.0, 1.0);
                    double pBody = (0.20 - 0.09 * pNy + 0.04 * Math.Pow(Math.Max(0, pNy - 0.65) / 0.35, 2.0)) * pillAlpha;
                    red = Math.Clamp(red * (1.0 - pBody * 0.35) + 255.0 * (pBody + pillRimAdd), 0.0, 255.0);
                    green = Math.Clamp(green * (1.0 - pBody * 0.35) + 255.0 * (pBody + pillRimAdd), 0.0, 255.0);
                    blue = Math.Clamp(blue * (1.0 - pBody * 0.35) + 255.0 * (pBody + pillRimAdd) * 1.03, 0.0, 255.0);
                }

                // Capsule 3D Fresnel thickness trough + 4x-MSAA 45-degree additive specular rim.
                double edgeDist = -sd;
                if (edgeDist >= 1.2 * scale && edgeDist <= 4.5 * scale)
                {
                    double trough = Math.Exp(-Math.Pow((edgeDist - 2.3 * scale) / (1.1 * scale), 2.0));
                    double dark = 1.0 - 0.14 * trough;
                    red *= dark; green *= dark; blue *= dark;
                }
                if (rimAdd > 0)
                {
                    double add = 255.0 * rimAdd;
                    red = Math.Clamp(red + add, 0.0, 255.0);
                    green = Math.Clamp(green + add, 0.0, 255.0);
                    blue = Math.Clamp(blue + add * 1.03, 0.0, 255.0);
                }

                int idx = (y * w + x) * 4;
                output[idx] = (byte)(blue * alpha);
                output[idx + 1] = (byte)(green * alpha);
                output[idx + 2] = (byte)(red * alpha);
                output[idx + 3] = (byte)(alpha * 255.0);
            }
        }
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
