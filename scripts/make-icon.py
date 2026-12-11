"""Авторская иконка C: процессор и два регулятора, утверждено владельцем.

uv run --with pillow python scripts/make-icon.py
Не содержит чужих шрифтов или иконок. Каждый размер рисуется отдельно;
16/20/24/32 — прозрачный светлый глиф для трея, крупные — графитовая плитка.
Геометрия взята из утверждённого rc3/design/render.py, app_icon('C', ...).
"""
from pathlib import Path
from PIL import Image, ImageDraw

SIZES = [16, 20, 24, 32, 48, 64, 128, 256]


def tile(size):
    k = 4
    tray = size <= 32
    im = Image.new("RGBA", (size*k, size*k))
    d = ImageDraw.Draw(im)

    def box(b):
        return tuple(round(v*size*k) for v in b)

    def rr(b, c, r=.05, w=None):
        d.rounded_rectangle(box(b), radius=r*size*k,
                            fill=c if w is None else None,
                            outline=c if w else None,
                            width=max(1, round((w or 0)*size*k)))

    def line(points, c, w):
        d.line([(p*size*k, q*size*k) for p, q in points],
               fill=c, width=max(1, round(w*size*k)), joint="curve")

    if not tray:
        for py in range(size*k):
            t = py/(size*k)
            d.line((0, py, size*k, py),
                   fill=(int(65-34*t), int(62-32*t), int(77-40*t), 255))
        mask = Image.new("L", im.size)
        ImageDraw.Draw(mask).rounded_rectangle(
            (0, 0, size*k-1, size*k-1), radius=size*k*.22, fill=255)
        im.putalpha(mask)
        rr((.012, .012, .988, .988), "#6b6579", .22, .009)
    fg = "#eeeaf5"
    rr((.22, .23, .77, .77), fg, .075, .055 if tray else .035)
    pins = [.37, .61] if size <= 24 else [.35, .5, .65]
    for p in pins:
        for a, b in [((p, .12), (p, .23)), ((p, .77), (p, .89)),
                     ((.11, p), (.22, p)), ((.77, p), (.88, p))]:
            line([a, b], fg, .065 if tray else .035)
    for p, h in [(.38, .42), (.61, .58)]:
        line([(p, .33), (p, .69)], fg, .046)
        rr((p-.09, h-.05, p+.09, h+.05), fg, .03)
    return im.resize((size, size), Image.Resampling.LANCZOS)


if __name__ == "__main__":
    images = [tile(size) for size in SIZES]
    images[-1].save(Path(__file__).resolve().parent.parent / "CPU.ico",
                    format="ICO", sizes=[(s, s) for s in SIZES],
                    append_images=images[:-1])
