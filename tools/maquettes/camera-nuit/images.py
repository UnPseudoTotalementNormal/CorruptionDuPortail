"""Range les captures d'une partie d'essai (scénarios night-view-8 et night-view-14) dans img/, au format de vue.js.

python images.py <dossier de la partie> <préfixe>     préfixe vide pour 8 joueurs, « plein- » pour 14.
"""
import sys
import re
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
from PIL import Image

HERE = Path(__file__).resolve().parent


def one(job):
    src, dst, size, quality = job
    dst.parent.mkdir(parents=True, exist_ok=True)
    im = Image.open(src).convert("RGB")
    if im.size != size:
        im = im.resize(size, Image.LANCZOS)
    im.save(dst, quality=quality, method=4)
    return dst.stat().st_size


def main(run, prefix=""):
    jobs = []
    for f in sorted(Path(run).rglob("nv-*.jpg")):
        name = f.stem[3:]
        if m := re.fullmatch(r"(\w+)-grid-(\d+)-(\d)-(\d)", name):
            scene, lean, r, c = m.groups()
            jobs.append((f, HERE / "img" / (prefix + scene) / f"g{lean}" / f"{r}-{c}.webp", (1280, 720), 70))
        elif m := re.fullmatch(r"(\w+)-(lean|raw|turned)-(\d+)", name):
            scene, kind, lean = m.groups()
            if prefix and scene == "turn" and int(lean) % 2:
                continue  # la table pleine : une image tous les 2 degrés
            if kind != "lean" and (prefix or int(lean) != 80 or kind == "raw"):
                continue
            big = int(lean) in (90, 80, 70)  # celles qu'on regarde arrêtées
            jobs.append((f, HERE / "img" / (prefix + scene) / f"{'' if kind == 'lean' else kind}{lean}.webp",
                         (1600, 900) if big else (1280, 720), 84 if big else 74))
    with ThreadPoolExecutor(8) as pool:
        total = sum(pool.map(one, jobs))
    print(f"{len(jobs)} images, {total / 1e6:.1f} Mo")


if __name__ == "__main__":
    main(*sys.argv[1:])
