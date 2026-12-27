"""Art of the page, from the game's own files: role portraits cropped to the card, the card back, felt, chalk circle."""
import math, os, random, sys
import numpy as np
from PIL import Image, ImageChops, ImageDraw, ImageFilter
R = os.path.abspath(os.path.join(os.path.dirname(__file__), "../../.."))
S, O = R + "/Assets/Art/Sprites/", os.path.join(os.path.dirname(os.path.abspath(__file__)), "img/")
rng = np.random.default_rng(7)

ROLES = dict(gardien="DernierGardien.jpg", messager="Messager.jpg", incomplet="Incomplet.jpg", techno="Technomancien.jpg", luma="LumaLaCroupiere.png",
             dryade="Dryade.jpg", gloubi="DrGloubi.png", orpheline="Orpheline.jpg", uges="Uges.jpg", geolier="Geolier.jpg", nara="Prophete.jpg",
             origine="ORIGINE.jpg", repenti="Repenti.jpg", robot="Robot.jpg", chasseuse="ChasseuseDePrime.jpg", abyss="Abyss.jpg", vahal="Vahal.jpg")

def roles():
    for k, f in ROLES.items():
        i = Image.open(S + "Portraits/" + f); i.draft("RGB", (1500, 1500)); i = i.convert("RGB")
        w, h = i.size; r = 0.74                                   # width / height of the picture on the card
        if w / h > r: nw = int(h * r); x = (w - nw) // 2; i = i.crop((x, 0, x + nw, h))
        else: nh = int(w / r); y = int((h - nh) * .12); i = i.crop((0, y, w, y + nh))
        i.resize((520, int(520 / r)), Image.LANCZOS).save(O + f"r_{k}.webp", quality=84, method=6)
        i = i.crop((0, 0, i.width, int(i.width * .92))); i.resize((960, 883), Image.LANCZOS).save(O + f"g_{k}.webp", quality=76, method=6)   # the big picture (D8)

def back():
    i = Image.open(S + "Cards/Background_des_cartes_2.png").convert("RGBA").resize((520, 723), Image.LANCZOS)
    i.save(O + "dos.webp", quality=88)
    for n, f in dict(elu="LogoElu", anomalie="LogoAnomalie", solitaire="LogoMarginauxRouille").items():
        Image.open(S + f"Cards/{f}.png").convert("RGBA").resize((200, 200), Image.LANCZOS).save(O + f"logo_{n}.webp", quality=88)
    Image.open(S + "T9/Curseur_Patte.png").save(O + "patte.webp", quality=90)
    Image.open(S + "Symbole_Corruption.png").convert("RGBA").resize((300, 300), Image.LANCZOS).save(O + "oeil.webp", quality=90)
    c = Image.open(R + "/Assets/Art/Textures/DetectiveWall.png").convert("RGB"); c.save(O + "liege.webp", quality=84)

def noise(w, h, scale):
    n = rng.random((max(2, h // scale + 2), max(2, w // scale + 2)))
    return np.asarray(Image.fromarray((n * 255).astype("uint8")).resize((w, h), Image.BICUBIC), float) / 255

def felt():
    w, h = 1024, 1024
    fine = np.asarray(Image.fromarray((rng.random((h, w)) * 255).astype("uint8")).filter(ImageFilter.GaussianBlur(.7)), float) / 255
    hair = Image.new("L", (w, h), 128); d = ImageDraw.Draw(hair)
    for _ in range(26000):
        x, y, a, l = random.random() * w, random.random() * h, random.random() * math.pi, 4 + random.random() * 13
        d.line((x, y, x + math.cos(a) * l, y + math.sin(a) * l), fill=int(128 + (random.random() - .5) * 120))
    hair = np.asarray(hair.filter(ImageFilter.GaussianBlur(.6)), float) / 255
    v = .72 + .34 * (fine - .5) + .5 * (hair - .5) + .16 * (noise(w, h, 140) - .5) + .1 * (noise(w, h, 40) - .5)
    v = np.clip(v, 0, 1.15)[..., None] * np.array([84, 22, 26])
    Image.fromarray(np.clip(v, 0, 255).astype("uint8")).save(O + "feutre.webp", quality=80)

def circle():
    """The chalk circle, white on transparent: tinted by the page. Drawn big, broken by grain, a little uneven."""
    n = 1500; s = 1; c = n / 2
    im = Image.new("L", (n, n), 0); d = ImageDraw.Draw(im)
    def ring(r, w, wob=2.2, a0=0, a1=360):
        p = [(c + (r + wob * math.sin(k * .021 * 7) + random.uniform(-.7, .7)) * math.cos(math.radians(k / 4)), c + (r + wob * math.cos(k * .013 * 5) + random.uniform(-.7, .7)) * math.sin(math.radians(k / 4))) for k in range(int(a0 * 4), int(a1 * 4) + 1)]
        d.line(p, fill=255, width=w, joint="curve")
    ring(700, 9); ring(672, 4); ring(560, 5); ring(300, 7); ring(278, 3)
    for k in range(9):                                            # the nine-pointed star the table is laid on
        a, b = math.radians(k * 40 - 90), math.radians((k + 4) * 40 - 90)
        d.line((c + 560 * math.cos(a), c + 560 * math.sin(a), c + 560 * math.cos(b), c + 560 * math.sin(b)), fill=190, width=4)
    d.ellipse((c - 276, c - 276, c + 276, c + 276), fill=0); ring(300, 7); ring(278, 3)
    for k in range(72):
        a = math.radians(k * 5); r0, r1 = (640, 672) if k % 6 else (612, 672)
        d.line((c + r0 * math.cos(a), c + r0 * math.sin(a), c + r1 * math.cos(a), c + r1 * math.sin(a)), fill=200, width=3 if k % 6 else 6)
    a = np.asarray(im.filter(ImageFilter.GaussianBlur(.9)), float) / 255
    grain = np.clip((np.asarray(Image.fromarray((rng.random((n, n)) * 255).astype("uint8")).filter(ImageFilter.GaussianBlur(1.1)), float) / 255 - .36) * 5.2, 0, 1)
    patch = np.clip(noise(n, n, 60) * 1.5 - .1, .35, 1)
    dust = np.asarray(im.filter(ImageFilter.GaussianBlur(9)), float) / 255 * .32
    v = np.clip(a * grain * patch + dust * grain, 0, 1)
    out = np.zeros((n, n, 4), "uint8"); out[..., :3] = 255; out[..., 3] = (v * 255).astype("uint8")
    Image.fromarray(out).save(O + "craie.webp", quality=80)

os.makedirs(O, exist_ok=True); random.seed(3)
for f in (sys.argv[1:] or ["roles", "back", "felt", "circle"]): globals()[f]()
print(sum(os.path.getsize(O + f) for f in os.listdir(O)) // 1024, "Ko")
