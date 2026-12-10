import base64, pathlib, asyncio
D = pathlib.Path(__file__).parent
b64 = lambda p: base64.b64encode((D/p).read_bytes()).decode()
FONT, DESK = b64('InterVariable.ttf'), b64('desktop-real.png')

# SF Symbols-like glyphs (filled, rounded)
G = {
 'battery': '<svg viewBox="0 0 28 16"><rect x="1" y="1.5" width="22" height="13" rx="3.6" fill="none" stroke="currentColor" stroke-width="1.6" opacity=".55"/><rect x="3.4" y="3.9" width="17.2" height="8.2" rx="1.8" fill="currentColor"/><path d="M25 5.6c1.1.3 1.8 1.3 1.8 2.4s-.7 2.1-1.8 2.4z" fill="currentColor" opacity=".55"/></svg>',
 'moon': '<svg viewBox="0 0 20 20"><path fill="currentColor" d="M8.2 1.6a.7.7 0 0 1 .2.8 7 7 0 0 0 9.2 9.2.7.7 0 0 1 .9.9A8.6 8.6 0 1 1 7.4 1.4a.7.7 0 0 1 .8.2z"/></svg>',
 'half': '<svg viewBox="0 0 20 20"><circle cx="10" cy="10" r="7.6" fill="none" stroke="currentColor" stroke-width="1.7"/><path fill="currentColor" d="M10 2.4a7.6 7.6 0 0 0 0 15.2z"/></svg>',
 'bolt': '<svg viewBox="0 0 20 20"><path fill="currentColor" d="M11.3 1.2c.4-.5 1.1-.1 1 .5l-1.2 6.1h4.4c.6 0 .9.7.5 1.1l-7.3 9.9c-.4.5-1.1.1-1-.5l1.2-6.1H4.5c-.6 0-.9-.7-.5-1.1z"/></svg>',
 'reset': '<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.7" stroke-linecap="round" stroke-linejoin="round"><path d="M3.5 10a6.5 6.5 0 1 0 2-4.7"/><path d="M3.2 2.8v3.4h3.4"/></svg>',
 'widget': '<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.6"><rect x="2.5" y="6" width="15" height="8" rx="4"/></svg>',
 'gear': '<svg viewBox="0 0 20 20"><path fill="currentColor" d="M8.6 1.5h2.8l.4 2.2c.6.2 1.1.5 1.6.9l2.1-.8 1.4 2.4-1.7 1.5c.1.6.1 1.2 0 1.8l1.7 1.5-1.4 2.4-2.1-.8c-.5.4-1 .7-1.6.9l-.4 2.2H8.6l-.4-2.2c-.6-.2-1.1-.5-1.6-.9l-2.1.8-1.4-2.4 1.7-1.5a5.4 5.4 0 0 1 0-1.8L3.1 6.2l1.4-2.4 2.1.8c.5-.4 1-.7 1.6-.9zM10 7.2a2.8 2.8 0 1 0 0 5.6 2.8 2.8 0 0 0 0-5.6z"/></svg>',
 'cpu': '<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"><rect x="4.5" y="4.5" width="11" height="11" rx="2.4"/><rect x="7.6" y="7.6" width="4.8" height="4.8" rx="1" fill="currentColor" stroke="none"/><path d="M8 1.8v2M12 1.8v2M8 16.2v2M12 16.2v2M1.8 8h2M1.8 12h2M16.2 8h2M16.2 12h2"/></svg>',
 'check': '<svg viewBox="0 0 20 20" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M5 10.5l3.2 3.2L15 6.8"/></svg>',
 'folder': '<svg viewBox="0 0 20 20"><path fill="currentColor" d="M2 5.5A2 2 0 0 1 4 3.5h3.6l1.8 1.8H16a2 2 0 0 1 2 2v7.2a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2z"/></svg>',
}
MODES = [('Автономный','От батареи','battery'),('Тихий','Без шума','moon'),('Баланс','Обычный','half'),('Мощный','Для игр','bolt')]
ACTIVE = 2

