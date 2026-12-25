# Tour 2 : la nuit à 14 joueurs (vraie capture d'un joueur en réseau, bots), pseudos remplacés.
#   python fonds14.py <dossier du client>
import os
import sys
from PIL import Image, ImageDraw, ImageFilter, ImageFont

ICI = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(ICI, "img")
FONT = ImageFont.truetype(os.path.join(ICI, "..", "fonts", "LiberationSans.ttf"), 40)
ENCRE, FOND = (112, 124, 156, 255), (4, 4, 6, 255)
RANGS = [(301, [None, "Kiwi", "Uptn", "Brandon", "Alex", "Nour", "Wouh"]), (524, ["Mochi", "Lina", "Sacha", "Nyx", "Eden", "Milo", "Zoé"])]

for src, nom in (("turn-other-d1-before.jpg", "calme14"), ("voice-night-card-2.jpg", "lie14")):
    im = Image.open(os.path.join(sys.argv[1], src)).convert("RGB")
    big = Image.new("RGBA", (6400, 3600))
    d = ImageDraw.Draw(big)
    for y, noms in RANGS:
        for i, n in enumerate(noms):
            if n is None:
                continue
            x = 394 + 117.4 * i
            d.rectangle([(x + 5) * 4, (y + 3) * 4, (x + 88) * 4, (y + 15) * 4], fill=FOND)
            d.text(((x + 14) * 4, (y + 3.4) * 4), n, font=FONT, fill=ENCRE, stroke_width=1, stroke_fill=ENCRE)
    big = big.resize((1600, 900), Image.LANCZOS)
    im.paste(big, (0, 0), big)
    cache = Image.new("L", im.size)
    ImageDraw.Draw(cache).polygon([(405, 308), (470, 302), (470, 313), (405, 321)], fill=255)
    im.paste(Image.new("RGB", im.size, (6, 6, 9)), (0, 0), cache.filter(ImageFilter.GaussianBlur(1)))
    t = Image.new("RGBA", (300, 60))
    ImageDraw.Draw(t).text((0, 4), "Poyo", font=FONT, fill=ENCRE, stroke_width=1, stroke_fill=ENCRE)
    t = t.resize((75, 15), Image.LANCZOS).rotate(6, expand=True, resample=Image.BICUBIC)
    im.paste(t, (409, 303), t)
    m = Image.new("L", (132, 30))
    ImageDraw.Draw(m).rectangle([8, 4, 132, 26], fill=255)
    im.paste(im.crop((1468, 842, 1600, 872)).transpose(Image.FLIP_TOP_BOTTOM), (1468, 870), m.filter(ImageFilter.GaussianBlur(3)))
    im.save(os.path.join(OUT, nom + ".webp"), quality=88)
print("ok")
