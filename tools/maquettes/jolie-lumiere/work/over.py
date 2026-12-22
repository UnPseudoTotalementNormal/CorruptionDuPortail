"""over.py <view.png> <out.jpg> : the view under the day's interface and the players' names, as the mockup shows it."""
import math, sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont
here = Path(__file__).resolve().parent.parent
view = Image.open(sys.argv[1]).convert("RGBA").resize((1600, 900), Image.LANCZOS)
view.alpha_composite(Image.open(here / "img/hud_shadow.png")); 
font = ImageFont.truetype(str(next((here.parent / "fonts").rglob("EBGaramond*.ttf"))), 34)
d = ImageDraw.Draw(view)
f = 450 / math.tan(math.radians(54.5 / 2)); pitch = math.radians(7.34)
for k, name in ((2, "WOUH2"), (3, "WOUH"), (4, "momo")):
    a = math.radians(180 + 60 * k); x, z, y = 24 * math.sin(a), 24 * math.cos(a) + 24, 21.915 - (2.75 * 4.5 - 1.1)
    cz = z * math.cos(pitch) - y * math.sin(pitch) * -1 * -1; cz = z * math.cos(pitch) - y * math.sin(pitch)
    cy = y * math.cos(pitch) + z * math.sin(pitch)
    d.text((800 + f * x / cz, 450 - f * cy / cz), name, font=font, fill=(236, 232, 226), anchor="mm")
view.alpha_composite(Image.open(here / "img/hud.png"))
view.convert("RGB").save(sys.argv[2], quality=92)
