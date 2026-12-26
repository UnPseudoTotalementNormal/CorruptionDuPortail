"""serie.py nuit|tour|survol|jour|gauche : every version of the page on that moment, in the running game (png in %TEMP%/cdp-gfx/v1)."""
import os, sys, tempfile
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import ask
OUT = os.path.join(tempfile.gettempdir(), "cdp-gfx", "v1").replace(os.sep, "/")
os.makedirs(OUT, exist_ok=True)
m = sys.argv[1]
night = m in ("nuit", "tour", "survol")
floor = {"tour": .6, "survol": .6, "nuit": .1}.get(m, 0)
lines = []
def shot(name, look, extra=()):
    lines.extend(["use " + look, *extra])
    if night: lines.extend(["hover %d 0" % i for i in range(8)])
    if m == "survol": lines.append("hover 2 1")
    lines.extend(["wait 0.9" if m == "survol" else "wait 0.35", f"shot {OUT}/{name}_{m}.png"])
shot("X0", "X0")
shot("R1", "net")
shot("R2", "ombres" if night else "ombres-jour")
if night:
    shot("R3", "ombres", [f"floor {floor}"])
    for n, h in (("O1", .13), ("O3", .55)):
        shot(n, "ombres", [f"lift all {h}"])
        shot(n + "p", "ombres", [f"lift all {h}", f"floor {floor}"])
else:
    shot("L", "leger")
lines += ["use X0"]
print(ask.ask(lines, 100))
