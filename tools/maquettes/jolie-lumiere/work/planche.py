"""planche.py <out.jpg> : the six lights on one sheet, their name under each (captures/v1/L*.jpg)."""
import sys
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

here = Path(__file__).resolve().parent.parent
names = {"L1": "La lampe de Wouh", "L2": "La lampe et l'aube", "L3": "Plein jour entre les planches",
         "L4": "Le portail derrière les murs", "L5": "L'interrogatoire", "L6": "La veillée"}
w, h, foot = 960, 540, 54
sheet = Image.new("RGB", (w * 2 + 12, (h + foot) * 3), (21, 16, 13))
d = ImageDraw.Draw(sheet)
font = ImageFont.truetype(str(here.parent / "fonts/IMFellEnglish-Regular.ttf"), 34)
digits = ImageFont.truetype("C:/Windows/Fonts/arialbd.ttf", 28)   # Fell's « 1 » reads as an I
for i, (key, name) in enumerate(names.items()):
    x, y = i % 2 * (w + 12), i // 2 * (h + foot)
    sheet.paste(Image.open(here / f"captures/v1/{key}.jpg").convert("RGB").resize((w, h), Image.LANCZOS), (x, y))
    d.text((x + 10, y + h + foot / 2 - 2), key, font=digits, fill=(232, 163, 60), anchor="lm")
    d.text((x + 70, y + h + foot / 2 - 2), name, font=font, fill=(239, 227, 208), anchor="lm")
sheet.save(sys.argv[1], quality=90)
