"""textures.py : how the pictures shown in the room are imported (mipmaps, filter, size), from their .meta files."""
import re, glob, os
from collections import Counter
from PIL import Image

guid = {}
for m in glob.glob("Assets/**/*.meta", recursive=True):
    if re.search(r"\.(png|jpe?g|tga|psd|webp)\.meta$", m, re.I):
        t = open(m, encoding="utf8", errors="ignore").read()
        guid[re.search(r"guid: (\w+)", t)[1]] = (m.replace(os.sep, "/"), t)

def field(t, k):
    r = re.search(k + r": (-?\d+)", t)
    return r[1] if r else "?"

def info(m, t):
    try: s = Image.open(m[:-5]).size
    except Exception: s = "?"
    return f"{m[7:-5]} {s} mip={field(t,'enableMipMap')} aniso={field(t,'aniso')} filter={field(t,'filterMode')} max={field(t,'maxTextureSize')} comp={field(t,'textureCompression')}"

c = open("Assets/Prefabs/Card.prefab", encoding="utf8").read()
print("== Card.prefab")
for g in dict.fromkeys(re.findall(r"guid: (\w+)", c)):
    if g in guid: print(info(*guid[g]))
print("== by folder")
k = Counter()
for m, t in guid.values():
    if re.search("Plugins|Samples|TextMesh", m): continue
    k[("/".join(m.split("/")[1:4]), "type" + field(t, "textureType"), "mip" + field(t, "enableMipMap"))] += 1
for a, b in sorted(k.items()): print(b, *a)
