"""film.py loop <out.mp4> <look> <level> <decor> <width> <height> <crf>  : one closed loop (the cats' idle, 4.04 s), in short runs
film.py pano <out.jpg> <look> <decor>                                   : the head-turn picture (yaw, pitch), stitched from tiles
film.py still <out.jpg> <look> <level> <decor> <loop> <yaw> <pitch>     : one picture
Frames go to the temp folder and are removed once the film is made. Renders in this checkout's own headless editor."""
import json
import math
import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

import cv2
import numpy as np

here = Path(__file__).resolve().parent
BASH = r"C:\Program Files\Git\bin\bash.exe"
FRAMES, FPS = 121, 121 / 4.041667

# The panorama: the player's yaw reaches 75 degrees each side of the rest, and the screen 42.5 more; pitch around the rest.
PANO_W, PANO_H, SPAN_YAW, SPAN_PITCH, REST = 4096, 1792, 235.0, 102.8, 7.34
STEP, V_FOV, TILE_H = 26.0, 104.0, 3600


def unity(entry, *args):
    out = subprocess.run([BASH, str(here.parent / "unity/run.sh"), entry, json.dumps(list(args))], capture_output=True, text=True,
                         encoding="utf-8", env={**os.environ, "T": "110000"})
    text = out.stdout.strip()
    if out.returncode or text.startswith("ERROR") or "rror" in text[:200]:
        raise SystemExit(f"{entry}: {text}\n{out.stderr}")
    return text


def scratch(name):
    folder = Path(tempfile.gettempdir()) / "jolie-lumiere" / name
    shutil.rmtree(folder, ignore_errors=True)
    folder.mkdir(parents=True)
    return folder


def loop(out, look, level, decor, width, height, crf):
    out = Path(out); folder = scratch(out.stem)
    for start in range(0, FRAMES, 30):
        print(unity("Film.Loop", look, int(level), int(decor), folder.as_posix(), start, min(start + 30, FRAMES), FRAMES, int(width), int(height), 56), flush=True)
    out.parent.mkdir(parents=True, exist_ok=True)
    subprocess.run(["ffmpeg", "-y", "-v", "error", "-framerate", f"{FPS:.4f}", "-i", str(folder / "%03d.png"), "-c:v", "libx264", "-profile:v", "high",
                    "-preset", "slow", "-crf", str(crf), "-pix_fmt", "yuv420p", "-movflags", "+faststart", str(out)], check=True)
    if int(width) == 1600:
        cv2.imwrite(str(out.with_suffix(".jpg")), cv2.imread(str(folder / "000.png")), [cv2.IMWRITE_JPEG_QUALITY, 88])
    shutil.rmtree(folder)
    print(out.name, out.stat().st_size // 1024, "Ko")


def pano(out, look, decor):
    out = Path(out); folder = scratch(out.stem)
    reach = math.ceil((SPAN_YAW / 2 - STEP / 2) / STEP)
    focal = TILE_H / 2 / math.tan(math.radians(V_FOV / 2))
    tile_w = 2 * round(focal * math.tan(math.radians(38)))
    for first in range(-reach, reach + 1, 3):
        print(unity("Film.Pano", look, int(decor), folder.as_posix(), first, min(first + 2, reach), STEP, V_FOV, tile_w, TILE_H, 56), flush=True)
    yaw = np.radians((np.arange(PANO_W) + .5) / PANO_W * SPAN_YAW - SPAN_YAW / 2)
    pitch = np.radians(REST + (np.arange(PANO_H) + .5) / PANO_H * SPAN_PITCH - SPAN_PITCH / 2)   # + = down
    yaw, pitch = np.meshgrid(yaw, pitch)
    total = np.zeros((PANO_H, PANO_W, 3), np.float32); weight = np.zeros((PANO_H, PANO_W, 1), np.float32)
    rest = math.radians(REST)
    for i in range(-reach, reach + 1):
        tile = cv2.imread(str(folder / f"{i + 20:02d}.png")).astype(np.float32)
        a = yaw - math.radians(i * STEP)
        x, y, z = np.cos(pitch) * np.sin(a), -np.sin(pitch), np.cos(pitch) * np.cos(a)
        up, ahead = y * math.cos(rest) + z * math.sin(rest), z * math.cos(rest) - y * math.sin(rest)
        good = ahead > .05
        u = np.where(good, tile_w / 2 + focal * x / np.maximum(ahead, .05), -9).astype(np.float32) - .5
        v = np.where(good, TILE_H / 2 - focal * up / np.maximum(ahead, .05), -9).astype(np.float32) - .5
        seen = cv2.remap(cv2.GaussianBlur(tile, (0, 0), .7), u, v, cv2.INTER_LINEAR, borderMode=cv2.BORDER_REPLICATE)
        w = np.clip((math.radians(STEP / 2 + 5) - np.abs(a)) / math.radians(10), 0, 1)
        w = np.where(good & (u > 0) & (u < tile_w - 1) & (v > -2) & (v < TILE_H + 1), w * w * (3 - 2 * w), 0)[..., None]
        total += seen * w; weight += w
    image = np.clip(total / np.maximum(weight, 1e-4), 0, 255).astype(np.uint8)
    out.parent.mkdir(parents=True, exist_ok=True)
    cv2.imwrite(str(out), image, [cv2.IMWRITE_JPEG_QUALITY, 84, cv2.IMWRITE_JPEG_PROGRESSIVE, 1])
    shutil.rmtree(folder)
    print(out.name, out.stat().st_size // 1024, "Ko, holes", int((weight < .5).sum()))


def still(out, look, level, decor, at, yaw, pitch):
    out = Path(out); folder = scratch(out.stem)
    unity("Film.Still", look, int(level), int(decor), float(at), float(yaw), float(pitch), (folder / "s.png").as_posix(), 1600, 900, 64)
    out.parent.mkdir(parents=True, exist_ok=True)
    cv2.imwrite(str(out), cv2.imread(str(folder / "s.png")), [cv2.IMWRITE_JPEG_QUALITY, 88])
    shutil.rmtree(folder)
    print(out.name, out.stat().st_size // 1024, "Ko")


{"loop": loop, "pano": pano, "still": still}[sys.argv[1]](*sys.argv[2:])
