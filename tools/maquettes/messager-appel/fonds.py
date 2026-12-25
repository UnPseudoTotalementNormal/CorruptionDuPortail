# Les fonds de la maquette, tirés de deux vraies nuits (bots, scénario ink-voice-night) : pseudos remplacés, sonnette
# d'aujourd'hui effacée chez le Messager.
#   python fonds.py <client joueur lié> <client Messager> <dossier du téléphone rendu> <capture à 14>
import os
import sys
from PIL import Image, ImageChops, ImageDraw, ImageFilter, ImageFont

LIE, MESS, TEL, QUATORZE = sys.argv[1:5]
ICI = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(ICI, "img")
os.makedirs(OUT, exist_ok=True)
FONT = ImageFont.truetype(os.path.join(ICI, "..", "fonts", "LiberationSans.ttf"), 44)
NOMS = ["Wouh", "Kiwi", "Uptn", "Brandon", "Alex", "Nour", "Mochi"]
CARTES = [(547, 291), (676, 291), (806, 291), (935, 291), (1065, 291), (677, 519), (806, 519)]  # le coin haut gauche, sans la sienne


def noms(im, encre, bg, moi, autre):
    big = Image.new("RGBA", (1600 * 4, 900 * 4))
    d = ImageDraw.Draw(big)
    for (x, y), n in zip(CARTES, [autre] + NOMS[1:]):
        d.rectangle([(x + 5) * 4, (y + 3) * 4, (x + 98) * 4, (y + 16) * 4], fill=(*bg, 255))
        d.text(((x + 14) * 4, (y + 3.6) * 4), n, font=FONT, fill=(*encre, 255), stroke_width=1, stroke_fill=(*encre, 255))
    im.paste(big.resize((1600, 900), Image.LANCZOS), (0, 0), big.resize((1600, 900), Image.LANCZOS))
    # le sien, écrit penché sur le bandeau
    t = Image.new("RGBA", (300, 60))
    ImageDraw.Draw(t).text((0, 4), moi, font=FONT, fill=(*encre, 255), stroke_width=1, stroke_fill=(*encre, 255))
    t = t.resize((75, 15), Image.LANCZOS).rotate(6, expand=True, resample=Image.BICUBIC)
    cache = Image.new("L", im.size)
    ImageDraw.Draw(cache).polygon([(426, 299), (499, 292), (499, 304), (426, 313)], fill=255)
    im.paste(Image.new("RGB", im.size, tuple(int(c * 1.6) for c in bg)), (0, 0), cache.filter(ImageFilter.GaussianBlur(1)))
    im.paste(t, (430, 295), t)
    return im


def sans_build(im):  # « Development Build », en bas à droite
    m = Image.new("L", (132, 30))
    ImageDraw.Draw(m).rectangle([8, 4, 132, 26], fill=255)
    im.paste(im.crop((1468, 842, 1600, 872)).transpose(Image.FLIP_TOP_BOTTOM), (1468, 870), m.filter(ImageFilter.GaussianBlur(3)))
    return im


def sans_sonnette(im):
    x0, y0, w, h = 676, 683, 178, 124
    patch = im.crop((x0 - 186, y0, x0 - 186 + w, y0 + h)).transpose(Image.FLIP_LEFT_RIGHT)
    m = Image.new("L", (w, h))
    ImageDraw.Draw(m).ellipse([6, -14, w - 6, h - 6], fill=255)
    im.paste(patch, (x0, y0), m.filter(ImageFilter.GaussianBlur(7)))
    return im


NUIT, JOUR = (112, 124, 156), (226, 222, 210)
for src, nom, encre, bg, sonnette in (
        (LIE + "/turn-other-d1-before.jpg", "calme", NUIT, (4, 4, 6), False),
        (LIE + "/voice-night-card-2.jpg", "lie", NUIT, (4, 4, 6), False),
        (MESS + "/turn-mine-d1-lit.jpg", "mess_eveil", JOUR, (24, 19, 15), True),
        (MESS + "/voice-night-card-3.jpg", "mess_dors", NUIT, (4, 4, 6), True)):
    im = sans_build(noms(Image.open(src).convert("RGB"), encre, bg, *(("Wouh", "Poyo") if sonnette else ("Poyo", "Wouh"))))
    if nom == "mess_eveil":
        im.save(os.path.join(OUT, "mess_sonnette.webp"), quality=86)
    (sans_sonnette(im) if sonnette else im).save(os.path.join(OUT, nom + ".webp"), quality=88)

# le parchemin du jeu (« Vous vous éveillez »), sans ses mots : le milieu refait avec le papier d'à côté
p = Image.open(LIE + "/turn-mine-d1-1.jpg").convert("RGB").crop((259, 400, 1341, 540))
p.paste(p.crop((800, 0, 830, 140)).resize((530, 140), Image.LANCZOS), (280, 0))
p.save(os.path.join(OUT, "parchemin.webp"), quality=90)
# la table pleine : la capture à 14 joueurs de table-pleine v1
Image.open(QUATORZE).convert("RGB").save(os.path.join(OUT, "table14.webp"), quality=84)
Image.open(os.path.join(ICI, "..", "..", "..", "Assets", "Art", "Sprites", "T9", "Curseur_Patte.png")).save(os.path.join(OUT, "patte.webp"), quality=92)

# le téléphone : les quatre rendus gardent le même cadre, coupé au plus près
box = None
ims = {n: Image.open(f"{TEL}/{n}.png").convert("RGBA") for n in ("corps", "combine", "sonne", "pose")}
for i in ims.values():
    b = i.getbbox()
    box = b if box is None else (min(box[0], b[0]), min(box[1], b[1]), max(box[2], b[2]), max(box[3], b[3]))
box = (box[0] - 6, box[1] - 6, box[2] + 6, box[3] + 6)
for n, i in ims.items():
    i.crop(box).save(os.path.join(OUT, f"tel_{n}.webp"), quality=92)
print("cadre du téléphone", box, (box[2] - box[0], box[3] - box[1]))
for n in ("Icon_Messager_Telephone",):
    Image.open(os.path.join(ICI, "..", "..", "..", "Assets", "Art", "Sprites", "T9", n + ".png")).save(os.path.join(OUT, "autocollant.webp"), quality=92)
