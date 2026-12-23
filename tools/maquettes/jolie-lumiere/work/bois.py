"""bois.py [out.png]
The wood of the two round tables (Assets/Art/Materials/DaySkipTable/DaySkipTable_Wood.png). It used to be the artist's table
texture as it is, a sheet of unwrapped pieces: the round tops showed its little square frames and its holes, and the lamp
brought them out (Poyo, 2026-12-23: « faut fix le carré de lumière sur la table basse »). Here: twelve of its clean boards side
by side, the paint cut out, tiling both ways (the column and the rim wrap round it)."""
import sys
from pathlib import Path

import cv2
import numpy as np

ROOT = Path(__file__).resolve().parents[4]
SIZE, FADE = 1024, 72
sheet = cv2.imread(str(ROOT / "Assets/Art/Textures/Props/Prop_Table.png")).astype(np.float32)


def join(a, b, over):
    """Two lengths of the same board, the grain of one melting into the other."""
    t = np.linspace(0, 1, over)[:, None, None]
    t = t * t * (3 - 2 * t)
    return np.concatenate([a[:-over], a[-over:] * (1 - t) + b[:over] * t, b[over:]])


def board(x0, x1, *rows, turned=False):
    piece = sheet[rows[0][0]:rows[0][1], x0:x1]
    for y0, y1 in rows[1:]:
        piece = join(piece, sheet[y0:y1, x0:x1], 56)
    return piece[::-1, ::-1] if turned else piece


WHOLE, CUT, RIGHT = [(800, 2030)], [(800, 1204), (1562, 2030)], [(1100, 2030)]
a, b, c, d, e, f = (851, 957), (957, 1057), (1057, 1161), (1161, 1263), (1263, 1364), (1364, 1468)
g, h = (1620, 1722), (1722, 1824)
boards = [board(*c, *CUT), board(*a, *WHOLE), board(*g, *RIGHT), board(*e, *CUT, turned=True), board(*b, *WHOLE, turned=True),
          board(*d, *CUT), board(*h, *RIGHT), board(*f, *CUT), board(*a, *WHOLE, turned=True), board(*c, *CUT, turned=True),
          board(*e, *CUT), board(*b, *WHOLE)]
edges = np.round(np.cumsum([0] + [p.shape[1] for p in boards]) * SIZE / sum(p.shape[1] for p in boards)).astype(int)
out = np.zeros((SIZE, SIZE, 3), np.float32)
for piece, x0, x1 in zip(boards, edges, edges[1:]):
    strip = cv2.resize(piece, (int(x1 - x0), SIZE + FADE), interpolation=cv2.INTER_AREA)
    # its end melts into its start: the grain goes on where the picture repeats
    t = np.linspace(0, 1, FADE)[:, None, None]
    strip[:FADE] = strip[SIZE:] * (1 - t) + strip[:FADE] * t
    out[:, x0:x1] = strip[:SIZE]
target = Path(sys.argv[1]) if len(sys.argv) > 1 else ROOT / "Assets/Art/Materials/DaySkipTable/DaySkipTable_Wood.png"
cv2.imwrite(str(target), np.clip(out + .5, 0, 255).astype(np.uint8))
print(target, out.mean((0, 1))[::-1].round(1))
