"""images.py <prefix ...> : the captures of serie.py, as the page's pictures (1600 px webp)."""
import os, sys, tempfile
from PIL import Image
SRC = os.path.join(tempfile.gettempdir(), "cdp-gfx", "ombre")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../img/v1")
for prefix in sys.argv[1:]:
    for look in ("X0", "A1", "A2", "A3", "A4"):
        Image.open(f"{SRC}/{prefix}_{look}.png").convert("RGB").resize((1600, 900), Image.LANCZOS).save(f"{OUT}/{prefix}_{look}.webp", quality=88)