CSS = f"""
@font-face{{font-family:Inter;src:url(data:font/ttf;base64,{FONT}) format('truetype');font-weight:100 900}}
*{{box-sizing:border-box;margin:0;padding:0}}
body{{font-family:Inter,sans-serif;font-kerning:normal;text-rendering:optimizeLegibility;-webkit-font-smoothing:antialiased;color:rgba(255,255,255,.92);letter-spacing:-.01em}}
.desk{{position:relative;width:1920px;height:1080px;background:url(data:image/png;base64,{DESK}) 0 0/1920px 1080px no-repeat;overflow:hidden}}
.g{{display:inline-flex}} .g svg{{width:100%;height:100%}}
/* macOS dark vibrant material (real blur: allowed for normal windows/menus) */
.mat{{background:rgba(38,36,46,.52);backdrop-filter:blur(48px) saturate(185%);-webkit-backdrop-filter:blur(48px) saturate(185%);box-shadow:0 0 0 .5px rgba(0,0,0,.55),inset 0 0 0 .5px rgba(255,255,255,.16),0 22px 60px rgba(0,0,0,.42)}}
/* ---- tray flyout (Control Center) ---- */
.cc{{position:absolute;right:12px;bottom:60px;width:336px;border-radius:20px;padding:12px}}
.cc .hd{{display:flex;align-items:center;justify-content:space-between;padding:2px 4px 10px;font-size:13px;font-weight:600}}
.cc .hd span{{font-weight:500;color:rgba(255,255,255,.5)}}
.mod{{background:rgba(255,255,255,.07);border-radius:14px;box-shadow:inset 0 0 0 .5px rgba(255,255,255,.08)}}
.grid{{display:grid;grid-template-columns:1fr 1fr;gap:8px}}
.mb{{display:flex;align-items:center;gap:10px;padding:10px;height:60px}}
.circ{{width:34px;height:34px;flex:none;border-radius:50%;display:flex;align-items:center;justify-content:center;background:rgba(255,255,255,.14);color:#fff}}
.circ .g{{width:16px;height:16px}} .circ .g.w{{width:20px;height:12px}}
.mb b{{display:block;font-size:13px;font-weight:600}} .mb small{{display:block;font-size:11px;color:rgba(255,255,255,.5);margin-top:1px}}
.mb.on .circ{{background:#F2F2F7;color:#1C1C1E}}
.rowmod{{margin-top:8px;padding:4px 0}}
.r{{display:flex;align-items:center;gap:10px;padding:8px 12px;font-size:13px;font-weight:500}}
.r .g{{width:16px;height:16px;color:rgba(255,255,255,.75)}}
.r .kbd{{margin-left:auto;font-size:11px;color:rgba(255,255,255,.45);border:.5px solid rgba(255,255,255,.25);border-radius:5px;padding:1px 6px}}
.hair{{height:.5px;background:rgba(255,255,255,.12);margin:2px 12px}}
.sw{{margin-left:auto;width:32px;height:19px;border-radius:10px;background:rgba(235,235,245,.85);position:relative}}
.sw:after{{content:'';position:absolute;right:2px;top:2px;width:15px;height:15px;border-radius:50%;background:#fff;box-shadow:0 1px 2px rgba(0,0,0,.35)}}
.sw.off{{background:rgba(255,255,255,.16)}} .sw.off:after{{right:auto;left:2px}}
.menu{{padding:6px 4px 2px}} .menu .r{{padding:6px 10px;border-radius:6px;color:rgba(255,255,255,.88)}}
/* ---- desktop widget: NO backdrop blur (desktop layer can't blur) ---- */
.wd{{position:absolute;display:flex;align-items:center;gap:8px;padding:8px 16px 8px 8px;border-radius:32px;background:rgba(20,18,30,var(--a));box-shadow:inset 0 0 0 .5px rgba(255,255,255,.18),0 8px 28px rgba(0,0,0,calc(var(--a)*.5))}}
.wd .c{{width:44px;height:44px;border-radius:50%;display:flex;align-items:center;justify-content:center;background:rgba(255,255,255,.14);color:#fff}}
.wd .c .g{{width:19px;height:19px}} .wd .c .g.w{{width:23px;height:14px}}
.wd .c.on{{background:#F2F2F7;color:#1C1C1E}}
.wd .t{{padding-left:6px;font-size:15px;font-weight:600;line-height:1.15}} .wd .t small{{display:block;font-size:11.5px;font-weight:500;color:rgba(255,255,255,.55)}}
/* ---- settings window ---- */
.st{{position:absolute;width:560px;border-radius:14px;overflow:hidden}}
.st .tb{{height:44px;display:flex;align-items:center;justify-content:center;font-size:13px;font-weight:600;position:relative}}
.st .x{{position:absolute;right:12px;top:12px;width:20px;height:20px;border-radius:50%;background:rgba(255,255,255,.12);display:flex;align-items:center;justify-content:center;font-size:12px;color:rgba(255,255,255,.7)}}
.st .body{{padding:4px 20px 20px}}
.sec{{font-size:11px;font-weight:600;color:rgba(255,255,255,.45);margin:14px 10px 6px}}
.grp{{background:rgba(255,255,255,.06);border-radius:10px;box-shadow:inset 0 0 0 .5px rgba(255,255,255,.08)}}
.it{{display:flex;align-items:center;gap:10px;min-height:40px;padding:8px 12px;font-size:13px;font-weight:500}}
.it+.it{{border-top:.5px solid rgba(255,255,255,.09)}}
.it .m{{margin-left:auto;color:rgba(255,255,255,.5)}}
.seg{{margin-left:auto;display:flex;background:rgba(255,255,255,.08);border-radius:7px;padding:2px;font-size:12px}}
.seg span{{padding:3px 12px;border-radius:5px;color:rgba(255,255,255,.75)}} .seg span.on{{background:rgba(255,255,255,.22);color:#fff;box-shadow:0 1px 2px rgba(0,0,0,.25)}}
.sl{{margin-left:auto;width:190px;height:4px;border-radius:2px;background:rgba(255,255,255,.18);position:relative}}
.sl i{{position:absolute;left:0;top:0;bottom:0;width:40%;border-radius:2px;background:rgba(235,235,245,.85)}}
.sl b{{position:absolute;left:40%;top:50%;width:18px;height:18px;margin:-9px 0 0 -9px;border-radius:50%;background:#fff;box-shadow:0 1px 3px rgba(0,0,0,.4)}}
.btn{{margin-left:auto;font-size:12px;padding:3px 10px;border-radius:6px;background:rgba(255,255,255,.14);box-shadow:inset 0 .5px 0 rgba(255,255,255,.15)}}
.ok{{display:inline-flex;width:16px;height:16px;border-radius:50%;background:rgba(255,255,255,.16);color:#fff;align-items:center;justify-content:center}} .ok .g{{width:12px;height:12px}}
.ic{{width:26px;height:26px;border-radius:7px;background:rgba(255,255,255,.12);display:flex;align-items:center;justify-content:center;flex:none}} .ic .g{{width:15px;height:15px}}
"""
def glyph(k, cls=''):
    w = ' w' if k=='battery' else ''
    return f'<span class="g{w}">{G[k]}</span>'

