"""fonds.py <captures> <n> : d'une partie tenue le jour (banc gfx-live), le panorama de la piece et les rangees decoupees.
captures/p_<lacet>_<tangage>.png : la piece nue, 6 lacets x 3 tangages ; r_noir.png et r_gris.png : les rangees seules, sur fond noir puis gris.
Sort img/pano<n>.webp (equirectangulaire, 200 x 90 degres) et img/r<n>.webp (rangees, touches et chat, avec leur transparence)."""
import os
import sys

import numpy as np
from PIL import Image

SRC, N = sys.argv[1].rstrip("/\\") + "/", sys.argv[2]
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "img")
os.makedirs(OUT, exist_ok=True)
W, H = 1920, 1080
F = H / 2 / np.tan(np.radians(54.5) / 2)  # le champ de la vue assise : 54,5 degres en hauteur
YAWS, PITCHES = (-75, -45, -15, 15, 45, 75), (-20, 0, 26)
LACET, HAUT, BAS = 104, -42, 50  # etendue du panorama, en degres (bas = positif)
PX = 18.3  # pixels par degre : la finesse du centre de la capture


def charge(y, p):
    im = np.array(Image.open(f"{SRC}p_{y}_{p}.png").convert("RGB"), np.float32)
    if abs(y) == 75 or (y == -45 and p != 0):  # « Maintenir : voter » s'affiche sur le chat vise : ces lignes se refont depuis celles d'autour
        t = np.linspace(0, 1, 40)[:, None, None]
        im[592:632, 850:1070] = im[590:592, 850:1070].mean(0)[None] * (1 - t) + im[632:634, 850:1070].mean(0)[None] * t
    return im


def pano():
    w, h = round(2 * LACET * PX), round((BAS - HAUT) * PX)
    lon = np.radians(np.linspace(-LACET, LACET, w, dtype=np.float32))[None, :]
    lat = np.radians(np.linspace(HAUT, BAS, h, dtype=np.float32))[:, None]
    X, Y, Z = np.cos(lat) * np.sin(lon), np.sin(lat) * np.ones_like(lon), np.cos(lat) * np.cos(lon)  # Y vers le bas
    total, poids = np.zeros((h, w, 3), np.float32), np.zeros((h, w), np.float32)
    for p in PITCHES:
        for y in YAWS:
            a, b = np.radians(y), np.radians(p)
            x1, z1 = X * np.cos(a) - Z * np.sin(a), X * np.sin(a) + Z * np.cos(a)
            y2, z2 = Y * np.cos(b) - z1 * np.sin(b), Y * np.sin(b) + z1 * np.cos(b)
            ok = z2 > .2
            u, v = np.where(ok, F * x1 / np.where(ok, z2, 1) + W / 2, -1), np.where(ok, F * y2 / np.where(ok, z2, 1) + H / 2, -1)
            # ni les lettres des touches (a gauche), ni « Development Build » (en bas a droite)
            ok &= (u > 1) & (u < W - 2) & (v > 1) & (v < H - 26) & ~((u < 165) & (v < 700))
            # chaque vue sert surtout pres de son centre : la couture est courte
            ecart = np.maximum(np.abs(u - W / 2) / (W / 2), np.abs(v - H / 2) / (H / 2) * .92)
            k = np.where(ok, np.clip(1.02 - ecart, 0, 1) ** 28 + 1e-9, 0)
            im = charge(y, p)
            ui, vi = np.clip(u, 0, W - 2), np.clip(v, 0, H - 2)
            u0, v0 = ui.astype(np.int32), vi.astype(np.int32)
            du, dv = (ui - u0)[..., None], (vi - v0)[..., None]
            px = (im[v0, u0] * (1 - du) + im[v0, u0 + 1] * du) * (1 - dv) + (im[v0 + 1, u0] * (1 - du) + im[v0 + 1, u0 + 1] * du) * dv
            total += px * k[..., None]
            poids += k
    im = total / np.maximum(poids, 1e-12)[..., None]
    Image.fromarray(np.clip(im, 0, 255).astype(np.uint8)).save(f"{OUT}/pano{N}.webp", quality=84, method=5)
    print("pano", w, h, os.path.getsize(f"{OUT}/pano{N}.webp") // 1024, "Ko, trous", int((poids < 1e-10).sum()))


def rangees():
    n = np.asarray(Image.open(SRC + "r_noir.png").convert("RGB"), np.float32)
    g = np.asarray(Image.open(SRC + "r_gris.png").convert("RGB"), np.float32)
    # le vignettage assombrit le fond gris vers les bords : son niveau se lit la ou il n'y a rien
    d = (g - n).mean(axis=2)
    yy, xx = np.mgrid[0:H, 0:W]
    r2 = ((xx - W / 2) / W) ** 2 + ((yy - H / 2) / H) ** 2
    vide = np.zeros((H, W), bool)
    vide[130:560:7, 200:1900:9] = True
    A = np.stack([np.ones(vide.sum()), r2[vide], r2[vide] ** 2], 1)
    c, *_ = np.linalg.lstsq(A, d[vide], rcond=None)
    fond = c[0] + c[1] * r2 + c[2] * r2 ** 2
    a = np.clip(1 - d / fond, 0, 1)
    a = np.where(a < .02, 0, a)
    rgb = np.where(a[..., None] > .02, n / np.maximum(a, .02)[..., None], 0)
    out = np.dstack([np.clip(rgb, 0, 255), a * 255]).astype(np.uint8)
    Image.fromarray(out, "RGBA").save(f"{OUT}/r{N}.webp", quality=92, method=5, exact=False)
    print("rangees", os.path.getsize(f"{OUT}/r{N}.webp") // 1024, "Ko, fond", round(float(c[0]), 1))


if 'pano' in sys.argv[3:] or len(sys.argv) < 4:
    pano()
if 'rangees' in sys.argv[3:] or len(sys.argv) < 4:
    rangees()
