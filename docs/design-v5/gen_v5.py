# v5 mockups: liquid glass + wallpaper colour + smart transparency. Reuses glyphs/CSS from gen_apple.py.
import base64, io, pathlib, asyncio, re
import numpy as np
from PIL import Image, ImageFilter, ImageEnhance
from scipy.ndimage import map_coordinates
D = pathlib.Path(__file__).parent
src = (D/'gen_apple.py').read_text()
ns = {'__file__': str(D/'gen_apple.py')}
exec(src.split('async def main')[0], ns)   # G, MODES, ACTIVE, CSS, glyph, flyout, page
G, MODES, ACTIVE, BASECSS, glyph = ns['G'], ns['MODES'], ns['ACTIVE'], ns['CSS'], ns['glyph']

DESK = Image.open(D/'desktop-real.png').convert('RGB').resize((1920, 1080), Image.LANCZOS)
def hue_shift(im, deg):
    h, s, v = im.convert('HSV').split()
    h = h.point(lambda p: (p + int(deg/360*255)) % 256)
    return Image.merge('HSV', (h, s, v)).convert('RGB')
DESK2 = hue_shift(DESK, 120)          # "если сменить обои"
def uri(im, fmt='PNG'):
    b = io.BytesIO(); im.save(b, fmt, **({'quality': 92} if fmt == 'JPEG' else {})); return f'data:image/{fmt.lower()};base64,' + base64.b64encode(b.getvalue()).decode()
DESK_URI, DESK2_URI = uri(DESK, 'JPEG'), uri(DESK2, 'JPEG')
S = 2

def rr_sdf(xx, yy, W, H, r):
    qx = np.abs(xx - W/2) - (W/2 - r); qy = np.abs(yy - H/2) - (H/2 - r)
    return np.hypot(np.maximum(qx, 0), np.maximum(qy, 0)) + np.minimum(np.maximum(qx, qy), 0) - r

def remap(A, sx, sy):
    return np.stack([map_coordinates(A[..., c], [sy, sx], order=1, mode='nearest') for c in range(3)], -1)

def lens(srcim, x, y, w, h, r, band=16, strength=6, blur=3.5, sat=1.3, bright=1.06, buttons=()):
    """Liquid glass for the desktop widget: the app knows the wallpaper, so it can blur + refract
    the wallpaper region under the widget itself (desktop-layer windows get no DWM blur)."""
    m = int(band + strength + blur*3 + 6)
    crop = srcim.crop((x-m, y-m, x+w+m, y+h+m)).filter(ImageFilter.GaussianBlur(blur))
    A = np.asarray(crop.resize(((w+2*m)*S, (h+2*m)*S), Image.BICUBIC)).astype(np.float32)
    H, W = h*S, w*S
    yy, xx = np.mgrid[0:H, 0:W].astype(np.float32) + .5
    d = rr_sdf(xx, yy, W, H, r*S)
    gy, gx = np.gradient(d); n = np.hypot(gx, gy) + 1e-6; gx, gy = gx/n, gy/n
    t = np.clip(1 + d/(band*S), 0, 1); off = strength*S*t**2.2
    out = remap(A, xx + m*S + gx*off, yy + m*S + gy*off)
    for bx, by, br in buttons:   # each round button is its own small lens
        dc = np.hypot(xx - bx*S, yy - by*S) - br*S
        cx, cy = (xx - bx*S), (yy - by*S); cn = np.hypot(cx, cy) + 1e-6
        tc = np.where(dc < 0, np.clip(1 + dc/(br*S*.85), 0, 1), 0); oc = 6*S*tc**2
        o2 = remap(out, xx + cx/cn*oc, yy + cy/cn*oc)
        out = np.where((dc < 0)[..., None], o2, out)
    im = Image.fromarray(np.clip(out, 0, 255).astype(np.uint8))
    im = ImageEnhance.Brightness(ImageEnhance.Color(im).enhance(sat)).enhance(bright)
    a = Image.fromarray((np.clip(.5 - d, 0, 1)*255).astype(np.uint8))
    im.putalpha(a); return uri(im)

