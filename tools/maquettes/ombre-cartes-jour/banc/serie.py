"""serie.py <prefix> <yaw> <pitch> [look ...] : each look of looks.txt in the running game, as png in %TEMP%/cdp-gfx/ombre."""
import importlib.util, os, sys, tempfile
HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("ask", os.path.join(HERE, "../../reglages-graphiques/banc/ask.py"))
ask = importlib.util.module_from_spec(spec); spec.loader.exec_module(ask)
ask.HERE = HERE
OUT = os.path.join(tempfile.gettempdir(), "cdp-gfx", "ombre").replace(os.sep, "/")
os.makedirs(OUT, exist_ok=True)
prefix, yaw, pitch = sys.argv[1:4]
lines = [f"look {yaw} {pitch}", "wait 0.8"]
for look in sys.argv[4:] or ["X0", "A1", "A2", "A3", "A4"]:
    lines += [f"use {look}", "wait 0.3", f"shot {OUT}/{prefix}_{look}.png"]
print(ask.ask(lines, 60))
