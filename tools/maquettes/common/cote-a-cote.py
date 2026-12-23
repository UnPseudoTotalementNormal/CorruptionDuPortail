"""La référence et la variante sur une même planche, à la même taille, avec leurs chiffres ; ou une loupe sur une capture.

    cote-a-cote.py <reference> <variante> <planche.png>
    cote-a-cote.py --loupe <capture> <loupe.png> <x,y,l,h> [<x,y,l,h> ...]     (pixels de la capture)

Chiffres : lumière moyenne (0 à 255), part de l'image éclairée, saturation, rouge pour 1 de bleu, couleur moyenne de ce qui
est éclairé. Un écart se lit d'une ligne à l'autre ; ce qu'il veut dire se voit sur la planche. PIL seul.
"""
import sys

try:
    from PIL import Image
except ImportError:
    raise SystemExit("Pillow manque : pip install pillow (ou comparer à l'œil, les deux images ouvertes l'une après l'autre)")


def chiffres(im: Image.Image) -> dict[str, str]:
    px = list(im.convert("RGB").resize((240, max(1, round(240 * im.height / im.width)))).tobytes())
    rgb = list(zip(px[0::3], px[1::3], px[2::3]))
    lum = [.2126 * r + .7152 * g + .0722 * b for r, g, b in rgb]
    lit = [c for c, l in zip(rgb, lum) if l > 18] or rgb  # le noir n'a pas de couleur à comparer
    r, g, b = (sum(c) / len(lit) for c in zip(*lit))
    sat = sum((max(c) - min(c)) / max(1, max(c)) for c in lit) / len(lit)
    f = lambda v, d=0: f"{v:.{d}f}".replace(".", ",")
    return {"taille": f"{im.width} x {im.height}", "lumière moyenne": f(sum(lum) / len(lum)),
            "part éclairée": f(100 * sum(l > 18 for l in lum) / len(lum)) + " %", "saturation": f(100 * sat) + " %",
            "rouge pour 1 de bleu": f(r / max(1, b), 1), "couleur moyenne": f"#{round(r):02x}{round(g):02x}{round(b):02x}"}


def planche(images: list[Image.Image], sortie: str, haut: int = 900) -> None:
    ims = [i.resize((max(1, round(i.width * haut / i.height)), haut), Image.LANCZOS) for i in images]
    if sum(i.width for i in ims) > 2400:  # lisible d'un coup : pas plus large que ce qu'une relecture voit en entier
        k = 2400 / sum(i.width for i in ims)
        ims = [i.resize((round(i.width * k), round(i.height * k)), Image.LANCZOS) for i in ims]
    o = Image.new("RGB", (sum(i.width for i in ims) + 16 * (len(ims) - 1), max(i.height for i in ims)), "white")
    x = 0
    for i in ims:
        o.paste(i, (x, 0))
        x += i.width + 16
    o.save(sortie)
    print(sortie, o.size)


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    a = sys.argv[1:]
    if len(a) >= 4 and a[0] == "--loupe":
        im = Image.open(a[1]).convert("RGB")
        zones = [tuple(map(int, z.split(","))) for z in a[3:]]
        planche([im.crop((x, y, x + l, y + h)) for x, y, l, h in zones], a[2])
    elif len(a) == 3:
        ref, var = (Image.open(p).convert("RGB") for p in a[:2])
        c, d = chiffres(ref), chiffres(var)
        for k in c:
            print(f"{k:22} {c[k]:>14} {d[k]:>14}")
        planche([ref, var], a[2])
    else:
        raise SystemExit(__doc__)


if __name__ == "__main__":
    main()
