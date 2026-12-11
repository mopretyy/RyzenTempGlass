using System.Drawing;

namespace RyzenTempGlass;

// Pure screen-coordinate geometry, including monitors with a negative origin.
internal static class SurfacePlacement
{
    internal static Point Corner(Rectangle area, Size size, string corner) => new(
        corner.EndsWith("right") ? area.Right - size.Width : area.Left,
        corner.StartsWith("bottom") ? area.Bottom - size.Height : area.Top);

    internal static Point? Menu(Rectangle area, Size size, Rectangle widget)
    {
        const int gap = 12;
        // Top-right first; if occupied, try just below/left of the widget before
        // the other corners. Candidate boundaries cover every axis-aligned gap.
        int[] xs = [area.Right - size.Width - gap, widget.Left - size.Width - gap, widget.Right + gap, area.Left + gap];
        int[] ys = [area.Top + gap, widget.Bottom + gap, widget.Top - size.Height - gap, area.Bottom - size.Height - gap];
        var exclusion = widget;
        if (!exclusion.IsEmpty) exclusion.Inflate(gap, gap);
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
