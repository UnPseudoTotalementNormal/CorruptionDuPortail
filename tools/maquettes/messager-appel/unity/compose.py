# compose.py <dossier des images> <video.mp4> <crop x,y,w,h | tout> <premiere seconde> <images/s> <decroche> <fin> [bout] [messager] [still=t:fichier.jpg …]
# Pose l'interface du jeu (vraies captures de nuit) sur les images filmees dans la vraie scene (Phone.Film) : pseudos, cartes, fiche, chat,
# micro, phrase, patte. Le gueridon et tout ce qui a bouge viennent du film.
import glob
import math
import os
import subprocess
import sys
from concurrent.futures import ThreadPoolExecutor

import cv2
import numpy as np
from PIL import Image, ImageDraw, ImageFont

ICI = os.path.dirname(os.path.abspath(__file__))
IMG = os.path.join(ICI, "..", "img")
FONTS = os.path.join(ICI, "..", "..", "fonts")
src, out, crop, t0, fps, pris, fin = sys.argv[1], sys.argv[2], sys.argv[3], *map(float, sys.argv[4:8])
opts = sys.argv[8:]
bout, mess = "bout" in opts, "messager" in opts
stills = {round((float(o[6:].split(":")[0]) - t0) * fps): o[6:].split(":", 1)[1] for o in opts if o.startswith("still=")}
files = sorted(glob.glob(os.path.join(src, "*.jpg")))


def load(n):
    return np.asarray(Image.open(os.path.join(IMG, n + ".webp")).convert("RGB"), np.float32)


def names(a):
    if not bout:
        return a
    im = Image.fromarray(a.astype(np.uint8))
    f = ImageFont.truetype(os.path.join(FONTS, "LiberationSans.ttf"), 44)
    big = Image.new("RGBA", (6400, 3600))
    d = ImageDraw.Draw(big)
    for x, n in ((547, "Alex"), (1065, "Wouh")):
        d.rectangle([(x + 5) * 4, 294 * 4, (x + 98) * 4, 307 * 4], fill=(4, 4, 6, 255))
        d.text(((x + 14) * 4, 294.6 * 4), n, font=f, fill=(112, 124, 156, 255), stroke_width=1, stroke_fill=(112, 124, 156, 255))
    big = big.resize((1600, 900), Image.LANCZOS)
    im.paste(big, (0, 0), big)
    return np.asarray(im, np.float32)


avant, apres = (load("mess_eveil"), load("mess_dors")) if mess else (names(load("calme")), names(load("lie")))
yy, xx = np.mgrid[0:900, 0:1600].astype(np.float32)
gueridon = np.clip((np.hypot(xx - 155, yy - 657) - 128) / 6, 0, 1)[..., None]   # 0 sur le gueridon et ce qu'il porte
sac = np.clip((np.hypot((xx - 60) / 1.25, yy - 610) - 56) / 6, 0, 1)[..., None]  # la bretelle depasse
hors = np.minimum(gueridon, sac)
droite = np.clip((xx - 323) / 3, 0, 1)[..., None]
repos = cv2.imread(files[0])[..., ::-1].astype(np.float32)
micro = Image.open(os.path.join(IMG, "micro.png")).convert("RGBA").resize((52, 52))
patte = Image.open(os.path.join(IMG, "patte.webp")).convert("RGBA").resize((46, 48), Image.LANCZOS)
garamond = ImageFont.truetype(os.path.join(FONTS, "EBGaramond-Regular.ttf"), 20)
italique = os.path.join(FONTS, "IMFellEnglish-Italic.ttf")
phrase = ImageFont.truetype(italique, 19)


def pas(t, a, d):
    x = min(1, max(0, (t - a) / d))
    return x * x * (3 - 2 * x)


def voix(s):
    p = min(1, max(0, 4 * math.sin(s * 1.15 + .4) + 1.6))
    return p * min(1, max(0, .25 + .55 * abs(math.sin(s * 8.3)) * (.6 + .4 * math.sin(s * 3.1)) + .2 * math.sin(s * 19)))