def busy(srcim, x, y, w, h):
    g = np.asarray(srcim.crop((x, y, x+w, y+h)).convert('L')).astype(float)/255
    return g.mean(), g.std()

CSS = BASECSS + """
.scene{position:relative;overflow:hidden;background-repeat:no-repeat}
/* liquid-glass rim: bright specular top-left, softer bottom-right */
.rim{position:absolute;inset:0;border-radius:inherit;pointer-events:none;padding:1.4px;
 background:linear-gradient(140deg,rgba(255,255,255,.85),rgba(255,255,255,.18) 28%,rgba(255,255,255,.03) 52%,rgba(255,255,255,.12) 78%,rgba(255,255,255,.55));
 -webkit-mask:linear-gradient(#000 0 0) content-box,linear-gradient(#000 0 0);-webkit-mask-composite:xor;mask-composite:exclude}
.sheen{position:absolute;inset:0;border-radius:inherit;pointer-events:none;background:linear-gradient(175deg,rgba(255,255,255,.16),rgba(255,255,255,0) 42%)}
/* widget */
.w5{position:absolute;width:var(--w);height:60px;border-radius:30px;display:flex;align-items:center;gap:8px;padding:0 8px}
.w5 .bg{position:absolute;inset:0;border-radius:30px;background-size:100% 100%}
.w5 .tint{position:absolute;inset:0;border-radius:30px}
.w5.black .tint{box-shadow:inset 0 0 0 .5px rgba(255,255,255,.18)}
.w5.glass{box-shadow:0 10px 30px rgba(0,0,0,.30),inset 0 0 14px rgba(255,255,255,.10)}
.w5 .c{position:relative;width:44px;height:44px;border-radius:50%;display:flex;align-items:center;justify-content:center;color:#fff;z-index:1}
.w5.black .c{background:rgba(255,255,255,.14)}
.w5.glass .c{background:rgba(255,255,255,.07);box-shadow:inset 0 1px 1px rgba(255,255,255,.35),inset 0 -2px 6px rgba(255,255,255,.06),0 2px 6px rgba(0,0,0,.18)}
.w5 .c .g{width:19px;height:19px;filter:drop-shadow(0 1px 1.5px rgba(0,0,0,.35))} .w5 .c .g.w{width:23px;height:14px}
.w5 .c.on{background:rgba(255,255,255,.92);color:#17161c} .w5 .c.on .g{filter:none}
.w5.glass .c.on{background:linear-gradient(180deg,rgba(255,255,255,.97),rgba(236,234,244,.86));box-shadow:0 0 0 .5px rgba(255,255,255,.6),0 3px 10px rgba(0,0,0,.25)}
.w5 .t{position:relative;z-index:1;padding-left:6px;font-size:15px;font-weight:600;line-height:1.15;text-shadow:0 1px 3px rgba(0,0,0,.35)}
.w5 .t small{display:block;font-size:11.5px;font-weight:500;color:rgba(255,255,255,.62)}
.cap{position:absolute;font-size:15px;font-weight:600;color:#fff;text-shadow:0 1px 8px rgba(0,0,0,.8)}
.cap small{display:block;font-size:12.5px;font-weight:500;color:rgba(255,255,255,.72);margin-top:3px}
/* liquid glass material for the main menu & settings (real DWM blur on Windows) */
.lgm{background:rgba(22,21,28,var(--ta,.42));backdrop-filter:blur(36px) saturate(var(--sat,115%)) brightness(.92);
 box-shadow:0 0 0 .5px rgba(0,0,0,.5),0 24px 60px rgba(0,0,0,.45),inset 0 0 22px rgba(255,255,255,.06)}
.cc5{position:absolute;width:336px;border-radius:24px;padding:12px}
.cc5 .hd{display:flex;align-items:center;justify-content:space-between;padding:2px 6px 10px;font-size:13px;font-weight:600}
.cc5 .hd span{font-weight:500;color:rgba(255,255,255,.55)}
.gl{position:relative;border-radius:16px;background:rgba(255,255,255,.055);box-shadow:inset 0 1px 1px rgba(255,255,255,.22),inset 0 -1px 2px rgba(255,255,255,.04)}
.gl .rim{padding:1px;opacity:.65}
.cc5 .grid{display:grid;grid-template-columns:1fr 1fr;gap:8px}
.cc5 .mb{display:flex;align-items:center;gap:10px;padding:10px;height:60px}
.cc5 .circ{width:34px;height:34px;flex:none;border-radius:50%;display:flex;align-items:center;justify-content:center;background:rgba(255,255,255,.10);color:#fff;box-shadow:inset 0 1px 1px rgba(255,255,255,.35),0 1px 4px rgba(0,0,0,.2)}
.cc5 .circ .g{width:16px;height:16px} .cc5 .circ .g.w{width:20px;height:12px}
.cc5 .mb b{display:block;font-size:13px;font-weight:600} .cc5 .mb small{display:block;font-size:11px;color:rgba(255,255,255,.55);margin-top:1px}
.cc5 .mb.on{background:rgba(255,255,255,.13)}
.cc5 .mb.on .circ{background:linear-gradient(180deg,#fff,#E9E8EF);color:#1C1C1E}
.cc5 .rowmod{margin-top:8px;padding:4px 0}
.cc5 .menu{padding:6px 4px 0}
.cc5 .menu .r{padding:6px 10px;color:rgba(255,255,255,.88)}
.st5{position:absolute;width:580px;border-radius:22px;overflow:hidden}
.st5 .tb{height:46px;display:flex;align-items:center;justify-content:center;font-size:13px;font-weight:600;position:relative}
.st5 .x{position:absolute;right:14px;top:13px;width:20px;height:20px;border-radius:50%;background:rgba(255,255,255,.12);display:flex;align-items:center;justify-content:center;font-size:11px;color:rgba(255,255,255,.75)}
.st5 .body{padding:0 20px 24px}
.st5 .grp{position:relative;border-radius:14px;background:rgba(255,255,255,.055);box-shadow:inset 0 1px 1px rgba(255,255,255,.18)}
.sub{display:block;font-size:11px;font-weight:500;color:rgba(255,255,255,.45);margin-top:2px}
.sws{margin-left:auto;display:flex;gap:7px;align-items:center}
.sws i{width:20px;height:20px;border-radius:50%;box-shadow:inset 0 0 0 .5px rgba(255,255,255,.35)}
.sws i.on{box-shadow:0 0 0 2px rgba(22,21,28,.9),0 0 0 3.5px #fff}
.sws em{font-style:normal;font-size:12px;color:rgba(255,255,255,.6);margin-left:4px}
"""

