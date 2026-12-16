"""Textures for the book and tablet mockups, made from the game's own art."""
import os, sys
from PIL import Image, ImageDraw, ImageFilter

ROOT = sys.argv[1]  # worktree root
OUT = sys.argv[2]
os.makedirs(OUT, exist_ok=True)
A = lambda p: os.path.join(ROOT, p)

# 1. Tablet face: the cork board of the tablet's UI, paper tabs on top, three role cards pinned.
cork = Image.open(A('Assets/Art/Textures/CorkTablet.png')).convert('RGB')
W, H = 1024, 1400  # portrait, like the tablet lying in front of the player (long side away from him)
face = cork.resize((int(cork.width * H / cork.height), H)).crop((0, 0, W, H))
d = ImageDraw.Draw(face)
paper = (236, 224, 196)
# tabs along the far edge (top of the texture)
x = 60
for w in (230, 300, 250):
    d.rectangle((x, 50, x + w, 150), fill=paper)
    d.rectangle((x, 146, x + w, 150), fill=(190, 170, 140))
    for i in range(3):  # pencil lines instead of words: the label of a tab, unreadable at that size anyway
        pass
    d.line((x + 30, 100, x + w - 30, 100), fill=(90, 70, 50), width=10)
    x += w + 40
# a dark panel like the UI's content area
d.rectangle((50, 200, W - 50, H - 60), fill=(22, 14, 11))
elu = Image.open(A('Assets/Art/Sprites/Cards/LogoElu.png')).convert('RGBA')
ano = Image.open(A('Assets/Art/Sprites/Cards/LogoAnomalie.png')).convert('RGBA')
cw, ch = 240, 330
for i, logo in enumerate((elu, ano, elu)):
    cx = 110 + i * (cw + 50)
    cy = 300
    d.rectangle((cx, cy, cx + cw, cy + ch), fill=(38, 30, 26), outline=(120, 95, 60), width=6)
    l = logo.resize((cw - 50, cw - 50))
    face.paste(l, (cx + 25, cy + 50), l)
    d.ellipse((cx + cw // 2 - 16, cy - 10, cx + cw // 2 + 16, cy + 22), fill=(180, 30, 30))  # pin
# lined note paper under the cards (the notepad tab)
d.rectangle((110, 720, W - 110, H - 120), fill=paper)
for y in range(800, H - 150, 70):
    d.line((150, y, W - 150, y), fill=(170, 150, 120), width=4)
face.save(os.path.join(OUT, 'tablet_face.png'))

# 2. Open book pages: the real first spread of the rule book (Règles / Un tour de jeu).
spread = Image.open(A('tools/maquettes/livre-personnages/captures/code/regles_1.png')).convert('RGB')
spread.crop((203, 97, 1398, 745)).resize((2048, 1110)).save(os.path.join(OUT, 'book_spread.png'))

# 3. Page edges of a closed book: parchment with thin page lines.
parch = Image.open(A('Assets/Art/Sprites/Book/Parchment.png')).convert('RGB').resize((512, 512))
d = ImageDraw.Draw(parch)
for y in range(0, 512, 6):
    d.line((0, y, 512, y), fill=(170, 145, 105), width=1)
parch.save(os.path.join(OUT, 'page_edges.png'))
print('ok', os.listdir(OUT))