def widget(x, y, a, label=True):
    cs = ''.join(f'<div class="c {"on" if i==ACTIVE else ""}">{glyph(m[2])}</div>' for i, m in enumerate(MODES))
    lab = f'<div class="t">Баланс<small>Ryzen Temp</small></div>' if label else ''
    extra = 'box-shadow:none;' if a==0 else ''
    return f'<div class="wd" style="left:{x}px;top:{y}px;--a:{a};{extra}">{cs}{lab}</div>'

def flyout():
    mb = ''.join(f'<div class="mod mb {"on" if i==ACTIVE else ""}"><div class="circ">{glyph(m[2])}</div><div><b>{m[0]}</b><small>{m[1]}</small></div></div>' for i, m in enumerate(MODES))
    return f'''<div class="cc mat"><div class="hd">Ryzen Temp<span>Баланс</span></div><div class="grid">{mb}</div>
<div class="mod rowmod"><div class="r"><span class="g">{G['widget']}</span>Виджет на рабочем столе<div class="sw"></div></div><div class="hair"></div>
<div class="r"><span class="g">{G['reset']}</span>Вернуть прежний план<span class="kbd">R</span></div></div>
<div class="menu"><div class="r">Настройки…</div><div class="r">Выйти из Ryzen Temp</div></div></div>'''

