"""The day's real interface, cut out of a real game capture (icones-factions/captures/code/lumiere_jour_partie.jpg, 2026-12-18:
first vote, no cat seated, black room), laid out for 6 players: same cards, same places, same sizes, the players' names of
Wouh's own capture. Writes img/hud.png (1600 x 900, transparent) and img/hud_shadow.png (the rows' shadow, maquettes ui-jour-ombre O6)."""
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter, ImageFont

here = Path(__file__).resolve().parent.parent
source = Image.open(sys.argv[1]).convert("RGB")
out = here / "img"; out.mkdir(exist_ok=True)

W, H = 1600, 900
CARD_W, CARD_H, TOP, STEP = 134, 208, 538, 146
centres = [290, 436, 581, 727, 873, 1019, 1165, 1311]
NAMES = ["Alex", "WOUH2", "WOUH", "momo", "Zouzou", "Poyo"]
# which card of the capture goes in each of the 6 places (the last one is mine, « Moi »)
TAKE = [4, 2, 3, 6, 5, 7]
PLACES = [435, 581, 727, 873, 1019, 1165]

arial = lambda size: ImageFont.truetype("C:/Windows/Fonts/arial.ttf", size)
src = np.asarray(source).astype(np.float32)


def light_alpha(box, floor=10., gain=1.35):
    """Bright drawing on black: its own light is its opacity."""
    x0, y0, x1, y1 = box
    part = src[y0:y1, x0:x1]
    top = part.max(axis=2)
    a = np.clip((top - floor) / (255 - floor) * gain, 0, 1)
    colour = np.where(a[..., None] > .02, np.clip(part / np.maximum(a[..., None], .02), 0, 255), 0)
    return Image.fromarray(np.dstack([colour, a * 255]).astype(np.uint8), "RGBA")


hud = Image.new("RGBA", (W, H), (0, 0, 0, 0))

# Left keys, reticle, clock: light on black. The timer is the game's (Arial-like digits), kept as captured.
for box in ((0, 0, 170, 560), (740, 14, 860, 70), (790, 440, 810, 460)):
    hud.alpha_composite(light_alpha(box), box[:2])


def card(index):
    c = centres[index]
    x0 = c - CARD_W // 2
    piece = source.crop((x0, TOP, x0 + CARD_W, TOP + CARD_H)).convert("RGBA")
    mask = Image.new("L", (CARD_W * 4, CARD_H * 4), 0)
    ImageDraw.Draw(mask).rounded_rectangle([4, 4, CARD_W * 4 - 5, 186 * 4], radius=18, fill=255)
    mask = np.asarray(mask.resize((CARD_W, CARD_H), Image.LANCZOS)).astype(np.float32)
    # under the card: « N'a pas voté », light on black
    under = np.asarray(piece.convert("RGB")).astype(np.float32).max(axis=2)
    under[:187] = 0
    piece.putalpha(Image.fromarray(np.clip(np.maximum(mask, np.clip((under - 24) * 1.5, 0, 255)), 0, 255).astype(np.uint8)))
    return piece


def rename(piece, name, tilted):
    """The capture's players are « Simulated n »: same place, same size, a player's name instead."""
    d = ImageDraw.Draw(piece)
    if not tilted:
        patch = piece.crop((16, 20, 92, 34))
        piece.paste(patch, (16, 4))
        piece.paste(patch.crop((0, 0, 24, 14)), (68, 4))
        d.text((CARD_W / 2 - 1, 10.5), name, font=arial(11), fill=(176, 170, 164, 255), anchor="mm")
        return piece
    band = Image.new("RGBA", (74 * 4, 15 * 4), (47, 34, 12, 255))
    ImageDraw.Draw(band).text((37 * 4, 7.5 * 4), name, font=arial(44), fill=(196, 176, 118, 255), anchor="mm")
    band = band.rotate(6.5, expand=True, resample=Image.BICUBIC)
    band = band.resize((band.width // 4, band.height // 4), Image.LANCZOS)
    piece.alpha_composite(band, (12, 1))
    return piece


for place, take, name in zip(PLACES, TAKE, NAMES):
    piece = rename(card(take), name, take in (2, 7))
    hud.alpha_composite(piece, (place - CARD_W // 2, TOP))
# « Moi »: the capture's room was black, the word nearly went out; here the room is lit (same paw, same word, same place).
moi = light_alpha((1255, 484, 1306, 534), 8, 1.25)
ImageDraw.Draw(hud).text((1328 - (centres[7] - PLACES[5]), 509), "Moi", font=arial(25), fill=(206, 196, 180, 235), anchor="mm")
hud.alpha_composite(moi, (1255 - (centres[7] - PLACES[5]), 484))

# The cork bar (opaque) and the two counters.
bar = source.crop((359, 767, 998, 879)).convert("RGBA")
mask = Image.new("L", bar.size, 0); ImageDraw.Draw(mask).rounded_rectangle([1, 1, bar.width - 2, bar.height - 2], radius=2, fill=255)
bar.putalpha(mask.filter(ImageFilter.GaussianBlur(.5)))
hud.alpha_composite(bar, (359, 767))
hud.alpha_composite(light_alpha((1008, 792, 1222, 856), 24, 2.3), (1008, 792))
hud.save(out / "hud.png", optimize=True)

# The rows' shadow: a tight halo and a soft fall below (the game's DayRowShadows).
rows = hud.copy()
clear = Image.new("RGBA", (W, H), (0, 0, 0, 0)); clear.paste(hud.crop((340, 480, 1240, 900)), (340, 480))
a = clear.getchannel("A")
halo = np.asarray(a.filter(ImageFilter.GaussianBlur(6))).astype(np.float32) * 1.25
fall = np.zeros((H, W), np.float32); blur = np.asarray(a.filter(ImageFilter.GaussianBlur(22))).astype(np.float32); fall[26:] = blur[:-26]
# The counters are thin: their halo is the same dark, wider.
counters = Image.new("L", (W, H), 0); d = ImageDraw.Draw(counters)
d.rounded_rectangle([1010, 794, 1218, 854], radius=26, fill=250)
d.rounded_rectangle([1116, 488, 1206, 532], radius=20, fill=165)   # « Moi »
halo = np.maximum(halo, np.asarray(counters.filter(ImageFilter.GaussianBlur(17))).astype(np.float32))
# The clock and the keys: a soft shadow hugging the drawing (over a window or the bulb they would melt away).
thin = Image.new("RGBA", (W, H), (0, 0, 0, 0)); thin.paste(hud.crop((0, 0, 1600, 560)), (0, 0)); thin.paste((0, 0, 0, 0), (200, 80, 1600, 560))
thin = np.asarray(thin.getchannel("A").filter(ImageFilter.MaxFilter(5)).filter(ImageFilter.GaussianBlur(7))).astype(np.float32) * 1.15
halo = np.maximum(halo, np.clip(thin, 0, 190))
shadow = np.clip(np.maximum(halo, fall * .95), 0, 255) * .92
Image.fromarray(np.dstack([np.zeros((H, W, 3), np.uint8), shadow.astype(np.uint8)]), "RGBA").save(out / "hud_shadow.png", optimize=True)
print("hud", (out / "hud.png").stat().st_size, "shadow", (out / "hud_shadow.png").stat().st_size)
