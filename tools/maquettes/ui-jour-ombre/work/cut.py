"""Cut the day rows out of the game's own capture: rows on (pov-black-rest) minus rows sent away (pov-black-norows-rest).
The cards and the cork bar are opaque rectangles (measured on the capture: the cards are near black on a near black
room, so their outline cannot come from the difference); the texts around them and the counters keep a soft alpha from
the difference. Writes img/hud.png (1600 x 900, transparent), img/bg_*.jpg, img/geom.js."""
import json
import sys
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

run = Path(sys.argv[1])
out = Path(__file__).resolve().parent.parent / "img"
on = np.asarray(Image.open(run / "pov-black-rest.jpg").convert("RGB")).astype(np.float32)
off = np.asarray(Image.open(run / "pov-black-norows-rest.jpg").convert("RGB")).astype(np.float32)
diff = np.abs(on - off).max(axis=2)

# soft alpha for texts / icons: only inside the rows' and counters' boxes
region = np.zeros_like(diff, bool)
region[522:885, 215:1385] = True
region[785:865, 1005:1230] = True
soft = np.where(region, np.clip((diff - 14) / 80.0, 0, 1), 0)

# opaque pieces
centres = [290, 436, 580, 727, 873, 1019, 1165, 1311]
raised = 580
cards = []
for c in centres:
    if c == raised:
        cards.append([c - 76, 525, 152, 242])
    else:
        cards.append([c - 67, 539, 134, 208])
bar = [359, 767, 639, 112]
mask = Image.new("L", (1600, 900), 0)
draw = ImageDraw.Draw(mask)
for x, y, w, h in cards + [bar]:
    draw.rounded_rectangle([x, y, x + w - 1, y + h - 1], radius=5, fill=255)
mask = mask.filter(ImageFilter.GaussianBlur(0.7))
hard = np.asarray(mask).astype(np.float32) / 255.0
alpha = np.maximum(hard, soft)

# the day candle on the floor ahead is drawn over the cork today: keep it in the room, not stuck on the bar
on[790:872, 933:957] = on[790:872, 957:981]
rgba = np.dstack([on, alpha * 255]).astype(np.uint8)
Image.fromarray(rgba, "RGBA").save(out / "hud.png", optimize=True)

for look in ("rest", "left", "right"):
    Image.open(run / f"pov-black-norows-{look}.jpg").convert("RGB").save(out / f"bg_{look}.jpg", quality=86)

top = min(c[1] for c in cards if c[2] == 134)
bottom = max(c[1] + c[3] for c in cards if c[2] == 134)
geom = {
    "cards": cards, "bar": bar, "cardsTop": top, "cardsBottom": bottom,
    "bandTop": top - 150,
    "ledge": {"x": cards[0][0] - 24, "y": bottom - 6, "w": cards[-1][0] + 134 - cards[0][0] + 48, "h": 22},
    "plate": {"x": cards[0][0] - 26, "y": top - 18, "w": cards[-1][0] + 134 - cards[0][0] + 52, "h": 900 - top + 60},
}
(out / "geom.js").write_text("window.UJ_GEOM = " + json.dumps(geom) + ";\n")
print(json.dumps(geom))
