"""Иконка Ryzen Temp из исходника `assets/app-icon.png`.

uv run --with pillow python scripts/make-icon.py

Исходник — картинка владельца: оранжево-красный круг с белым знаком.
Скрипт убирает полупрозрачный шум по краям, центрирует круг и собирает
multi-resolution `CPU.ico` (16–256), чтобы Windows брала нативные размеры
для трея, окна и проводника.
"""
from pathlib import Path

from PIL import Image, ImageFilter

ROOT = Path(__file__).resolve().parent.parent
SOURCE = ROOT / "assets" / "app-icon.png"
TARGET = ROOT / "CPU.ico"
SIZES = [16, 20, 24, 32, 48, 64, 128, 256]
# Круг занимает ~94% стороны, как в исходнике (там 1174 из 1254 px).
CIRCLE_RATIO = 0.936


def load_source():
    im = Image.open(SOURCE).convert("RGBA")

    # Убираем едва заметный «звон» вокруг круга: он портит маленькие размеры.
    alpha = im.getchannel("A").point(lambda a: 0 if a < 8 else a)
    im.putalpha(alpha)

    bbox = im.getchannel("A").getbbox()
    if bbox is None:
        raise SystemExit(f"В {SOURCE} нет непрозрачных пикселей")
    circle = im.crop(bbox)

    # Центрируем круг на квадратном прозрачном холсте с одинаковым полем.
    side = round(max(circle.size) / CIRCLE_RATIO)
    canvas = Image.new("RGBA", (side, side), (0, 0, 0, 0))
    canvas.paste(
        circle,
        ((side - circle.width) // 2, (side - circle.height) // 2),
    )
    return canvas


def render(source, size):
    out = source.resize((size, size), Image.Resampling.LANCZOS)

    # На малых размерах белый знак чуть «мылится» — подчёркиваем контур.
    if size <= 32:
        out = out.filter(ImageFilter.UnsharpMask(radius=0.6, percent=45, threshold=2))

    px = out.load()
    for y in range(size):
        for x in range(size):
            r, g, b, a = px[x, y]
            if a < 8:
                px[x, y] = (0, 0, 0, 0)
    return out


if __name__ == "__main__":
    source = load_source()
    images = [render(source, size) for size in SIZES]
    images[-1].save(
        TARGET,
        format="ICO",
        sizes=[(s, s) for s in SIZES],
        append_images=images[:-1],
    )
    print(f"{TARGET.name}: {', '.join(f'{s}px' for s in SIZES)}")