def interface(t):
    im = Image.new("RGBA", (1600, 900))
    d = ImageDraw.Draw(im)
    v = voix(t + 1.1) if pris + 1.1 < t < fin - 1.1 else 0
    x = (1065 if bout else 547) + 47
    if v > .03:
        m = Image.new("RGBA", (120, 60))
        blanc = Image.new("RGBA", (52, 52), (230, 226, 216, 255))
        m.paste(blanc, (0, 4), micro)
        dm = ImageDraw.Draw(m)
        for k, (a, r) in enumerate(((min(1, v * 3), 13), (min(1, max(0, v * 2.4 - .7)), 21))):
            dm.arc([44 - r + 6, 26 - r, 44 + r + 6, 26 + r], -48, 48, fill=(230, 226, 216, int(255 * a)), width=5)
        im.alpha_composite(m.resize((30, 15), Image.LANCZOS), (x, 294))
    a = pas(t, pris + .7, .5) * (1 - pas(t, fin - .2, .6))
    if a > 0:
        lignes = ("Vous êtes en correspondance avec Poyo.",) if mess else ("Vous êtes en correspondance", "avec le Messager, Wouh.")
        for i, l in enumerate(lignes):
            y = 838 - 23 * (len(lignes) - i)
            d.text((17, y + 1), l, font=phrase, fill=(0, 0, 0, int(230 * a)), stroke_width=2, stroke_fill=(0, 0, 0, int(150 * a)))
            d.text((16, y), l, font=phrase, fill=(240, 180, 154, int(255 * a)))
    if pris < 90 and not mess:
        a = pas(t, pris - 1.4, .25) * (1 - pas(t, pris + 1.1, .3))
        if a > 0:
            q, r = 1 - pas(t, pris - 1.3, 1), pas(t, pris + .5, .9)
            p = patte.copy()
            k = 1 - .14 * max(0, 1 - abs(t - pris) / .13)
            p = p.resize((round(46 * k), round(48 * k)), Image.LANCZOS)
            p.putalpha(p.getchannel("A").point(lambda z: int(z * a)))
            im.alpha_composite(p, (round(208 + q * 240 + r * 190), round(486 + q * 90 + r * 120)))
    return im


def image(i, f):
    t = t0 + i / fps
    film = cv2.imread(f)[..., ::-1].astype(np.float32)
    k = pas(t, 2.7, .9) if mess else pas(t, pris, .5) * (1 - pas(t, fin, .5))
    ecran = avant + (apres - avant) * k
    # ce que le film a change depuis le repos (la sous-table, sa lumiere, le fil) passe tel quel ; le reste garde l'interface
    m = np.clip((np.abs(film - repos).max(axis=2) - 9) / 16, 0, 1)
    m = cv2.morphologyEx(m, cv2.MORPH_CLOSE, np.ones((17, 17), np.uint8))
    m = cv2.GaussianBlur(m, (0, 0), 1.6)[..., None]
    # a gauche, le gueridon et la sous-table viennent du film ; sur la grande table, la capture recoit ce que le film ajoute
    # (la lumiere du telephone, le fil)
    fond = film * (1 - hors) + ecran * hors
    r = fond * (1 - m) + film * m
    table = ecran + (film - repos)
    r = r * (1 - droite) + table * droite
    ui = interface(t)
    im = Image.fromarray(np.clip(r, 0, 255).astype(np.uint8))
    im.paste(ui, (0, 0), ui)
    if crop != "tout":
        x, y, w, h = map(int, crop.split(","))
        im = im.crop((x, y, x + w, y + h))
    return im.resize((1280, 720), Image.LANCZOS)


os.makedirs(os.path.dirname(os.path.abspath(out)), exist_ok=True)
ff = subprocess.Popen(["ffmpeg", "-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", "1280x720", "-r", str(fps), "-i", "-", "-c:v", "libx264", "-preset", "slow", "-crf", "18",
                       "-pix_fmt", "yuv420p", "-movflags", "+faststart", out], stdin=subprocess.PIPE)
with ThreadPoolExecutor(6) as pool:
    for d in range(0, len(files), 48):
        for i, im in enumerate(pool.map(image, range(d, len(files)), files[d:d + 48]), d):
            if i in stills:
                os.makedirs(os.path.dirname(os.path.abspath(stills[i])), exist_ok=True)
                im.save(stills[i], quality=90)
            ff.stdin.write(im.tobytes())
ff.stdin.close()
ff.wait()
print(os.path.basename(out), len(files), os.path.getsize(out) // 1024, "Ko")