def widget5(srcim, x, y, kind='glass', tint='rgba(0,0,0,0)', label=True, glass_kw=None):
    w = 324 if label else 216
    bx = [8 + 22 + i*52 for i in range(4)]
    cs = ''.join(f'<div class="c {"on" if i==ACTIVE else ""}">{glyph(m[2])}</div>' for i, m in enumerate(MODES))
    lab = '<div class="t">Баланс<small>Ryzen Temp</small></div>' if label else ''
    if kind == 'glass':
        bg = lens(srcim, x, y, w, 60, 30, buttons=[(b, 30, 22) for b in bx], **(glass_kw or {}))
        layers = f'<div class="bg" style="background-image:url({bg})"></div><div class="tint" style="background:{tint}"></div><div class="sheen"></div><div class="rim"></div>'
    else:
        layers = f'<div class="tint" style="background:{tint}"></div>'
    return f'<div class="w5 {kind}" style="left:{x}px;top:{y}px;--w:{w}px">{layers}{cs}{lab}</div>'

def scene(uri_, ox, oy, w, h, inner):
    return f'<div class="scene" style="width:{w}px;height:{h}px;background-image:url({uri_});background-size:1920px 1080px;background-position:-{ox}px -{oy}px"><div style="position:absolute;left:-{ox}px;top:-{oy}px;width:1920px;height:1080px">{inner}</div></div>'

