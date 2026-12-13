using System.Drawing;

namespace RyzenTempGlass;

// Pure screen-coordinate geometry, including monitors with a negative origin.
internal static class SurfacePlacement
{
    const int Gap = 12;

    internal static Point Corner(Rectangle area, Size size, string corner) => new(
        corner.EndsWith("right") ? area.Right - size.Width : area.Left,
        corner.StartsWith("bottom") ? area.Bottom - size.Height : area.Top);

    internal static Point FreeWidget(IReadOnlyList<Rectangle> areas, Size size, Point requested)
    {
        // Choose the smallest correction across all monitors, not just the primary.
        // Do not clamp during a drag: the caller resolves the saved drop position.
        bool canFit = areas.Any(a => a.Width >= size.Width && a.Height >= size.Height);
        Point best = requested;
        double bestDistance = double.PositiveInfinity;
        foreach (var area in areas)
        {
            if (canFit && (area.Width < size.Width || area.Height < size.Height)) continue;
            var point = new Point(
                Math.Clamp(requested.X, area.Left, Math.Max(area.Left, area.Right - size.Width)),
                Math.Clamp(requested.Y, area.Top, Math.Max(area.Top, area.Bottom - size.Height)));
            double dx = (double)point.X - requested.X, dy = (double)point.Y - requested.Y;
            double distance = dx * dx + dy * dy;
            if (distance < bestDistance) { best = point; bestDistance = distance; }
        }
        return best;
    }

    internal static Rectangle? MenuBounds(Rectangle area, Size preferred, Rectangle widget)
    {
        if (preferred.Width <= 0 || preferred.Height <= 0) return null;
        if (Menu(area, preferred, widget) is Point original)
            return new Rectangle(original, preferred);

        // Shrink only when the normal size cannot be placed. Each rectangle is
        // a maximal free strip around the capsule; never shrink over the capsule.
        var available = area;
        available.Inflate(-Gap, -Gap);
        if (available.Width <= 0 || available.Height <= 0) return null;
        var exclusion = widget;
        if (!widget.IsEmpty) exclusion.Inflate(Gap, Gap);
        var blocked = Rectangle.Intersect(available, exclusion);
        Rectangle[] regions = widget.IsEmpty || blocked.Width <= 0 || blocked.Height <= 0
            ? [available]
            : [
                Rectangle.FromLTRB(available.Left, available.Top, blocked.Left, available.Bottom),
                Rectangle.FromLTRB(blocked.Right, available.Top, available.Right, available.Bottom),
                Rectangle.FromLTRB(available.Left, available.Top, available.Right, blocked.Top),
                Rectangle.FromLTRB(available.Left, blocked.Bottom, available.Right, available.Bottom)
              ];
        // A narrower strip can have more pixels but force scrolling on two axes.
        // Prefer the WebView's 280 CSS px minimum and room for at least one row.
        int minWidth = (int)Math.Ceiling(preferred.Width * (280.0 / 360));
        int minHeight = (int)Math.Ceiling(preferred.Height * (80.0 / 354));
        Rectangle? best = null;
        (bool Usable, long Pixels, int TopPriority, int Right) bestScore = default;
        foreach (var region in regions)
        {
            var size = new Size(Math.Min(preferred.Width, region.Width), Math.Min(preferred.Height, region.Height));
            if (size.Width <= 0 || size.Height <= 0) continue;
            var score = (size.Width >= minWidth && size.Height >= minHeight,
                (long)size.Width * size.Height, -region.Top, region.Right);
            if (best is not null && score.CompareTo(bestScore) <= 0) continue;
            best = new Rectangle(new Point(region.Right - size.Width, region.Top), size);
            bestScore = score;
        }
        return best;
    }

    internal static Point? Menu(Rectangle area, Size size, Rectangle widget)
    {
        // Top-right first; if occupied, try just below/left of the widget before
        // the other corners. Candidate boundaries cover every axis-aligned gap.
        int[] xs = [area.Right - size.Width - Gap, widget.Left - size.Width - Gap, widget.Right + Gap, area.Left + Gap];
        int[] ys = [area.Top + Gap, widget.Bottom + Gap, widget.Top - size.Height - Gap, area.Bottom - size.Height - Gap];
        var exclusion = widget;
        if (!exclusion.IsEmpty) exclusion.Inflate(Gap, Gap);
        foreach (int y in ys)
            foreach (int x in xs)
            {
                var candidate = new Rectangle(new Point(x, y), size);
                if (area.Contains(candidate) && (widget.IsEmpty || !candidate.IntersectsWith(exclusion)))
                    return candidate.Location;
            }
        return null;
    }
}
