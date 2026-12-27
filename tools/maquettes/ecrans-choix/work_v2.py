"""Art of v2 (the fan stays): each role's own colour, the gilded frame, the burning cards, dark paper."""
import colorsys, json, math, os, sys
import numpy as np
from PIL import Image, ImageDraw, ImageFilter
D = os.path.dirname(os.path.abspath(__file__)); O = D + "/img/"
rng = np.random.default_rng(5)
def blur(a, r): return np.asarray(Image.fromarray(np.clip(a * 255, 0, 255).astype("uint8")).filter(ImageFilter.GaussianBlur(r)), float) / 255
def noise(w, h, s):
    n = rng.random((max(2, int(h / s) + 2), max(2, int(w / s) + 2)))
    return np.asarray(Image.fromarray((n * 255).astype("uint8")).resize((w, h), Image.BICUBIC), float) / 255

def couleurs():
    out = {}
    for f in sorted(os.listdir(O)):
        if not f.startswith("r_"): continue
        a = np.asarray(Image.open(O + f).convert("RGB").resize((60, 80)), float).reshape(-1, 3) / 255
        hsv = np.array([colorsys.rgb_to_hsv(*p) for p in a]); w = (hsv[:, 1] ** 1.5) * hsv[:, 2]
        h = np.histogram(hsv[:, 0], bins=18, range=(0, 1), weights=w)[0]; h = h + .5 * (np.roll(h, 1) + np.roll(h, -1)); k = h.argmax()
        near = np.abs((hsv[:, 0] - (k + .5) / 18 + .5) % 1 - .5) < .06
        z = np.sum(np.exp(2j * np.pi * hsv[near, 0]) * (w[near] + 1e-6)); hue = (np.angle(z) / (2 * np.pi)) % 1;   # reds sit on both ends of the wheel
        sat = min(.85, np.average(hsv[near, 1], weights=w[near] + 1e-6) * 1.05)
        out[f[2:-5]] = [int(c * 255) for c in colorsys.hsv_to_rgb(hue, sat if w.sum() > 60 else sat * .5, 1)]
    open(D + "/v2-couleurs.js", "w", encoding="utf-8", newline="\n").write("window.COULEURS = " + json.dumps(out) + ";\n"); print(out)

def cadre(nu=False):
    s = 2; w, h = 540 * s, 756 * s; im = Image.new("L", (w, h), 0); d = ImageDraw.Draw(im)
    def rr(m, r, t): d.rounded_rectangle((m, m, w - m, h - m), r, outline=255, width=t)
    rr(13 * s, 20 * s, 5 * s); rr(23 * s, 13 * s, 2 * s)
    if not nu: d.line((26 * s, 98 * s, w - 26 * s, 98 * s), fill=255, width=4 * s); d.line((26 * s, 105 * s, w - 26 * s, 105 * s), fill=255, width=2 * s)
    def coin(cx, cy, sx, sy):                                              # a corner: three leaves and a pearl
        for r0, a0, a1, t in ((46, 0, 90, 4), (30, 0, 90, 3)):
            p = [(cx + sx * r0 * s * math.cos(math.radians(a)), cy + sy * r0 * s * math.sin(math.radians(a))) for a in range(a0, a1 + 1, 3)]; d.line(p, fill=255, width=t * s, joint="curve")
        for a in (20, 45, 70):
            x, y = cx + sx * 58 * s * math.cos(math.radians(a)), cy + sy * 58 * s * math.sin(math.radians(a)); r = (6 if a == 45 else 4) * s; d.ellipse((x - r, y - r, x + r, y + r), fill=255)
        d.ellipse((cx + sx * 15 * s - 6 * s, cy + sy * 15 * s - 6 * s, cx + sx * 15 * s + 6 * s, cy + sy * 15 * s + 6 * s), fill=255)
    coin(24 * s, h - 24 * s, 1, -1); coin(w - 24 * s, h - 24 * s, -1, -1)
    for x in (24 * s, w - 24 * s):
        for k in range(5): y = h * .5 + (k - 2) * 20 * s; r = (7 - abs(k - 2) * 2) * s; d.polygon(((x, y - r * 1.3), (x + r, y), (x, y + r * 1.3), (x - r, y)), fill=255)
    a = np.asarray(im.resize((540, 756), Image.LANCZOS), float) / 255
    relief = blur(a, 1.2); gy, gx = np.gradient(relief); light = np.clip(.62 - (gx + gy) * 2.6, .2, 1.25)
    band = .5 + .5 * np.sin((np.arange(540)[None, :] * .9 + np.arange(756)[:, None]) * .019)
    v = light * (.72 + .28 * band) * (.9 + .2 * noise(540, 756, 7)); c = np.clip(v[..., None] * np.array([255, 205, 112]), 0, 255)
    Image.fromarray(np.dstack([c, a * 255]).astype("uint8")).save(O + ("cadre_nu.webp" if nu else "cadre_or.webp"), quality=88)
    if not nu: cadre(True)                                                   # the same without the line under the name (N1, N2)

