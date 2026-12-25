"""planche.py <out.jpg> <x,y,w,h> <zoom> <columns> <gain> img... : the same spot of several captures, enlarged, side by side (gain brightens to judge the dark)."""
import sys, os
from PIL import Image, ImageDraw, ImageEnhance
out, box, zoom, cols, gain, files = sys.argv[1], [int(v) for v in sys.argv[2].split(",")], float(sys.argv[3]), int(sys.argv[4]), float(sys.argv[5]), sys.argv[6:]
x, y, w, h = box; W, H = int(w * zoom), int(h * zoom); rows = -(-len(files) // cols)
sheet = Image.new("RGB", (cols * (W + 6), rows * (H + 24)), (40, 40, 40)); d = ImageDraw.Draw(sheet)
for i, f in enumerate(files):
    im = Image.open(f).convert("RGB").crop((x, y, x + w, y + h)).resize((W, H), Image.NEAREST if zoom >= 2 else Image.LANCZOS)
    if gain != 1: im = ImageEnhance.Brightness(im).enhance(gain)
    px, py = (i % cols) * (W + 6), (i // cols) * (H + 24)
    sheet.paste(im, (px, py + 20)); d.text((px + 4, py + 4), os.path.splitext(os.path.basename(f))[0], fill=(255, 255, 255))
sheet.save(out, quality=92)
