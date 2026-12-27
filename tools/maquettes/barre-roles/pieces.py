"""pieces.py : the pictures of the role board in the game (Assets/Art/Sprites/RoleBoard), drawn with the numbers of the voted
mockup (moteur.js, F1 + P2): the print's paper, its shade and its shadow, the brass nail, the thread. Run from the repository's root."""
import os
import numpy as np
from PIL import Image, ImageFilter
O = 'Assets/Art/Sprites/RoleBoard/'
os.makedirs(O, exist_ok=True)
rng = np.random.default_rng(7)

def save(name, rgb, alpha):
    a = np.dstack([np.clip(rgb, 0, 255), np.clip(alpha, 0, 1) * 255]).astype(np.uint8)
    Image.fromarray(a, 'RGBA').save(O + name + '.png', optimize=True); print(name, a.shape)

def blur(a, r):
    return np.asarray(Image.fromarray((np.clip(a, 0, 1) * 255).astype(np.uint8)).filter(ImageFilter.GaussianBlur(r)), float) / 255

def grid(n, m=None):
    m = m or n
    y, x = np.mgrid[0:m, 0:n]
    return (x + .5) / n, (y + .5) / m                                         # 0..1, y down

def sheet(n, pad):                                                            # a sheet's outline, smoothed, `pad` pixels of air around it
    a = np.zeros((n * 4, n * 4)); p = pad * 4; a[p:-p, p:-p] = 1
    return np.asarray(Image.fromarray((a * 255).astype(np.uint8)).resize((n, n), Image.LANCZOS), float) / 255

# ---- the print: cream paper, stained and browned by time
N, PAD = 512, 6
x, y = grid(N)
base = np.array([238, 226, 200], float)
rgb = np.ones((N, N, 3)) * base
for k, (cx, cy, r) in enumerate([(.12, .9, .3), (.85, .2, .25), (.6, .97, .22), (.03, .35, .2)]):
    d = np.hypot(x - cx, y - cy) / r
    s = np.clip(1 - d, 0, 1) ** .6 * .16
    rgb = rgb * (1 - s[..., None]) + np.array([90, 52, 20]) * s[..., None]
edge = np.minimum(np.minimum(x, 1 - x), np.minimum(y, 1 - y))
s = np.clip(1 - edge / .06, 0, 1) * .3
rgb = rgb * (1 - s[..., None]) + np.array([70, 38, 14]) * s[..., None]
rgb += rng.normal(0, 5, (N, N, 1))
save('Print_Paper', rgb, sheet(N, PAD))

# ---- what lies on the picture: the light on its upper left, the shade of the sheet that curls at its foot, the picture's own edge
light = np.clip(1 - (x + y) / .6, 0, 1) * .035
dark = np.clip((x + y - 1.1) / .9, 0, 1) * .22 + np.clip((y - .80) / .2, 0, 1) ** 1.6 * .20
col = np.where((light > dark)[..., None], np.array([255, 240, 215.]), np.array([20, 8, 2.]))
alpha = np.maximum(light, dark)
b = 14 / 316                                                                   # the paper around the picture (moteur.js, FORMATS.carre)
q = np.maximum(np.abs(x - .5), np.abs(y - .5)) - (.5 - b)
line = np.clip(1 - np.abs(q) / .0045, 0, 1) * .55
col = np.where((line > alpha)[..., None], np.array([30, 14, 6.]), col); alpha = np.maximum(alpha, line)
save('Print_Shade', col, alpha * sheet(N, PAD))

# ---- the print's shadow on the cork: the lamp is above, the foot of the sheet stands off the board. The print is the middle half.
n = 256
x, y = grid(n)
near = blur(((np.abs(x - .5) < .248) & (np.abs(y - .505) < .248)).astype(float), 3)
far = blur(((np.abs(x - .512) < .235 + .02 * np.clip((y - .5) * 4, 0, 1)) & (y > .30) & (y < .795)).astype(float), 8)
save('Print_Shadow', np.zeros((n, n, 3)), np.maximum(near * .55, far * .62))

# ---- the brass nail, its own small shadow under it. Its head is the middle 56 %.
n = 128
x, y = grid(n * 4)
u, v = (x - .5) / .28, (y - .44) / .28
r2 = u * u + v * v
nz = np.sqrt(np.clip(1 - r2, 0, 1)); L = np.array([-.35, -.62, .70]); L /= np.linalg.norm(L)
dif = np.clip(u * L[0] + v * L[1] + nz * L[2], 0, 1)
H = L + np.array([0, 0, 1.]); H /= np.linalg.norm(H)
spec = np.clip(u * H[0] + v * H[1] + nz * H[2], 0, 1) ** 70
brass = np.array([250, 205, 104.])
c = brass * (.46 + .74 * dif)[..., None] + np.array([255, 244, 214.]) * (spec * .95)[..., None] + np.array([120, 78, 30.]) * (np.clip(v, 0, 1) * (1 - nz) * .55)[..., None]
head = np.clip((1 - np.sqrt(r2)) * 36, 0, 1)
sh = np.exp(-(((x - .53) / .20) ** 2 + ((y - .62) / .21) ** 2) ** 1.4) * .62
a = head + sh * (1 - head); c = np.where(a[..., None] > 1e-3, c * (head / np.maximum(a, 1e-3))[..., None], 0)
im = Image.fromarray(np.dstack([np.clip(c, 0, 255), np.clip(a, 0, 1) * 255]).astype(np.uint8), 'RGBA').resize((n, n), Image.LANCZOS)
im.save(O + 'Nail_Brass.png', optimize=True); print('Nail_Brass', im.size)

# ---- the thread, along x (tiles), its round section along y; tinted red in the game
w, h = 64, 32
x, y = grid(w, h)
v = (y - .5) / .42
nz = np.sqrt(np.clip(1 - v * v, 0, 1))
round_ = .62 + .38 * np.clip(-v * .55 + nz * .83, 0, 1)
strand = ((x * 2 + v * .5) % 1)                                                # two turns of the twist a tile
groove = np.exp(-((strand - .5) / .13) ** 2)
g = np.clip(round_ * (1 - .30 * groove) + .16 * np.exp(-((v + .35) / .22) ** 2) * (1 - groove), 0, 1)
save('Thread', np.dstack([g * 255] * 3), np.clip((1 - np.abs(v)) * 9, 0, 1))
x, y = grid(8, 32)
save('Thread_Shadow', np.zeros((32, 8, 3)), np.exp(-((y - .5) / .2) ** 2) * (1 - np.clip((np.abs(y - .5) - .4) / .1, 0, 1)))

# ---- a badge: the brass edge seen under it, and its shadow (the badge is the middle half)
n = 256
x, y = grid(n)
d = np.hypot(x - .5, y - .5)
save('Badge_Edge', np.ones((n, n, 3)) * np.array([112, 80, 36.]) * (1.25 - .7 * y)[..., None], np.clip((.49 - d) * n, 0, 1))
disc = blur((d < .245).astype(float), 5); low = blur((np.hypot(x - .51, y - .55) < .245).astype(float), 9)
save('Badge_Shadow', np.zeros((n, n, 3)), np.maximum(disc * .5, low * .6))
