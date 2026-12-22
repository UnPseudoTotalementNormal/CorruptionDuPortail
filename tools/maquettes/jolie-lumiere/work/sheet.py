"""sheet.py <out.jpg> <columns> <picture>… : contact sheet, to compare looks side by side."""
import sys
from PIL import Image
out, columns, files = sys.argv[1], int(sys.argv[2]), sys.argv[3:]
width = 1920 // columns
height = width * 9 // 16
sheet = Image.new("RGB", (width * columns, height * -(-len(files) // columns)))
for i, f in enumerate(files):
    sheet.paste(Image.open(f).convert("RGB").resize((width, height), Image.LANCZOS), (i % columns * width, i // columns * height))
sheet.save(out, quality=92)
