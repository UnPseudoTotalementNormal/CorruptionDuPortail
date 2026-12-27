"""pieces.py : les images du tableau et des touches (infos-jour/tex), depuis les fichiers du jeu. A lancer depuis la racine du depot."""
import os
from PIL import Image

O = "tools/maquettes/infos-jour/tex/"
A = "Assets/Art/Sprites/"
os.makedirs(O, exist_ok=True)
# visage : centre x, centre y, cote, en parts de la largeur (PortraitTable.asset, faces)
VISAGES = {
    "abyss": ("Abyss.jpg", .5, .539, .82), "chasseuse": ("ChasseuseDePrime.jpg", .53, .58, .8), "gloubi": ("DrGloubi.png", .47, .653, .94),
    "dryade": ("Dryade.jpg", .5, .463, .75), "incomplet": ("Incomplet.jpg", .43, .464, .72), "luma": ("LumaLaCroupiere.png", .5, .613, .94),
    "messager": ("Messager.jpg", .53, 1.02, .8), "orpheline": ("Orpheline.jpg", .5, .613, .94), "repenti": ("Repenti.jpg", .5, .51, .8),
    "robot": ("Robot.jpg", .5, .613, .94), "technomancien": ("Technomancien.jpg", .53, .613, .94), "uges": ("Uges.jpg", .5, .463, .74),
    "vahal": ("Vahal.jpg", .5, .613, .94)}
for k, (f, cx, cy, z) in VISAGES.items():
    im = Image.open(A + "Portraits/" + f).convert("RGB")
    W, H = im.size
    s = min(z * W, W, H)
    x, y = min(max(cx * W - s / 2, 0), W - s), min(max(cy * W - s / 2, 0), H - s)
    im.crop((round(x), round(y), round(x + s), round(y + s))).resize((224, 224), Image.LANCZOS).save(O + k + ".webp", quality=88)
for k, f in {"innocent": "Cards/LogoElu.png", "anomalie": "Cards/LogoAnomalie.png", "solitaire": "Cards/LogoMarginaux.png", "corrompu": "T9/Icon_Corrompu.png"}.items():
    im = Image.open(A + f).convert("RGBA")
    im = im.crop(im.getbbox())
    s = max(im.size)
    q = Image.new("RGBA", (s, s))
    q.paste(im, ((s - im.width) // 2, (s - im.height) // 2))
    q.resize((160, 160), Image.LANCZOS).save(O + "l_" + k + ".webp", quality=90)
for k, f, s in (("papier", "Print_Paper", 256), ("voile", "Print_Shade", 256), ("ombre", "Print_Shadow", 192), ("clou", "Nail_Brass", 96),
                ("tranche", "Badge_Edge", 160), ("ombre_logo", "Badge_Shadow", 160)):
    Image.open(A + "RoleBoard/" + f + ".png").convert("RGBA").resize((s, s), Image.LANCZOS).save(O + k + ".webp", quality=92)
Image.open("Assets/Art/Textures/DetectiveWall.png").convert("RGB").resize((1024, 1024), Image.LANCZOS).save(O + "liege.webp", quality=88)
Image.open("Assets/Art/Textures/seamless-wood-texture-free-22.jpg").convert("RGB").resize((512, 512), Image.LANCZOS).save(O + "bois.webp", quality=86)
Image.open(A + "T9/Icon_Moi_Patte.png").convert("RGBA").resize((96, 96), Image.LANCZOS).save(O + "moi.webp", quality=90)
print(sorted(os.listdir(O)))
