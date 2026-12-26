"""tour.py <captures folder> <out folder> [X0,T1…]
The films of « ton tour ». Four captures of one real night (turn-other…-before, turn-mine…-lit, turn-mine…-1, turn-sleep…-0:
same view, only the light and the parchment differ), relit in linear light. The table seen from above is flat: a pixel is its
own colour times the light that reaches it. What the game sends when the table waits is known (MainLight, ambient); the ratio of
the two captures gives what it sends on my turn; another light is then a ratio too. What has its own light (cork, side table,
role sheet, texts, the candle's flame) is left alone. The parchment is the game's, cut out of the captures; its burning front
is redrawn at the game's timing (ParchmentBannerTimeline, NightTurnBanner)."""
import math
import subprocess
import sys
from multiprocessing import Pool
from pathlib import Path

import cv2
import numpy as np

W, H, FPS, LENGTH = 1280, 720, 30, 10.4
K = W / 1600                                 # everything below is written in 1600 x 900
WAKE, SLEEP = 1.4, 7.6                       # my turn starts, ends
UNROLL, BURN = .45, 1.0
WHOLE = {"wake": 2.5, "sleep": 1.8}
src = Path(sys.argv[1])


def lin(a):
    a = a.astype(np.float32) / 255
    return np.where(a <= .04045, a / 12.92, ((a + .055) / 1.055) ** 2.4)


CURVE = (np.where(np.arange(4096) / 4095 <= .0031308, np.arange(4096) / 4095 * 12.92, 1.055 * (np.arange(4096) / 4095) ** (1 / 2.4) - .055) * 255 + .5).astype(np.uint8)


def srgb(a):
    return CURVE[(np.clip(a, 0, 1) * 4095).astype(np.int32)]


