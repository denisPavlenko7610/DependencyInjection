# YouTube-ready trailer: title card + the raw showcase recording (Captures/Video/tour.mp4) with captions + end card.
# Output: Media/RD.DependencyInjection_trailer.mp4 (1080p60, H.264, silent).
# Record the raw video first (Tools/RD/Showcase/Build Capture Player), then run
#   Build/Showcase/RDDIShowcase.exe -screen-width 1920 -screen-height 1080 -screen-fullscreen 0 -no-flip
#       -showcase-record AssetStore/Captures/Video/tour.mp4 -ffmpeg <ffmpeg.exe>
# Usage: python make_video.py   (needs ffmpeg on PATH)
import os, subprocess, tempfile
from PIL import ImageDraw
_here = os.path.dirname(os.path.abspath(__file__))
_src = open(os.path.join(_here, "make_art.py"), encoding="utf8").read()
exec(_src[:_src.index("def make(")])  # gradient(), font(), glyph_di()
MEDIA = os.path.join(_here, "Media")
RAW = os.path.join(_here, "Captures", "Video", "tour.mp4")
OUT = os.path.join(MEDIA, "RD.DependencyInjection_trailer.mp4")
C1, C2 = (222, 98, 52), (104, 34, 104)
W, H = 1920, 1080
# (start, end) of each showcase page in the raw tour, see ShowcaseDirector.Script().
CAPTIONS = [
    (0.0, 9.1, "Fails fast, explains why"),
    (9.1, 18.7, "Three steps to running game code"),
    (18.7, 27.8, "Everything you expect, plus a captive lifetime check"),
    (27.8, 38.9, "Real scopes that own what they create"),
    (38.9, 50.0, "Errors with the full path and a fix"),
    (50.0, 58.0, "Measured live: cached resolves under a microsecond"),
]


def centered(d, y, text, f, fill):
    d.text(((W - d.textlength(text, font=f)) / 2, y), text, font=f, fill=fill)


def intro(path):
    im = gradient(W, H, C1, C2); d = ImageDraw.Draw(im)
    glyph_di(d, (W // 2 - 110, 170, W // 2 + 110, 360), (255, 255, 255))
    centered(d, 400, "RD DI", font(150), (255, 255, 255))
    centered(d, 590, "Scoped dependency injection for Unity 6", font(52, False), (255, 238, 230))
    centered(d, 720, "Fails fast  ·  Live scope inspector  ·  Full C# source", font(40, False), (255, 222, 210))
    im.save(path)


def outro(path):
    im = gradient(W, H, C1, C2); d = ImageDraw.Draw(im)
    centered(d, 330, "RD DI", font(130), (255, 255, 255))
    centered(d, 500, "On the Unity Asset Store", font(60, False), (255, 238, 230))
    centered(d, 620, "Scopes  ·  entry points  ·  clear diagnostics  ·  full source", font(40, False), (255, 222, 210))
    im.save(path)


def esc(text):
    return text.replace(":", "\\:").replace("'", "").replace(",", "\\,")


def main():
    tmp = tempfile.mkdtemp()
    a, b = os.path.join(tmp, "intro.png"), os.path.join(tmp, "outro.png")
    intro(a); outro(b)
    fnt = "C\\:/Windows/Fonts/segoeuib.ttf"
    draw = []
    for start, end, text in CAPTIONS:
        t0, t1 = start + 0.8, end - 0.3
        draw.append(
            f"drawtext=fontfile='{fnt}':text='{esc(text)}':fontsize=34:fontcolor=white:box=1:boxcolor=0x0b1020@0.85:"
            f"boxborderw=22:x=w-text_w-60:y=48:enable='between(t,{t0},{t1})'")
    cap = ",".join(draw)
    total_main = CAPTIONS[-1][1]
    graph = (
        f"[0:v]scale={W}:{H},fps=60,format=yuv420p,fade=t=out:st=2.5:d=0.5[v0];"
        f"[1:v]scale={W}:{H},fps=60,format=yuv420p,trim=0:{total_main},setpts=PTS-STARTPTS,{cap},"
        f"fade=t=in:st=0:d=0.5,fade=t=out:st={total_main - 0.5}:d=0.5[v1];"
        f"[2:v]scale={W}:{H},fps=60,format=yuv420p,fade=t=in:st=0:d=0.5,fade=t=out:st=3.5:d=0.5[v2];"
        "[v0][v1][v2]concat=n=3:v=1:a=0[v]")
    subprocess.run(["ffmpeg", "-y", "-loglevel", "error",
                    "-loop", "1", "-t", "3", "-i", a, "-i", RAW, "-loop", "1", "-t", "4", "-i", b,
                    "-filter_complex", graph, "-map", "[v]", "-c:v", "libx264", "-preset", "slow", "-crf", "17",
                    "-pix_fmt", "yuv420p", "-movflags", "+faststart", OUT], check=True)
    print(OUT)


if __name__ == "__main__":
    main()
