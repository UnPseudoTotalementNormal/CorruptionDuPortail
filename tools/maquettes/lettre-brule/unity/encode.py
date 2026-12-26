"""encode.py <run folder> [round]: the takes filmed by film.sh (rec-*-letter.film-<word>/) -> video/v<round>_<word>.mp4 (60 pictures a
second, 1280 x 720) and one still each in captures/v<round>/. The corner's « Development Build » mark is painted out."""
import glob
import os
import re
import subprocess
import sys

from PIL import Image

HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..")
run, turn = sys.argv[1], sys.argv[2] if len(sys.argv) > 2 else "1"
IDS = {"candle": ("A1", 124), "front": ("A2", 128), "table": ("A3", 96), "candle-asleep": ("dort", 128)}
os.makedirs(os.path.join(OUT, "captures", "v" + turn), exist_ok=True)
os.makedirs(os.path.join(OUT, "video"), exist_ok=True)
jobs = []
for d in sorted(glob.glob(os.path.join(run, "rec-*-letter.film-*"))):
    word = re.sub(r".*letter\.film-", "", os.path.basename(d))
    frames = sorted(glob.glob(os.path.join(d, "f*.png")))
    ident, still = IDS[word]
    vf = "drawbox=x=1480:y=876:w=120:h=22:color=black:t=fill,scale=1280:720:flags=lanczos"
    jobs.append(subprocess.Popen(["ffmpeg", "-y", "-v", "error", "-framerate", "60", "-i", os.path.join(d, "f%03d.png"), "-vf", vf, "-c:v", "libx264", "-preset", "slow", "-crf", "18",
                                  "-pix_fmt", "yuv420p", "-movflags", "+faststart", os.path.join(OUT, "video", f"v{turn}_{word}.mp4")]))
    i = Image.open(frames[still]).convert("RGB")
    i.paste((0, 0, 0), (1480, 876, 1600, 898))
    i.resize((1280, 720), Image.LANCZOS).save(os.path.join(OUT, "captures", "v" + turn, ident + ".jpg"), quality=88)
    print(word, len(frames))
for j in jobs:
    j.wait()