def menu5(x, y, ta=.54, sat='80%'):
    mb = ''.join(f'<div class="gl mb {"on" if i==ACTIVE else ""}"><div class="rim"></div><div class="circ">{glyph(m[2])}</div><div><b>{m[0]}</b><small>{m[1]}</small></div></div>' for i, m in enumerate(MODES))
    return f'''<div class="cc5 lgm" style="left:{x}px;top:{y}px;--ta:{ta};--sat:{sat}"><div class="sheen"></div><div class="rim"></div>
<div class="hd">Ryzen Temp<span>Баланс</span></div><div class="grid">{mb}</div>
<div class="gl rowmod"><div class="rim"></div><div class="r"><span class="g">{G['widget']}</span>Виджет на рабочем столе<div class="sw"></div></div><div class="hair"></div>
<div class="r"><span class="g">{G['reset']}</span>Вернуть прежний план<span class="kbd">R</span></div></div>
<div class="menu"><div class="r">Настройки…</div><div class="r">Выйти из Ryzen Temp</div></div></div>'''

SW = ['#4d229d', '#982ed8', '#b02488', '#5d68de']   # k-means of his wallpaper
def settings5(x, y):
    blank = '<div class="ic" style="background:none"></div>'
    sw = ''.join(f'<i class="{"on" if i==1 else ""}" style="background:{c}"></i>' for i, c in enumerate(SW))
    return f'''<div class="st5 lgm" style="left:{x}px;top:{y}px;--ta:.46"><div class="sheen"></div><div class="rim"></div>
<div class="tb">Настройки<div class="x">✕</div></div><div class="body">
<div class="sec">Виджет</div><div class="grp">
<div class="it"><div class="ic">{glyph('widget')}</div>Показывать на рабочем столе<div class="sw"></div></div>
<div class="it">{blank}Стиль<div class="seg"><span>Чёрный</span><span class="on">Жидкое стекло</span></div></div>
<div class="it">{blank}<div>Цвет<span class="sub">Из обоев, обновится сам при смене обоев</span></div><div class="sws"><i style="background:#141218"></i>{sw}<em>Свой…</em></div></div>
<div class="it">{blank}<div>Умная прозрачность<span class="sub">Плотнее над яркими местами обоев, прозрачнее над тёмными</span></div><div class="sw"></div></div>
<div class="it">{blank}Прозрачность<div class="sl" style="opacity:.45"><i></i><b></b></div><span class="m" style="margin-left:12px;width:38px;text-align:right">авто</span></div>
<div class="it">{blank}Размер<div class="seg"><span>S</span><span class="on">M</span><span>L</span></div></div>
<div class="it">{blank}Подпись режима<div class="sw"></div></div>
<div class="it">{blank}Закрепить положение<div class="sw off"></div></div></div>
<div class="sec">Основное меню</div><div class="grp">
<div class="it"><div class="ic">{glyph('cpu')}</div>Оттенок стекла<div class="seg"><span class="on">Приглушённый из обоев</span><span>Нейтральный</span></div></div>
<div class="it">{blank}Открывать по клику<div class="seg"><span class="on">Левой и правой</span><span>Только левой</span></div></div></div>
<div class="sec">Подключение</div><div class="grp">
<div class="it"><div class="ic">{glyph('folder')}</div>Папка RyzenAdj<span class="m">D:\\App\\RyzenAdj</span><span class="btn" style="margin-left:12px">Изменить…</span></div>
<div class="it">{blank}Ryzen Temp Menu.ps1<span class="m" style="display:flex;align-items:center;gap:6px">Найден <span class="ok">{glyph('check')}</span></span></div></div>
</div></div>'''

def page(body):
    return f"<!doctype html><html><head><meta charset='utf-8'><style>{CSS}</style></head><body>{body}</body></html>"

def smart_tint(srcim, x, y, w=324, rgb=(20, 18, 30)):
    mean, std = busy(srcim, x, y, w, 60)
    a = float(np.clip(.08 + mean*1.1 + std*1.3, .1, .6))
    return f'rgba({rgb[0]},{rgb[1]},{rgb[2]},{a:.2f})', a

