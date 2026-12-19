"""Generates the IronHawk icon in every size the apps need.
Run: python tools/make_icon.py   (needs Pillow)

A steel-blue tile. In the middle, an ember countdown ring (most of a circle, the way a code's time runs down)
around a white padlock with a steel keyhole.

Writes:
  src/IronHawk.Desktop/Assets/ironhawk.ico + ironhawk.png   (Windows app)
  assets/ironhawk-256.png                                  (README, Bytehawk Studio Launcher)
  mobile/assets/ironhawk.png                               (Android app, in-app logo)
  mobile/android-res/mipmap-*/ic_launcher.png              (Android launcher icon)
"""
from PIL import Image, ImageDraw, ImageFilter
import math
import os

S = 1024
BIG = 4
here = os.path.dirname(os.path.abspath(__file__))
root = os.path.dirname(here)


def lerp(a, b, t):
    t = max(0.0, min(1.0, t))
    return tuple(int(a[i] + (b[i] - a[i]) * t) for i in range(len(a)))


def grad(box, c0, c1, vertical=0.7):
    x0, y0, x1, y1 = box
    w, h = int(x1 - x0), int(y1 - y0)
    small = Image.new("RGBA", (64, 64))
    px = small.load()
    for y in range(64):
        for x in range(64):
            px[x, y] = lerp(c0, c1, x / 63 * (1 - vertical) + y / 63 * vertical)
    g = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    g.paste(small.resize((w, h), Image.BILINEAR), (int(x0), int(y0)))
    return g


def mask_of(draw_fn):
    m = Image.new("L", (S * BIG, S * BIG), 0)
    draw_fn(ImageDraw.Draw(m), BIG)
    return m.resize((S, S), Image.LANCZOS)


def shadow(img, m, color, blur, offset):
    sh = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    sh.paste(color, (0, 0), m)
    img.alpha_composite(sh.filter(ImageFilter.GaussianBlur(blur)), offset)


def build(full_bleed=False):
    img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    tile = [0, 0, S, S] if full_bleed else [96, 96, 928, 928]
    radius = 0 if full_bleed else 196
    tile_mask = mask_of(lambda d, k: d.rounded_rectangle([v * k for v in tile], radius=radius * k, fill=255))
    if not full_bleed:
        shadow(img, mask_of(lambda d, k: d.rounded_rectangle([110 * k, 130 * k, 914 * k, 934 * k], radius=190 * k, fill=255)), (8, 16, 30, 130), 34, (0, 0))
    img.paste(grad(tile, (66, 104, 158, 255), (16, 28, 46, 255)), (0, 0), tile_mask)
    hl = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    ImageDraw.Draw(hl).ellipse([60, -260, 964, 360], fill=(255, 255, 255, 40))
    hl = hl.filter(ImageFilter.GaussianBlur(40))
    img.paste(hl, (0, 0), Image.composite(hl.split()[3], Image.new("L", (S, S), 0), tile_mask))

    cx, cy, R, W = 512, 512, 300, 54
    # ring track
    track = mask_of(lambda d, k: d.ellipse([(cx - R) * k, (cy - R) * k, (cx + R) * k, (cy + R) * k], outline=255, width=W * k))
    img.paste((255, 255, 255, 38), (0, 0), track)
    # ember arc: from the top, clockwise, three quarters of the way round, with round ends
    start, sweep = -90, 280

    def arc(d, k):
        d.arc([(cx - R) * k, (cy - R) * k, (cx + R) * k, (cy + R) * k], start, start + sweep, fill=255, width=W * k)
        for a in (start, start + sweep):
            r = R - W / 2
            x, y = cx + r * math.cos(math.radians(a)), cy + r * math.sin(math.radians(a))
            d.ellipse([(x - W / 2) * k, (y - W / 2) * k, (x + W / 2) * k, (y + W / 2) * k], fill=255)

    arc_mask = mask_of(arc)
    shadow(img, arc_mask, (90, 30, 0, 140), 14, (0, 6))
    img.paste(grad([cx - R, cy - R, cx + R, cy + R], (255, 178, 92, 255), (226, 98, 34, 255), vertical=0.8), (0, 0), arc_mask)

    # padlock: shackle + body
    bw, bh, btop = 250, 196, 520
    def shackle(d, k):
        sw, sh_r = 150, 36
        d.arc([(cx - sw / 2) * k, (btop - 150) * k, (cx + sw / 2) * k, (btop + 10) * k], 180, 360, fill=255, width=sh_r * k)
        d.rectangle([(cx - sw / 2) * k, (btop - 72) * k, (cx - sw / 2 + sh_r) * k, (btop + 10) * k], fill=255)
        d.rectangle([(cx + sw / 2 - sh_r) * k, (btop - 72) * k, (cx + sw / 2) * k, (btop + 10) * k], fill=255)

    body = mask_of(lambda d, k: d.rounded_rectangle([(cx - bw / 2) * k, btop * k, (cx + bw / 2) * k, (btop + bh) * k], radius=40 * k, fill=255))
    sh = mask_of(shackle)
    lock = Image.composite(Image.new("L", (S, S), 255), sh, body)
    shadow(img, lock, (4, 10, 22, 150), 18, (0, 12))
    img.paste(grad([cx - 160, btop - 160, cx + 160, btop + bh], (255, 255, 255, 255), (214, 224, 238, 255), vertical=1.0), (0, 0), lock)

    def keyhole(d, k):
        kr = 30
        ky = btop + 78
        d.ellipse([(cx - kr) * k, (ky - kr) * k, (cx + kr) * k, (ky + kr) * k], fill=255)
        d.polygon([((cx - 16) * k, ky * k), ((cx + 16) * k, ky * k), ((cx + 24) * k, (ky + 70) * k), ((cx - 24) * k, (ky + 70) * k)], fill=255)

    img.paste((30, 52, 84, 255), (0, 0), mask_of(keyhole))
    return img


def main():
    icon = build()
    desk = os.path.join(root, "src", "IronHawk.Desktop", "Assets")
    os.makedirs(desk, exist_ok=True)
    os.makedirs(os.path.join(root, "assets"), exist_ok=True)
    small = icon.resize((256, 256), Image.LANCZOS)
    small.save(os.path.join(desk, "ironhawk.png"))
    small.save(os.path.join(root, "assets", "ironhawk-256.png"))
    icon.save(os.path.join(desk, "ironhawk.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])

    mob = os.path.join(root, "mobile", "assets")
    os.makedirs(mob, exist_ok=True)
    icon.resize((512, 512), Image.LANCZOS).save(os.path.join(mob, "ironhawk.png"))

    # Android launcher: the rounded tile fills the icon (launchers add their own mask).
    launcher = build().crop((96, 96, 928, 928))
    for name, px in {"mdpi": 48, "hdpi": 72, "xhdpi": 96, "xxhdpi": 144, "xxxhdpi": 192}.items():
        d = os.path.join(root, "mobile", "android-res", f"mipmap-{name}")
        os.makedirs(d, exist_ok=True)
        launcher.resize((px, px), Image.LANCZOS).save(os.path.join(d, "ic_launcher.png"))
    print("icons written")


if __name__ == "__main__":
    main()
