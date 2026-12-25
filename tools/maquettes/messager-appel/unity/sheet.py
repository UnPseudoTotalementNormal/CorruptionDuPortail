# sheet.py <out.jpg> <columns> <width> <images…> : one sheet, in order
import sys
from PIL import Image
out, cols, w, files = sys.argv[1], int(sys.argv[2]), int(sys.argv[3]), sys.argv[4:]
ims = [Image.open(f).convert("RGB") for f in files]
cw = w // cols
h = round(cw * ims[0].height / ims[0].width)
s = Image.new("RGB", (cw * cols, h * -(-len(ims) // cols)))
for i, im in enumerate(ims):
    s.paste(im.resize((cw, h), Image.LANCZOS), ((i % cols) * cw, (i // cols) * h))
s.save(out, quality=90)