def brule():
    n, w, h = 14, 180, 252; sheet = np.zeros((h, w * n, 4), "uint8"); ember = np.zeros((h, w * n, 4), "uint8")
    y, x = np.mgrid[0:h, 0:w]; edge = np.minimum.reduce([x, w - 1 - x, (h - 1 - y) * .8, y * 1.3]) / (w / 2)
    f = .55 * edge + .3 * noise(w, h, 34) + .2 * noise(w, h, 13) + .08 * noise(w, h, 5); f = (f - f.min()) / (f.max() - f.min())
    for k in range(n):
        t = k / (n - 1) * 1.12 - .04; m = np.clip((f - t) * 26, 0, 1); e = np.clip(1 - np.abs(f - t - .03) * 17, 0, 1) if 0 < k < n - 1 else np.zeros_like(f)
        s = slice(k * w, (k + 1) * w); sheet[:, s, 3] = (m * 255).astype("uint8")
        ember[:, s, 0] = 255; ember[:, s, 1] = (90 + 150 * e ** 2).astype("uint8"); ember[:, s, 2] = (20 + 90 * e ** 4).astype("uint8"); ember[:, s, 3] = (e * m.clip(.0, 1) ** .3 * 255).astype("uint8")
    Image.fromarray(sheet).save(O + "brule.webp", quality=80); Image.fromarray(ember).save(O + "braises.webp", quality=80)

VISAGE = dict(gardien=.3, dryade=.36, gloubi=.25, luma=.42, messager=.62, orpheline=.52, repenti=.34, robot=.2, techno=.22, uges=.24, incomplet=.22, nara=.28, origine=.3, geolier=.22, chasseuse=.3, vahal=.2, abyss=.34)
def univers():
    """The drawing that fills the room (E3): cut around the face, which lands a third of the way down."""
    sys.argv = ["", "rien"]; sys.path.insert(0, D)
    src = open(D + "/work_art.py", encoding="utf-8").read(); ns = {"__file__": D + "/work_art.py"}; exec(src[:src.index("def roles")], ns)
    for k, f in ns["ROLES"].items():
        i = Image.open(ns["S"] + "Portraits/" + f); i.draft("RGB", (1500, 1500)); i = i.convert("RGB"); w, h = i.size; r = .74
        x0, y0, cw, ch = ((w - int(h * r)) // 2, 0, int(h * r), h) if w / h > r else (0, int((h - w / r) * .12), w, int(w / r))
        wide = min(w, int(cw * 1.29)); high = int(wide / 1.29); y = max(0, min(h - high, int(y0 + VISAGE[k] * ch - .36 * high))); x = max(0, (w - wide) // 2)
        i.crop((x, y, x + wide, min(h, y + high))).resize((1240, 960), Image.LANCZOS).save(O + f"u_{k}.webp", quality=74, method=6)

for f in (sys.argv[1:] or ["couleurs", "cadre", "brule", "univers"]): globals()[f]()