async def main():
    from sdk.utils.render import html_to_image
    jobs = []
    VIO = (40, 14, 82)   # dark violet from wallpaper (#1c0540 lifted)
    # 1) full desktop: liquid-glass widget + liquid-glass main menu
    t, _ = smart_tint(DESK, 40, 40, rgb=VIO)
    body = f'<div class="desk" style="background-image:url({DESK_URI})">{widget5(DESK, 40, 40, "glass", t)}{menu5(1572, 684)}</div>'
    jobs.append(('v5-1-desktop', page(body), 1920, 1080, 1.5))
    # 2) widget variants on the real wallpaper
    ox, oy, W, H = 60, 40, 1180, 680
    rows = [(f'rgba(14,13,18,.62)', 'black', 'Чёрный', 'как в прошлой версии'),
            (f'rgba(58,18,118,.70)', 'black', 'Чёрный + цвет обоев', 'фиолетовый взят из обоев, можно любой'),
            ('rgba(255,255,255,.02)', 'glass', 'Жидкое стекло', 'прозрачное, края преломляют обои'),
            (None, 'glass', 'Жидкое стекло + цвет обоев', 'тёмно-фиолетовое стекло, умная прозрачность')]
    inner = ''
    for i, (tint, kind, cap, sub) in enumerate(rows):
        x, y = ox + 40, oy + 30 + i*110
        if tint is None: tint, _ = smart_tint(DESK, x, y, rgb=VIO)
        inner += widget5(DESK, x, y, kind, tint) + f'<div class="cap" style="left:{ox+420}px;top:{y+12}px">{cap}<small>{sub}</small></div>'
    y = oy + 30 + 4*110 + 20
    inner += f'<div class="cap" style="left:{ox+40}px;top:{y-6}px;font-size:13px">Умная прозрачность: один и тот же виджет в двух местах</div>'
    for j, x in enumerate([ox + 40, ox + 760]):
        t, a = smart_tint(DESK, x, y+28, rgb=VIO)
        inner += widget5(DESK, x, y+28, 'glass', t)
        inner += f'<div class="cap" style="left:{x+20}px;top:{y+98}px;font-size:13px">{("здесь ярче: плотность " if j==0 else "здесь темнее: плотность ") + str(round(a*100)) + "%"}</div>'
    jobs.append(('v5-2-widget', page(scene(DESK_URI, ox, oy, W, H, inner)), W, H, 2))
    # 3) main menu: before / after / other wallpaper
    mx, my = 1572, 684
    old = ns['flyout']().replace('class="cc mat"', f'class="cc mat" style="right:auto;bottom:auto;left:{mx}px;top:{my}px"')
    def panel(u, el, cap):
        return f'<div style="display:inline-block;margin:0 10px;text-align:center"><div style="font-size:15px;font-weight:600;color:#fff;margin:4px 0 10px">{cap}</div>{scene(u, mx-24, my-24, 384, 386, el)}</div>'
    body = '<div style="background:#0d0b12;padding:18px 8px 16px;width:1240px">' + panel(DESK_URI, old, 'Было: слишком розовое') + panel(DESK_URI, menu5(mx, my), 'Стало: жидкое стекло, приглушённый тон') + panel(DESK2_URI, menu5(mx, my), 'Другие обои: тон подстроился сам') + '</div>'
    jobs.append(('v5-3-menu', page(body), 1240, 470, 2))
    # 4) settings
    t, _ = smart_tint(DESK, 40, 40, rgb=VIO)
    body = f'<div class="desk" style="background-image:url({DESK_URI})">{widget5(DESK, 40, 40, "glass", t)}{settings5(670, 70)}</div>'
    jobs.append(('v5-4-settings', page(body), 1920, 1080, 1.5))
    for name, h, w, hh, sc in jobs:
        p = D/f'{name}.html'; p.write_text(h)
        r = await html_to_image(file_path=str(p), width=w, height=hh, scale=sc, upload=False, output_path=str(D/f'{name}.png'))
        print(r.image_path)
    r = await html_to_image(file_path=str(D/'v5-1-desktop.html'), width=1920, height=1080, scale=3, upload=False, selector='.w5', output_path=str(D/'v5-5-widget-closeup.png'))
    print(r.image_path)
asyncio.run(main())
