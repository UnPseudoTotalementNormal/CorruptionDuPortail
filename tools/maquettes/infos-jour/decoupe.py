"""decoupe.py <captures> <n> : les cartes, les compteurs et les touches d'une capture des rangees (r_noir, r_gris), a leurs places dans le jeu."""
import os, sys
import numpy as np
from PIL import Image, ImageFilter
SRC, N = sys.argv[1].rstrip("/") + "/", int(sys.argv[2])
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "img")
W, H = 1920, 1080
SOUS_LE_REGARD = (2, 11)  # survolees pendant la prise de pres : celles-la viennent de la vue normale
# ScreenRowLayout : hauteur 184, ecart 14/132, 92 % de large au plus, a 1600 x 900
k = 1.2
h = 184 * k; w = h * 6.3 / 8.8; tot = w * (N + (N - 1) * 14 / 132)
if tot > .92 * W: h *= .92 * W / tot; w *= .92 * W / tot; tot = .92 * W
y = H - (22 + 110 + 46) * k - h
n = Image.open(SRC + "r_noir.png").convert("RGB")
cw, ch = 158, 221
f = Image.new("RGB", (cw * N, ch))
for i in range(N):
    x = (W - tot) / 2 + i * w * (1 + 14 / 132)
    f.paste(n.resize((cw, ch), Image.LANCZOS, box=(x, y, x + w, y + h)), (cw * i, 0))
f.save(f"{OUT}/cartes{N}.webp", quality=93)
a, g = np.asarray(n, np.float32), np.asarray(Image.open(SRC + "r_gris.png").convert("RGB"), np.float32)
def nu(x0, y0, x1, y1, nom):
    q, r = a[y0:y1, x0:x1], g[y0:y1, x0:x1]
    d = (r - q).mean(2); fond = np.percentile(d, 97)
    al = np.clip((1 - d / fond) * 1.03 - .03, 0, 1)
    rgb = np.where(al[..., None] > .02, q / np.maximum(al, .02)[..., None], 0)
    if "compteurs" in nom:  # autour du signe et du chiffre, seulement leur ombre : ni la lueur de la lampe ni ses poussieres
        rgb *= np.clip((al - .45) / .25, 0, 1)[..., None]
        yy, xx = np.mgrid[0:al.shape[0], 0:al.shape[1]]
        al = np.clip((al - .14) / .86, 0, 1) * np.clip(np.minimum(np.minimum(xx, al.shape[1] - 1 - xx), np.minimum(yy, al.shape[0] - 1 - yy)) / 9, 0, 1)
        ici = np.zeros(al.shape, np.uint8)
        for ga, dr in ((1220, 1274), (1283, 1342 if N == 8 else 1360), (1369, 1418), (1427, 1453)):
            ici[958 - y0 - 6:1016 - y0 + 6, ga - x0 - 6:dr - x0 + 6] = 255
        al *= np.asarray(Image.fromarray(ici).filter(ImageFilter.GaussianBlur(3)), np.float32) / 255
    Image.fromarray(np.dstack([np.clip(rgb, 0, 255), al * 255]).astype(np.uint8), "RGBA").save(f"{OUT}/{nom}.webp", quality=94, exact=True)
if N == 8:
    nu(4, 10, 164, 104, "touches_haut"); nu(4, 120, 100, 670, "touches")
c = {8: (1210, 940, 1460, 1036), 14: (1210, 940, 1460, 1036)}.get(N)
if c: nu(*c, f"compteurs{N}")
print(os.listdir(OUT), round(w / k), round(h / k))
if os.path.exists(SRC + "gros0.png"):  # la rangee prise de pres, en trois fois : les memes cartes, deux fois plus fines
    G = [Image.open(f"{SRC}gros{i}.png").convert("RGB") for i in range(3)]
    f = Image.new("RGB", (cw * N, ch))
    for i in range(N):
        if i in SOUS_LE_REGARD:
            f.paste(Image.open(f"{OUT}/cartes{N}.webp").crop((cw * i, 0, cw * i + cw, ch)), (cw * i, 0))
            continue
        sx = ((W - tot) / 2 + i * w * (1 + 14 / 132) + w / 2 - W / 2) / (H / 2)
        j = min(range(3), key=lambda q: abs(sx - (-1.1, 0, 1.1)[q]))
        cx, cy = W / 2 + (sx - (-1.1, 0, 1.1)[j]) * H, H / 2
        f.paste(G[j].resize((cw, ch), Image.LANCZOS, box=(cx - w, cy - h, cx + w, cy + h)), (cw * i, 0))
    f.save(f"{OUT}/cartes{N}.webp", quality=93)
