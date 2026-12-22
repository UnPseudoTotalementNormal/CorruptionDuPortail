"""Downloads CC0 stand-in props and textures (polyhaven.com) for the lighting studio, 1k, into <out>/<asset>/, and bakes
URP mask maps (R = metallic, A = smoothness). Stand-ins only: never imported in the game."""
import json, sys, urllib.request, concurrent.futures as cf
from pathlib import Path
from PIL import Image

out = Path(sys.argv[1]); out.mkdir(parents=True, exist_ok=True)
MODELS = sys.argv[2].split(',') if sys.argv[2] else []
TEXTURES = sys.argv[3].split(',') if len(sys.argv) > 3 and sys.argv[3] else []
UA = {"User-Agent": "asset-browser/1.0"}


def get(url, path):
    if path.exists() and path.stat().st_size > 0:
        return
    path.parent.mkdir(parents=True, exist_ok=True)
    with urllib.request.urlopen(urllib.request.Request(url, headers=UA), timeout=60) as r:
        data = r.read()
    path.write_bytes(data)


def files(asset):
    with urllib.request.urlopen(urllib.request.Request(f"https://api.polyhaven.com/files/{asset}", headers=UA), timeout=40) as r:
        return json.load(r)


def mask(folder, asset, rough, metal):
    r = Image.open(rough).convert("L")
    m = Image.open(metal).convert("L").resize(r.size) if metal else Image.new("L", r.size, 0)
    Image.merge("RGBA", (m, m, m, r.point(lambda v: 255 - v))).save(folder / f"{asset}_mask.png")


def model(asset):
    f = files(asset); d = out / asset
    fbx = f["fbx"]["1k"]["fbx"]
    get(fbx["url"], d / f"{asset}.fbx")
    names = []
    for rel, inc in fbx.get("include", {}).items():
        name = Path(rel).name
        if name.lower().endswith(".exr"):
            continue
        get(inc["url"], d / name); names.append(name)
    # The fbx only names some maps as .exr: take their jpg / png twin.
    for key, tag in (("nor_gl", "nor_gl"), ("Rough", "rough"), ("Metal", "metal"), ("arm", "arm")):
        if key in f and "1k" in f[key] and not any(tag in n.lower() for n in names):
            kinds = f[key]["1k"]; kind = "jpg" if "jpg" in kinds else "png" if "png" in kinds else None
            if kind:
                name = f"{asset}_{tag}_1k.{kind}"; get(kinds[kind]["url"], d / name); names.append(name)
    return asset, names


def texture(asset, res="2k"):
    f = files(asset); d = out / asset; names = []
    for key, tag in (("Diffuse", "diff"), ("nor_gl", "nor"), ("Rough", "rough"), ("AO", "ao")):
        if key in f and res in f[key]:
            get(f[key][res]["jpg"]["url"], d / f"{asset}_{tag}.jpg"); names.append(tag)
    if (d / f"{asset}_rough.jpg").exists():
        mask(d, asset, d / f"{asset}_rough.jpg", None)
    return asset, names


with cf.ThreadPoolExecutor(12) as ex:
    jobs = [ex.submit(model, a) for a in MODELS] + [ex.submit(texture, a) for a in TEXTURES]
    for j in cf.as_completed(jobs):
        try: print(*j.result())
        except Exception as e: print("ERR", e)
