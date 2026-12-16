# Screenshot-style images in the same visual language as the cover (gradient, white glyph, title, tagline).
import os
from PIL import Image, ImageDraw
_src = open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "make_art.py"), encoding="utf8").read()
exec(_src[:_src.index("import os")])  # reuse gradient(), font(), glyph_di()
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "Media")
C1, C2 = (222, 98, 52), (104, 34, 104)
W, H = 1920, 1080

def nested(d, box, col):  # nested scopes
    x0, y0, x1, y1 = box; lw = max(8, (x1 - x0) // 28)
    for i, k in enumerate((0, .17, .34)):
        dx = (x1 - x0) * k / 2; dy = (y1 - y0) * k / 2
        d.rounded_rectangle((x0 + dx, y0 + dy, x1 - dx, y1 - dy), 40, outline=col, width=lw)
    r = lw * 2; cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    d.ellipse((cx - r, cy - r, cx + r, cy + r), fill=col)

def lifetimes(d, box, col):  # three bars: singleton / scoped / transient
    x0, y0, x1, y1 = box; w = x1 - x0; h = y1 - y0; bw = w * .26
    for i, k in enumerate((1, .66, .33)):
        x = x0 + i * (w - bw) / 2
        d.rounded_rectangle((x, y1 - h * k, x + bw, y1), 28, fill=col)

def plug(d, box, col):  # entry point: play button
    x0, y0, x1, y1 = box; w = x1 - x0; h = y1 - y0
    d.rounded_rectangle(box, 60, outline=col, width=max(10, int(w / 18)))
    d.polygon([(x0 + w * .38, y0 + h * .28), (x0 + w * .38, y0 + h * .72), (x0 + w * .74, y0 + h * .5)], fill=col)

def check(d, box, col):  # diagnostics / tests
    x0, y0, x1, y1 = box; w = x1 - x0; h = y1 - y0
    d.rounded_rectangle(box, 60, outline=col, width=max(10, int(w / 18)))
    d.line((x0 + w * .27, y0 + h * .52, x0 + w * .44, y0 + h * .72, x0 + w * .76, y0 + h * .30), fill=col, width=max(14, int(w / 12)), joint="curve")

SHOTS = [
    ("1", glyph_di, "RD DI", "Scoped dependency injection", "Plain C# services  ·  Unity scopes  ·  Full source"),
    ("2", lifetimes, "Lifetimes", "Singleton, scoped and transient", "Parent and child scopes  ·  Keyed  ·  Factories"),
    ("3", plug, "Unity ready", "Scene and prefab scopes, entry points", "LifetimeScope  ·  Start  ·  Tick  ·  Dispose"),
    ("4", check, "Reliable", "Clear diagnostics, 40 tests", "Cycle detection  ·  Scope inspector  ·  IL2CPP ready"),
]
K = 2
for n, glyph, title, sub, tags in SHOTS:
    w, h = W * K, H * K
    im = gradient(w, h, C1, C2); d = ImageDraw.Draw(im)
    gw = int(h * .46); gx = int(w * .07); gy = int((h - gw) / 2)
    glyph(d, (gx, gy, gx + gw, gy + gw), (255, 255, 255))
    tx = gx + gw + int(w * .06); maxw = w - tx - int(w * .06)
    fs = int(h * .13)
    while d.textlength(title, font=font(fs)) > maxw: fs -= 2
    d.text((tx, int(h * .32)), title, font=font(fs), fill=(255, 255, 255))
    fs = int(h * .062)
    while d.textlength(sub, font=font(fs, False)) > maxw: fs -= 2
    d.text((tx, int(h * .50)), sub, font=font(fs, False), fill=(235, 240, 255))
    fs = int(h * .045)
    while d.textlength(tags, font=font(fs, False)) > maxw: fs -= 2
    d.text((tx, int(h * .64)), tags, font=font(fs, False), fill=(210, 220, 255))
    im.resize((W, H), Image.LANCZOS).save(f"{OUT}/RD.DependencyInjection_screenshot_{n}.png")
