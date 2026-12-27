"""Second half of the page's art: the plates and cats rendered by unity/Choix.cs, and the masks."""
import os, sys
import numpy as np
from PIL import Image, ImageFilter
D = os.path.dirname(os.path.abspath(__file__)); W, O = D + "/work/", D + "/img/"
R = os.path.abspath(D + "/../../..") + "/Assets/Art/Sprites/"
rng = np.random.default_rng(11)
def blur(a, r): return np.asarray(Image.fromarray(np.clip(a * 255, 0, 255).astype("uint8")).filter(ImageFilter.GaussianBlur(r)), float) / 255

def plates():
    for n in ("table_allumee", "table_nuit", "table_pres"):
        if os.path.exists(W + n + ".png"): Image.open(W + n + ".png").convert("RGB").save(O + n + ".webp", quality=88, method=6)

def cats():
    for i in range(8):
        lit, dark, b, w = (np.asarray(Image.open(W + f"chat{i}_{k}.png").convert("RGB"), float) / 255 for k in ("lit", "nuit", "b", "w"))
        lin = lambda v: v ** 2.2
        a = np.clip(1 - (lin(w) - lin(b)).mean(-1), 0, 1)
        a = np.maximum(a, np.clip(lit.max(-1) * 1.6 - .1, 0, 1))          # the glow around the eyes stays
        lit = np.clip(lit * 1.12, 0, 1)
        for n, im in (("lit", lit), ("nuit", dark)):
            Image.fromarray((np.dstack([im, a]) * 255).astype("uint8")).resize((560, 560), Image.LANCZOS).save(O + f"chat{i}_{n}.webp", quality=84, method=6)

def masks():
    n = 512                                                              # chalk grain, tiles
    g = rng.random((n, n)); g = np.tile(g, (3, 3)); g = blur(g, 1.0)[n:2 * n, n:2 * n]
    g = np.clip((g - g.mean()) / g.std() * .34 + .78, 0, 1)
    im = np.zeros((n, n, 4), "uint8"); im[..., :3] = 255; im[..., 3] = (g * 255).astype("uint8"); Image.fromarray(im).save(O + "grain.webp", quality=70)
    w, h = 900, 900                                                      # a painting's edge: wide brush strokes, full on the left
    m = np.zeros((h, w)); X = np.arange(w)[None, :] / w; Y = np.arange(h)[:, None]
    for _ in range(64):
        s = rng.uniform(26, 74); c = rng.uniform(-20, h + 20); end = rng.uniform(.68, .93); tilt = rng.uniform(-.05, .05)
        y = (Y - c - (X - .6) * w * tilt) / s
        tip = end + .035 * np.sqrt(np.clip(1 - y * y, 0, 1)) - .03
        body = np.clip((1 - np.abs(y)) * s / 3.5, 0, 1) * np.clip((tip - X) * w / 5, 0, 1)
        hair = np.interp(np.arange(h), np.arange(0, h, 3), rng.random(len(np.arange(0, h, 3))))[:, None]
        dry = np.clip((hair - (X - end + .17) * 5.5 + .55) * 4, 0, 1)
        m = np.maximum(m, body * np.where(X > end - .17, dry, 1))
    m = np.maximum(m, np.clip((.62 - X) * 60, 0, 1)); m = blur(m, .9)
    im = np.zeros((h, w, 4), "uint8"); im[..., 3] = (np.clip(m, 0, 1) * 255).astype("uint8"); Image.fromarray(im).save(O + "pinceau.webp", quality=80)
    c = Image.open(R + "ChainedOverlay.png").convert("RGBA"); c.thumbnail((420, 600)); c.save(O + "chaines.webp", quality=84)

for f in (sys.argv[1:] or ["plates", "cats", "masks"]): globals()[f]()
print(sum(os.path.getsize(O + f) for f in os.listdir(O)) // 1024, "Ko")
