# Store screenshots: a real showcase capture (AssetStore/Captures/Showcase, made by the capture player) under a
# headline on the brand gradient. Regenerate captures first: Tools/RD/Showcase/Build Capture Player, then run
#   Build/Showcase/RDDIShowcase.exe -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -showcase-capture <dir>
import os
from PIL import Image, ImageDraw, ImageFilter
_here = os.path.dirname(os.path.abspath(__file__))
_src = open(os.path.join(_here, "make_art.py"), encoding="utf8").read()
exec(_src[:_src.index("def make(")])  # reuse gradient(), font()
CAPTURES = os.path.join(_here, "Captures", "Showcase")
OUT = os.path.join(_here, "Media")
C1, C2 = (222, 98, 52), (104, 34, 104)
W, H = 1920, 1080

SHOTS = [
    ("overview", "Dependency injection that fails fast", "Wiring mistakes are caught when a scope is built, with the full dependency path."),
    ("quick-start", "Three steps to running game code", "Register in a LifetimeScope, inject through constructors, run plain C# entry points."),
    ("comparison", "Everything you expect, plus safety checks", "Keys, collections, factories, entry points and a captive lifetime check."),
    ("scope-tree", "Real scopes for sessions, levels and players", "Child scopes own what they create and dispose it children first."),
    ("diagnostics", "Errors that tell you how to fix them", "Missing services, cycles, captive lifetimes and shadowing, each with a hint."),
    ("performance", "Fast where it matters", "Cached services resolve in a fraction of a microsecond. Measured live."),
]


def rounded(im, radius):
    mask = Image.new("L", im.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, im.size[0] - 1, im.size[1] - 1), radius, fill=255)
    out = Image.new("RGBA", im.size)
    out.paste(im, (0, 0), mask)
    return out


def compose(capture, title, subtitle):
    canvas = gradient(W, H, C1, C2).convert("RGBA")
    d = ImageDraw.Draw(canvas)
    d.text((110, 46), title, font=font(78), fill=(255, 255, 255))
    d.text((112, 146), subtitle, font=font(34, False), fill=(255, 232, 222))

    shot_w = 1440
    shot = Image.open(capture).convert("RGB").resize((shot_w, int(shot_w * 9 / 16)), Image.LANCZOS)
    x, y = (W - shot_w) // 2, 222
    shadow = Image.new("RGBA", (W, H), (0, 0, 0, 0))
    ImageDraw.Draw(shadow).rounded_rectangle((x + 6, y + 16, x + shot_w + 6, y + shot.size[1] + 16), 26, fill=(0, 0, 0, 120))
    canvas = Image.alpha_composite(canvas, shadow.filter(ImageFilter.GaussianBlur(18)))
    frame = rounded(shot, 22)
    canvas.paste(frame, (x, y), frame)
    ImageDraw.Draw(canvas).rounded_rectangle((x, y, x + shot_w, y + shot.size[1]), 22, outline=(255, 255, 255, 60), width=2)
    return canvas.convert("RGB")


if __name__ == "__main__":
    for old in os.listdir(OUT):
        if "_screenshot_" in old:
            os.remove(os.path.join(OUT, old))
    for n, (name, title, subtitle) in enumerate(SHOTS, 1):
        compose(os.path.join(CAPTURES, name + ".png"), title, subtitle).save(f"{OUT}/RD.DependencyInjection_screenshot_{n}.png")
    print("screenshots:", len(SHOTS))
