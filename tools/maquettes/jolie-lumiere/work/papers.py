"""Paper, newspaper, polaroid, cobweb and glow textures for the stand-in decor of the lighting studio.
Usage: papers.py <out folder> [<folder of cat portraits rendered by the studio>]"""
import math
import random
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageOps

out = Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True)
portraits = sorted(Path(sys.argv[2]).glob("portrait_*.png")) if len(sys.argv) > 2 else []
rng = random.Random(7)
nrng = np.random.default_rng(7)


def noise(w, h, cell):
    small = nrng.random((max(2, h // cell + 2), max(2, w // cell + 2))) * 255
    return np.asarray(Image.fromarray(small.astype(np.uint8)).resize((w, h), Image.BICUBIC)).astype(np.float32) / 255


def paper(w, h, tone=(226, 208, 172), stain=.25):
    a = np.ones((h, w, 3), np.float32) * np.array(tone, np.float32)
    n = noise(w, h, 90) * .55 + noise(w, h, 22) * .3 + noise(w, h, 5) * .15
    a *= (1 - stain * .5 + stain * n)[..., None]
    y, x = np.mgrid[0:h, 0:w]
    edge = np.minimum(np.minimum(x, w - x) / w, np.minimum(y, h - y) / h)
    a *= (0.72 + 0.28 * np.clip(edge * 14 + noise(w, h, 12) * .5, 0, 1))[..., None]
    return Image.fromarray(np.clip(a, 0, 255).astype(np.uint8))


def lines(d, x0, y0, x1, y1, step, ink, ragged=.25, thick=2):
    y = y0
    while y < y1:
        x = x0
        end = x1 - rng.random() * ragged * (x1 - x0) * (rng.random() < .35)
        while x < end:
            w = rng.randint(8, 46)
            c = tuple(int(v + rng.randint(-14, 14)) for v in ink)
            d.line([x, y + rng.random() * 1.2, min(x + w, end), y + rng.random() * 1.2], fill=c, width=thick)
            x += w + rng.randint(5, 11)
        y += step


def typed(name, seed):
    rng.seed(seed)
    im = paper(512, 724, (228, 212, 178)); d = ImageDraw.Draw(im)
    d.rectangle([54, 56, 250, 70], fill=(60, 48, 40))
    lines(d, 54, 104, 458, 150, 17, (74, 60, 50))
    lines(d, 54, 190, 458, 470, 17, (74, 60, 50))
    for _ in range(4):
        y = 190 + 17 * rng.randint(0, 15)
        x = rng.randint(60, 260)
        d.rectangle([x, y - 6, x + rng.randint(70, 190), y + 7], fill=(20, 16, 14))
    lines(d, 54, 520, 400, 610, 17, (74, 60, 50))
    if seed % 2:
        s = Image.new("RGBA", (190, 80), (0, 0, 0, 0)); sd = ImageDraw.Draw(s)
        sd.rectangle([4, 4, 186, 76], outline=(150, 20, 14, 210), width=6)
        for k in range(5):
            sd.rectangle([20 + k * 31, 26, 42 + k * 31, 54], fill=(150, 20, 14, 190))
        s = s.rotate(rng.randint(-24, 24), expand=True)
        im.paste(s, (250, 590), s)
    im.save(out / name)


def newspaper(name, seed):
    rng.seed(seed)
    im = paper(640, 860, (206, 192, 160), .35); d = ImageDraw.Draw(im)
    d.rectangle([40, 40, 600, 92], fill=(44, 38, 32))
    d.line([40, 108, 600, 108], fill=(60, 52, 44), width=3)
    for col in range(3):
        x0 = 40 + col * 190
        top = 130 if col else 330
        d.rectangle([x0, top, x0 + 160, top + 18], fill=(60, 52, 44))
        lines(d, x0, top + 34, x0 + 172, 820, 11, (90, 80, 68), .1, 2)
    d.rectangle([40, 130, 212, 312], fill=(82, 74, 64))
    if portraits:
        p = ImageOps.grayscale(Image.open(portraits[seed % len(portraits)]).convert("RGB")).resize((172, 182))
        im.paste(ImageOps.colorize(ImageOps.autocontrast(p), (30, 26, 22), (190, 176, 148)), (40, 130))
    im.save(out / name)


def polaroid(name, i):
    im = paper(300, 350, (232, 224, 204), .18)
    inner = Image.new("RGB", (252, 252), (58, 46, 38))
    if portraits:
        p = Image.open(portraits[i % len(portraits)]).convert("RGB").resize((252, 252), Image.LANCZOS)
        g = ImageOps.autocontrast(ImageOps.grayscale(p), cutoff=1)
        inner = ImageOps.colorize(g, (26, 18, 14), (214, 186, 146), mid=(112, 86, 64))
    inner = inner.filter(ImageFilter.GaussianBlur(.6))
    im.paste(inner, (24, 24))
    d = ImageDraw.Draw(im)
    lines(d, 60, 306, 240, 312, 20, (70, 50, 46), .5, 3)
    if i in (1, 4):
        d.line([40, 40, 262, 262], fill=(150, 16, 12), width=9); d.line([262, 40, 40, 262], fill=(150, 16, 12), width=9)
    im.save(out / name)


def sketch(name, seed):
    rng.seed(seed)
    im = paper(512, 640, (220, 204, 172), .3); d = ImageDraw.Draw(im)
    ink = (66, 46, 38)
    cx, cy, r = 256, 330, 128
    for k in range(3):
        o = lambda: rng.randint(-5, 5)
        d.ellipse([cx - r + o(), cy - r * .86 + o(), cx + r + o(), cy + r * .86 + o()], outline=ink, width=3)
        for s in (-1, 1):
            d.line([cx + s * 112 + o(), cy - 52 + o(), cx + s * 104 + o(), cy - 208 + o()], fill=ink, width=3)
            d.line([cx + s * 104 + o(), cy - 208 + o(), cx + s * 34 + o(), cy - 108 + o()], fill=ink, width=3)
            d.ellipse([cx + s * 54 - 26 + o(), cy - 26 + o(), cx + s * 54 + 26 + o(), cy + 26 + o()], outline=ink, width=3)
    d.ellipse([cx - 60, cy - 100, cx + 60, cy - 60], outline=(150, 20, 14), width=6)
    lines(d, 60, 520, 440, 590, 19, ink, .5, 3)
    im.save(out / name)


def cobweb(name, seed, corner=True):
    rng.seed(seed)
    s = 1024
    im = Image.new("L", (s, s), 0); d = ImageDraw.Draw(im)
    threads = [math.radians(a + rng.uniform(-3, 3)) for a in range(0, 91, 10)]
    ends = []
    for a in threads:
        length = s * rng.uniform(.72, .99)
        ends.append((a, length))
        d.line([0, 0, math.cos(a) * length, math.sin(a) * length], fill=190, width=3)
    for ring in range(3, 22):
        rr = ring * s / 23 * rng.uniform(.97, 1.03)
        for (a, la), (b, lb) in zip(ends, ends[1:]):
            if rr > min(la, lb) or rng.random() < .08:
                continue
            p0 = (math.cos(a) * rr, math.sin(a) * rr); p2 = (math.cos(b) * rr, math.sin(b) * rr)
            m = (a + b) / 2; p1 = (math.cos(m) * rr * .86, math.sin(m) * rr * .86)
            pts = [((1 - t) ** 2 * p0[0] + 2 * t * (1 - t) * p1[0] + t * t * p2[0], (1 - t) ** 2 * p0[1] + 2 * t * (1 - t) * p1[1] + t * t * p2[1]) for t in np.linspace(0, 1, 9)]
            d.line(pts, fill=rng.randint(70, 150), width=2)
    im = im.filter(ImageFilter.GaussianBlur(.8))
    y, x = np.mgrid[0:s, 0:s]
    fade = np.clip(1.25 - np.hypot(x, y) / s, 0, 1)
    a = (np.asarray(im) * fade).astype(np.uint8)
    white = np.full((s, s), 255, np.uint8)
    Image.fromarray(np.dstack([white, white, white, a]), "RGBA").save(out / name)


def edges(name):
    """The side of a pile: hundreds of page edges, some darker (folders), wavy."""
    h, w = 1024, 512
    rows = nrng.random(h) * .34 + .66
    for y in nrng.integers(0, h, 60):
        rows[y:y + nrng.integers(2, 6)] *= nrng.uniform(.3, .75)
    a = np.repeat(rows[:, None], w, 1)
    shift = np.interp(np.arange(w), np.linspace(0, w, 18), nrng.random(18) * 7).astype(int)
    for x in range(w):
        a[:, x] = np.roll(a[:, x], shift[x])
    a *= .86 + .28 * noise(w, h, 40)
    tone = np.array((226, 206, 168), np.float32)
    Image.fromarray(np.clip(a[..., None] * tone, 0, 255).astype(np.uint8)).save(out / name)


# The lamp's enamel inside: bright by the bulb (v = 1), dim at the rim (v = 0).
ramp = np.linspace(1, 0, 256)[:, None].repeat(64, 1)
Image.fromarray((255 * (.16 + .84 * ramp ** 1.8)).astype(np.uint8)).convert("RGB").save(out / "lamp.png")
edges("edges.png")
for i in range(4):
    typed(f"typed_{i}.png", 10 + i)
for i in range(2):
    newspaper(f"news_{i}.png", 30 + i)
for i in range(6):
    polaroid(f"photo_{i}.png", i)
sketch("sketch_0.png", 50)
cobweb("web_0.png", 60); cobweb("web_1.png", 61)
print(len(list(out.glob("*.png"))), "textures")
