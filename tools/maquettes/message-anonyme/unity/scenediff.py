"""scenediff.py : what changed in GameScene since the last commit, object by object (the raw diff is mostly blocks moved around)."""
import re, subprocess
P = "Assets/Scenes/GameScene.unity"
def docs(t):
    return {m.group(1): m.group(2) for m in re.finditer(r"^--- !u!\d+ &(-?\d+)[^\n]*\n(.*?)(?=^--- !u!|\Z)", t.replace("\r\n", "\n"), re.S | re.M)}
a = docs(subprocess.run(["git", "show", "HEAD:" + P], capture_output=True).stdout.decode("utf-8", "replace"))
b = docs(open(P, encoding="utf-8", errors="replace").read())
def name(d, k):
    t = d.get(k, ""); g = re.search(r"m_GameObject: \{fileID: (\d+)", t)
    n = re.search(r"m_Name: (.+)", d.get(g.group(1), "") if g else t)
    return t.split(":")[0] + " " + (n.group(1) if n else "?")
print("removed", len(a.keys() - b.keys()), "added", len(b.keys() - a.keys()))
for k in a.keys() & b.keys():
    if a[k] != b[k]:
        x, y = a[k].splitlines(), b[k].splitlines()
        print("~", name(b, k), k, "|", [l.strip() for l in y if l not in x][:4], "<-", [l.strip() for l in x if l not in y][:4])
print(sorted({name(a, k) for k in a.keys() - b.keys()})[:40])
import sys
if "--tidy" in sys.argv:  # the same scene in its committed order, without the layout noise Unity adds to untouched prefabs
    head = subprocess.run(["git", "show", "HEAD:" + P], capture_output=True).stdout.decode("utf-8").replace("\r\n", "\n")
    now = open(P, encoding="utf-8").read().replace("\r\n", "\n")
    cut = lambda t: re.split(r"(?=^--- !u!)", t, flags=re.M)
    key = lambda p: re.match(r"--- !u!\d+ &(-?\d+)", p).group(1)
    H, N = cut(head), cut(now); new = {key(p): p for p in N[1:]}; old = {key(p) for p in H[1:]}
    out, added = [N[0]], [p for p in N[1:] if key(p) not in old]
    for p in H[1:]:
        k = key(p)
        if k in new: out.append(new[k] if name(b, k).split(" ", 1)[1] in ("SendMessagePanel", "KeyHints") else p)
        if name(b, k) == "CanvasGroup SendMessagePanel": out += added; added = []
    assert not added
    open(P, "w", encoding="utf-8", newline="\n").write("".join(out))
    print("tidied")
