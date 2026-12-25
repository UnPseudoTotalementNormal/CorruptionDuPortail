"""captures.py : one picture per variant of v1.html, the page on a PC and on a phone, all at once (headless Edge)."""
import os, subprocess, tempfile
from concurrent.futures import ThreadPoolExecutor
from PIL import Image
EDGE = "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"
U = "http://127.0.0.1:5198/reglages-graphiques/v1.html"
T = os.path.join(tempfile.gettempdir(), "mk").replace(os.sep, "/")
OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "captures", "v1")
os.makedirs(T, exist_ok=True); os.makedirs(OUT, exist_ok=True)
tel = T + "/tel.html"
open(tel, "w").write(f'<body style=margin:0><iframe src="{U}" width=412 height=7600 style=border:0>')
jobs = {"X0": (U + "?only=X0", "1600,900"), "tel": ("file:///" + tel, "412,7600"), "page": (U, "1200,5200"),
        "R2_loupe": (U + "?only=R2&loupe=1", "1600,900"), "R2_vote": (U + "?only=R2&loupe=1&moment=jour", "1600,900")}
for v in ("R1", "R2", "R3"): jobs[v] = (f"{U}?only={v}&cut=0", "1600,900")
for v in ("O1", "O2", "O3", "P2"): jobs[v] = (f"{U}?only={v}&cut=0.5", "1600,900")
def shoot(item):
    name, (url, size) = item
    subprocess.run([EDGE, "--headless=new", "--use-angle=d3d11", "--ignore-gpu-blocklist", f"--user-data-dir={T}/p_{name}", "--hide-scrollbars",
                    "--force-device-scale-factor=1", f"--window-size={size}", "--virtual-time-budget=4000", f"--screenshot={T}/{name}.png", url],
                   capture_output=True, timeout=50)
    im = Image.open(f"{T}/{name}.png").convert("RGB")
    if name not in ("tel", "page"): im.resize((1200, 675), Image.LANCZOS).save(f"{OUT}/{name}.jpg", quality=88)
    return name, im.size
with ThreadPoolExecutor(4) as pool: print(list(pool.map(shoot, jobs.items())))
im = Image.open(T + "/tel.png").convert("RGB"); w, h = im.size; n = 5; part = h // n
sheet = Image.new("RGB", ((w + 10) * n, part)); [sheet.paste(im.crop((0, i * part, w, (i + 1) * part)), (i * (w + 10), 0)) for i in range(n)]
sheet.save(T + "/tel_s.jpg", quality=88)
im = Image.open(T + "/page.png").convert("RGB"); im.crop((0, 0, 1200, 1900)).save(T + "/page1.jpg", quality=85); im.crop((0, 3000, 1200, 5200)).save(T + "/page2.jpg", quality=85)
