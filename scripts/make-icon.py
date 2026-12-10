"""Rebuild the neutral v4 RC2 power tile: uv run --with pillow python scripts/make-icon.py.

The widget uses four modes; its app mark is a single quiet power control, not a
neon CPU illustration. The small sizes are drawn separately to stay legible in the tray.
"""
from pathlib import Path
from PIL import Image, ImageDraw

def tile(size):
    scale = 4
    image = Image.new("RGBA", (size * scale, size * scale))
    draw = ImageDraw.Draw(image)
    def rect(bounds, radius, fill, outline=None, width=1):
        draw.rounded_rectangle(tuple(round(v * size * scale) for v in bounds),
                               radius=round(radius * size * scale), fill=fill,
                               outline=outline, width=max(1, round(width * scale)))
    rect((.025, .025, .975, .975), .23, "#27262d", "#6c6b73", max(.5, size / 256))
    # Soft silver top light, restrained graphite base; no wallpaper-dependent colour.
    rect((.07, .06, .93, .94), .20, "#302f37")
    if size >= 32:
        draw.arc(tuple(round(v * size * scale) for v in (.08, .06, .92, .92)),
                 205, 325, fill="#74737c", width=max(2, round(size * scale / 160)))
    stroke = max(1.6, size * .068)
    bounds = tuple(round(v * size * scale) for v in (.26, .27, .74, .75))
    draw.arc(bounds, -48, 228, fill="#efeff4", width=round(stroke * scale))
    x, y1, y2 = .5 * size * scale, .225 * size * scale, .49 * size * scale
    draw.line((x, y1, x, y2), fill="#efeff4", width=round(stroke * scale))
    r = stroke * scale / 2
    for y in (y1, y2):
        draw.ellipse((x-r, y-r, x+r, y+r), fill="#efeff4")
    return image.resize((size, size), Image.Resampling.LANCZOS)

sizes = [16, 20, 24, 32, 48, 64, 128, 256]
images = [tile(size) for size in sizes]
images[-1].save(Path(__file__).resolve().parent.parent / "CPU.ico", format="ICO",
                sizes=[(size, size) for size in sizes], append_images=images[:-1])
