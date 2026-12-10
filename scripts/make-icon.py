"""Rebuild the v3 multi-resolution application icon: uv run --with pillow python scripts/make-icon.py"""
from pathlib import Path
from PIL import Image, ImageDraw

S = 4
image = Image.new("RGBA", (256*S, 256*S))
draw = ImageDraw.Draw(image)

def box(bounds, color, radius=0, outline=None, width=1):
    xy = tuple(int(x*S) for x in bounds)
    draw.rounded_rectangle(xy, radius=radius*S, fill=color, outline=outline, width=width*S)

box((7, 7, 249, 249), "#101d30", 58, "#4f7097", 3)
box((28, 28, 228, 228), "#1d314d", 43, "#7eafd2", 2)
for x in (90, 128, 166):
    box((x-5, 17, x+5, 41), "#acd9ff", 4)
    box((x-5, 215, x+5, 239), "#7d9ccd", 4)
    box((17, x-5, 41, x+5), "#acd9ff", 4)
    box((215, x-5, 239, x+5), "#7d9ccd", 4)
box((57, 57, 199, 199), "#293f60", 27, "#b1ddff", 4)
draw.polygon([(x*S,y*S) for x,y in [(137,75),(92,137),(123,137),(116,183),(165,117),(132,117)]], fill="#b8e4ff")
draw.line([(77*S,65*S),(169*S,65*S)], fill="#ffffff80", width=2*S)
image.resize((256,256), Image.Resampling.LANCZOS).save(
    Path(__file__).resolve().parent.parent / "CPU.ico",
    sizes=[(16,16),(20,20),(24,24),(32,32),(48,48),(64,64),(128,128),(256,256)])