def settings(x, y):
    return f'''<div class="st mat" style="left:{x}px;top:{y}px"><div class="tb">Настройки<div class="x">✕</div></div><div class="body">
<div class="sec">Виджет</div><div class="grp">
<div class="it"><div class="ic">{glyph('widget')}</div>Показывать на рабочем столе<div class="sw"></div></div>
<div class="it"><div class="ic" style="background:none"></div>Прозрачность<div class="sl"><i></i><b></b></div><span class="m" style="margin-left:12px;width:34px;text-align:right">40%</span></div>
<div class="it"><div class="ic" style="background:none"></div>Размер<div class="seg"><span>S</span><span class="on">M</span><span>L</span></div></div>
<div class="it"><div class="ic" style="background:none"></div>Подпись режима<div class="sw"></div></div>
<div class="it"><div class="ic" style="background:none"></div>Закрепить положение<div class="sw off"></div></div></div>
<div class="sec">Меню в трее</div><div class="grp">
<div class="it"><div class="ic">{glyph('cpu')}</div>Открывать по клику<div class="seg"><span class="on">Левой и правой</span><span>Только левой</span></div></div></div>
<div class="sec">Подключение</div><div class="grp">
<div class="it"><div class="ic">{glyph('folder')}</div>Папка RyzenAdj<span class="m">D:\\App\\RyzenAdj</span><span class="btn" style="margin-left:12px">Изменить…</span></div>
<div class="it"><div class="ic" style="background:none"></div>Ryzen Temp Menu.ps1<span class="m" style="display:flex;align-items:center;gap:6px">Найден <span class="ok">{glyph('check')}</span></span></div></div>
<div style="text-align:center;font-size:11px;color:rgba(255,255,255,.35);margin-top:16px">Ryzen Temp 4.0</div>
</div></div>'''

def page(body, extra_css=''):
    return f"<!doctype html><html><head><meta charset='utf-8'><style>{CSS}{extra_css}</style></head><body>{body}</body></html>"

async def main():
    from sdk.utils.render import html_to_image
    out = {}
    # 1: desktop with widget + open tray flyout
    out['apple-1-desktop'] = page(f'<div class="desk">{widget(40,40,.38)}{flyout()}</div>')
    # 2: desktop with settings window
    out['apple-2-settings'] = page(f'<div class="desk">{widget(40,40,.38)}{settings(680,190)}</div>')
    # 3: transparency variants on real wallpaper (crop area)
    rows = ''.join(f'<div style="position:relative;height:96px">{widget(40,18,a)}<div style="position:absolute;left:470px;top:34px;font-size:14px;font-weight:600;color:#fff;text-shadow:0 1px 6px rgba(0,0,0,.6)">{lbl}</div></div>' for a,lbl in [(0,'Прозрачность 100%: только кнопки'),(.2,'80%'),(.4,'60% (по умолчанию)'),(.7,'30%')])
    rows += '<div style="position:relative;height:96px">'+widget(40,18,.4,label=False)+'<div style="position:absolute;left:470px;top:34px;font-size:14px;font-weight:600;color:#fff;text-shadow:0 1px 6px rgba(0,0,0,.6)">Без подписи</div></div>'
    out['apple-3-widget'] = page(f'<div class="desk" style="width:900px;height:500px;background-position:-120px -60px;padding-top:10px">{rows}</div>')
    for name, h in out.items():
        p = D/f'{name}.html'; p.write_text(h)
        w, hh = (900, 500) if name.endswith('widget') else (1920, 1080)
        r = await html_to_image(file_path=str(p), width=w, height=hh, scale=1.5 if w==1920 else 2, upload=False, output_path=str(D/f'{name}.png'))
        print(r.image_path)
    r = await html_to_image(file_path=str(D/'apple-1-desktop.html'), width=1920, height=1080, scale=2.5, upload=False, selector='.cc', output_path=str(D/'apple-4-tray-closeup.png'))
    print(r.image_path)
asyncio.run(main())