def soft(a, b, x):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def noise(cell, seed):
    r = np.random.default_rng(seed)
    out, total = np.zeros((H, W), np.float32), 0
    for k in range(4):
        c = max(3, int(cell * K) // 2 ** k)
        out += cv2.resize(r.random((H // c + 3, W // c + 3), np.float32), (W, H), interpolation=cv2.INTER_CUBIC) * .5 ** k
        total += .5 ** k
    return out / total


def colour(r, g, b):
    return lin(np.array([r, g, b], np.float32) * 255)


def capture(name):
    return lin(cv2.resize(cv2.imread(str(src / f"{name}.jpg"))[..., ::-1], (W, H), interpolation=cv2.INTER_AREA))


# ---- where each pixel is on the table (camera at the origin looking straight down, field 70 degrees, table 15 below)
UNIT = math.tan(math.radians(35)) * 15 / (H / 2)
yy, xx = np.mgrid[0:H, 0:W].astype(np.float32)
X, Z = (xx - W / 2) * UNIT, (H / 2 - yy) * UNIT
CARD = (-7.5, 1.75)                          # my own card


def spot(cx, cz, height, inner, outer, candela):
    """What a light hanging over (cx, cz) sends on the table (URP's spot)."""
    r2 = (X - cx) ** 2 + (Z - cz) ** 2
    cos = height / np.sqrt(r2 + height ** 2)
    low, high = math.cos(math.radians(outer / 2)), math.cos(math.radians(inner / 2))
    return candela * cos / (r2 + height ** 2) * np.clip((cos - low) / (high - low), 0, 1) ** 2


WAITING = spot(0, 0, 15.76, 10.8, 114, 331)[..., None] * colour(.461, .474, .585) + colour(.113, .113, .113)
TODAY = spot(0, 0, 15.76, 16.5, 77.5, 300)[..., None] * np.array([1.07, .53, .18], np.float32)      # read on the two captures

asleep, lit = capture("turn-other-d1-before"), capture("turn-mine-d1-lit")
sheets = {"wake": capture("turn-mine-d1-1"), "sleep": capture("turn-sleep-d1-0")}
quiet = lambda a: cv2.GaussianBlur(cv2.medianBlur(np.clip(a, 0, 1).astype(np.float32), 5), (0, 0), 26 * K)
NOW = np.clip(WAITING * (quiet(lit) + 2e-3) / (quiet(asleep) + 2e-3), WAITING, WAITING + 1.3)       # the light of the « lit » capture
CANDLE = np.clip(NOW - WAITING - TODAY, 0, None) * np.exp(-(((xx - 1010 * K) / (190 * K)) ** 2 + ((yy - 650 * K) / (150 * K)) ** 2))[..., None]
NOW = WAITING + TODAY + CANDLE

own = np.zeros((H, W), np.float32)
at = lambda *p: [np.array([[x * K, y * K] for x, y in p], np.int32)]
cv2.fillPoly(own, at((338, 92), (1262, 92), (1226, 242), (374, 242)), 1)                            # the cork
cv2.circle(own, (int(155 * K), int(657 * K)), int(132 * K), 1, -1)                                  # the side table
cv2.rectangle(own, (int(1276 * K), 0), (W, int(822 * K)), 1, -1)                                    # counters, role sheet
cv2.rectangle(own, (0, 0), (int(66 * K), int(340 * K)), 1, -1)                                      # the keys
cv2.rectangle(own, (int(1070 * K), int(755 * K)), (int(1280 * K), int(812 * K)), 1, -1)             # the end-of-turn plank, unlit in the game
cv2.rectangle(own, (int(1470 * K), int(870 * K)), (W, H), 1, -1)
cv2.circle(own, (int(1037 * K), int(671 * K)), int(26 * K), 1, -1)                                  # the flame
own = cv2.GaussianBlur(own, (0, 0), 2 * K)[..., None]
onTable = (soft(12.4, 11.3, np.abs(X)) * soft(-9.4, -8.4, Z))[..., None]                            # past its edge: the floor, far below
RAGGED, BURNING, GRAIN = noise(150, 3), noise(120, 9), noise(26, 12)
WARM, MOON = colour(1, .84, .64), colour(.60, .77, 1)

rng = np.random.default_rng(5)
M = 110
mx, mz, mh = rng.uniform(-13, 13, M), rng.uniform(-9, 9, M), rng.uniform(1.5, 12, M)
mp, ms, mb = rng.uniform(0, 6.28, (M, 3)), rng.uniform(.5, 1, M), rng.uniform(.25, 1, M)


def dust(t, light, tint):
    """Specks adrift between the eye and the table; the nearer, the bigger."""
    layer = np.zeros((H, W), np.float32)
    for i in range(M):
        near = 15 / (15 - mh[i])
        x = (mx[i] + 1.3 * math.sin(t * ms[i] + mp[i, 0])) * near / UNIT + W / 2
        y = H / 2 - (mz[i] + 1.3 * math.cos(t * ms[i] * .8 + mp[i, 1])) * near / UNIT
        if 0 <= x < W and 0 <= y < H:
            v = float(light[int(y), int(x)]) * mb[i] * (.6 + .4 * math.sin(t * 1.7 + mp[i, 2]))
            if v > .01: cv2.circle(layer, (int(x * 8), int(y * 8)), int(8 * K * (1.2 + .55 * near)), v, -1, cv2.LINE_AA, 3)
    return cv2.GaussianBlur(layer, (0, 0), 1.2 * K)[..., None] * tint


HAZE = (np.exp(-((X / 9) ** 2 + (Z / 6.5) ** 2)) * .006)[..., None] * WARM                              # a breath of lit air under the bulb


def bulb(t):
    """An old bulb: it catches, dies, catches again and holds."""
    return float(np.interp(t, [0, .05, .11, .22, .27, .34, .44, .51, .72, 1.1], [0, .55, .06, .02, .78, .2, .1, 1.12, .94, 1]))


def dying(t):
    return float(np.interp(t, [0, .05, .1, .18, .34, .6], [1, .42, .66, .2, .06, 0]))


def window(shift):
    """A window's panes and its nailed boards, thrown slantwise over the table, their edges softened by the distance."""
    u, v = X * .94 + Z * .34 - shift, -X * .34 + Z * .94
    s = .6
    panes = soft(-11 - s, -11 + s, u) * soft(11 + s, 11 - s, u) * soft(-7.6 - s, -7.6 + s, v) * soft(7.6 + s, 7.6 - s, v)
    for c, half in ((-3.8, .4), (3.8, .4)):
        panes = panes * (1 - .86 * soft(half + s * .8, half - s * .3, np.abs(u - c)))
    for c, half in ((-2.6, .36), (2.6, .36)):
        panes = panes * (1 - .86 * soft(half + s * .8, half - s * .3, np.abs(v - c)))
    return panes


def light(kind, t):
    """(what the lights send on the table, the dust over it) at t."""
    on, off = t - WAKE, t - SLEEP
    flame = CANDLE * float(soft(.15, .7, on) if off < 0 else soft(.25, .05, off))
    base = WAITING + flame
    if on < 0:
        return base, 0
    if kind == "X0":
        level = 1 - (1 - min(1., on)) ** 5 if off < 0 else max(0., 1 - min(1., off / .5)) ** 5
        return base + TODAY * level, 0
    if kind == "T1":
        level = bulb(on) if off < 0 else dying(off)
        swing = 1.9 * math.exp(-on / 1.2) * math.sin(on * 3.2) if off < 0 else 0
        pool = spot(swing, .3 * swing, 14.2, 22, 84, 640)
        return base - WAITING * .6 * level + pool[..., None] * WARM * level, HAZE * level + dust(t, pool / pool.max() * level, WARM * 1.1)
    if kind == "T2":
        far = 21.
        front = far * float(soft(0, 1.25, on) if off < 0 else 1 - soft(0, .9, off))
        if front <= .01:
            return base, 0
        r = np.hypot(X - CARD[0], (Z - CARD[1]) * 1.15) + (RAGGED - .5) * 4.6
        inside = soft(front + .5, front - 1.8, r)
        pool = spot(0, 0, 14.2, 30, 92, 460) + 1.5 * np.exp(-(((X - CARD[0]) / 2.4) ** 2 + ((Z - CARD[1]) / 3) ** 2))
        ember = np.exp(-((r - front) / .5) ** 2) * (front < far * .97)
        return base - WAITING * .5 * inside[..., None] + (pool * inside)[..., None] * WARM + ember[..., None] * colour(1, .56, .2) * 4, dust(t, pool * inside / 2.4, WARM * .9)
    level = float(soft(0, 1.3, on) if off < 0 else 1 - soft(0, 1., off))
    slide = 6 * (1 - float(soft(0, 1.7, on))) if off < 0 else -3.5 * float(soft(0, 1.1, off))
    beam = window(slide) * level
    return base - WAITING * .5 * level + beam[..., None] * MOON * 2.7, beam[..., None] * MOON * .006 + dust(t, beam, MOON * 1.2)


X0, Y0, X1, Y1 = 257 * K, 402 * K, 1343 * K, 538 * K                                                # the parchment, rollers included


def picture(job):
    kind, n = job
    t = n / FPS
    if t < WAKE:
        return srgb(asleep).tobytes()
    send, motes = light(kind, t)
    ratio = np.clip(send / NOW, 0, 4)
    ratio = ratio * onTable + (1 - onTable) * np.clip(ratio, 0, 1.15)                                # the floor barely takes it
    frame = lit * (ratio * (1 - own) + own) + motes
    # the waiting capture (its fog, its plank) hands over to the lit one, and takes back at the end
    awake = float(soft(0, .3, t - WAKE) if t < SLEEP else soft(1.5, .5, t - SLEEP))
    frame = asleep * (1 - awake) + frame * awake
    for name, start in (("wake", WAKE), ("sleep", SLEEP)):
        age, whole = t - start, WHOLE[name]
        if not 0 <= age <= whole + BURN:
            continue
        half = (X1 - X0) / 2 * (1 - (1 - min(1, age / UNROLL)) ** 3)
        mask = (np.abs(xx - (X0 + X1) / 2) < half) & (yy > Y0) & (yy < Y1)
        paper, burn = sheets[name], (age - whole) / BURN
        if burn > 0:
            # from the lower right corner: a ragged hole, its line of embers, the char before it
            gap = np.hypot((X1 - xx) / (X1 - X0), (Y1 - yy) / (Y1 - Y0) * .35) + (BURNING - .5) * .55 + (GRAIN - .5) * .12 - (burn * 1.5 - .14)
            mask &= gap > 0
            paper = paper * (1 - .93 * soft(.10, 0, gap)[..., None]) + soft(.028, .004, gap)[..., None] * colour(1, .45, .12) * 2.2
        frame = np.where(mask[..., None], paper, frame)
    return srgb(frame).tobytes()


if __name__ == "__main__":
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    with Pool(12) as pool:
        for kind in (sys.argv[3] if len(sys.argv) > 3 else "X0,T1,T2,T3").split(","):
            path = out / f"T_{kind}.mp4"
            pipe = subprocess.Popen(["ffmpeg", "-y", "-v", "error", "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}", "-r", str(FPS), "-i", "-", "-c:v", "libx264",
                                     "-preset", "medium", "-crf", "19", "-g", "15", "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(path)], stdin=subprocess.PIPE)
            for n, raw in enumerate(pool.imap(picture, [(kind, n) for n in range(int(LENGTH * FPS))], chunksize=4)):
                pipe.stdin.write(raw)
                if n == int(5.6 * FPS):
                    cv2.imwrite(str(out / f"T_{kind}.jpg"), np.frombuffer(raw, np.uint8).reshape(H, W, 3)[..., ::-1], [cv2.IMWRITE_JPEG_QUALITY, 88])
            pipe.stdin.close()
            pipe.wait()
            print(path.name, path.stat().st_size // 1024, "Ko", flush=True)
