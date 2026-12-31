using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace RyzenTempGlass;

internal static class WidgetCursors
{
    const int CursorSize = 32;
    static readonly Lazy<Cursor> GrabLazy = new(() => Create(grabbing: false), LazyThreadSafetyMode.ExecutionAndPublication);
    static readonly Lazy<Cursor> GrabbingLazy = new(() => Create(grabbing: true), LazyThreadSafetyMode.ExecutionAndPublication);

    internal static Cursor Grab => GrabLazy.Value;
    internal static Cursor Grabbing => GrabbingLazy.Value;

    internal static Cursor Create(bool grabbing)
    {
        try
        {
            using var bitmap = Render(grabbing);
            using var stream = BuildCursorStream(bitmap, grabbing ? new Point(16, 16) : new Point(15, 14));
            return new Cursor(stream);
        }
        catch
        {
            return Cursors.Hand;
        }
    }

    internal static Bitmap Render(bool grabbing)
    {
        var bitmap = new Bitmap(CursorSize, CursorSize, PixelFormat.Format32bppArgb);
        try
        {
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);
            DrawSilhouette(g, grabbing, Color.Black, 2.4f);
            DrawSilhouette(g, grabbing, Color.White, 0f);
            if (grabbing) DrawCreases(g);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    static void DrawSilhouette(Graphics g, bool grabbing, Color color, float expand)
    {
        using var brush = new SolidBrush(color);
        using var outline = expand > 0 ? new Pen(color, expand) { LineJoin = LineJoin.Round } : null;

        void Fill(GraphicsPath path)
        {
            g.FillPath(brush, path);
            if (outline != null) g.DrawPath(outline, path);
        }

        void Capsule(PointF a, PointF b, float width)
        {
            using var pen = new Pen(color, width + expand) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawLine(pen, a, b);
        }

        if (grabbing)
        {
            using var fist = RoundedRect(new RectangleF(8.6f, 9.0f, 15.8f, 18.0f), 6.0f);
            Fill(fist);
            Capsule(new PointF(11.8f, 10.4f), new PointF(11.8f, 13.2f), 3.0f);
            Capsule(new PointF(15.0f, 10.0f), new PointF(15.0f, 13.2f), 3.0f);
            Capsule(new PointF(18.2f, 10.0f), new PointF(18.2f, 13.2f), 3.0f);
            Capsule(new PointF(21.4f, 10.4f), new PointF(21.4f, 13.2f), 3.0f);
            Capsule(new PointF(8.4f, 19.2f), new PointF(17.2f, 18.4f), 4.2f);
        }
        else
        {
            using var palm = RoundedRect(new RectangleF(8.8f, 12.0f, 15.4f, 16.0f), 5.2f);
            Fill(palm);
            Capsule(new PointF(10.9f, 6.4f), new PointF(10.9f, 16.5f), 3.2f);
            Capsule(new PointF(14.6f, 4.4f), new PointF(14.6f, 16.5f), 3.2f);
            Capsule(new PointF(18.3f, 5.0f), new PointF(18.3f, 16.5f), 3.2f);
            Capsule(new PointF(22.0f, 7.4f), new PointF(22.0f, 16.5f), 3.0f);
            Capsule(new PointF(7.4f, 14.4f), new PointF(10.8f, 19.8f), 4.2f);
        }
    }

    static void DrawCreases(Graphics g)
    {
        using var pen = new Pen(Color.Black, 1.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, 13.35f, 9.6f, 13.35f, 12.8f);
        g.DrawLine(pen, 16.55f, 9.4f, 16.55f, 12.8f);
        g.DrawLine(pen, 19.75f, 9.6f, 19.75f, 12.8f);
        using var thumb = new GraphicsPath();
        thumb.AddBezier(8.2f, 18.6f, 11.5f, 18.0f, 14.5f, 17.6f, 17.8f, 17.2f);
        g.DrawPath(pen, thumb);
    }

    static GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.Left, r.Top, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Top, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static MemoryStream BuildCursorStream(Bitmap bitmap, Point hotspot)
    {
        int width = bitmap.Width, height = bitmap.Height;
        var pixels = new byte[width * height * 4];
        var data = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            for (int y = 0; y < height; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, pixels, (height - 1 - y) * width * 4, width * 4);
        }
        finally { bitmap.UnlockBits(data); }

        int maskStride = ((width + 31) / 32) * 4;
        var mask = new byte[maskStride * height];
        for (int y = 0; y < height; y++)
        {
            int row = y * width * 4;
            for (int x = 0; x < width; x++)
                if (pixels[row + x * 4 + 3] < 128)
                    mask[y * maskStride + (x >> 3)] |= (byte)(0x80 >> (x & 7));
        }

        int imageSize = 40 + pixels.Length + mask.Length;
        var stream = new MemoryStream(22 + imageSize);
        using (var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write((ushort)0);
            writer.Write((ushort)2);
            writer.Write((ushort)1);
            writer.Write((byte)width);
            writer.Write((byte)height);
            writer.Write((byte)0);
            writer.Write((byte)0);
            writer.Write((ushort)hotspot.X);
            writer.Write((ushort)hotspot.Y);
            writer.Write((uint)imageSize);
            writer.Write(22u);
            writer.Write(40u);
            writer.Write(width);
            writer.Write(height * 2);
            writer.Write((ushort)1);
            writer.Write((ushort)32);
            writer.Write(0u);
            writer.Write((uint)(pixels.Length + mask.Length));
            writer.Write(0u);
            writer.Write(0u);
            writer.Write(0u);
            writer.Write(0u);
            writer.Write(pixels);
            writer.Write(mask);
        }
        stream.Position = 0;
        return stream;
    }
}
