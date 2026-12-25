"""ask.py <file of commands | -> : plays them in the running game (autoplay -autoplay-gfx-live), prints its answer.
Folder of the exchange: %TEMP%/cdp-gfx. "#name" sections of looks.txt are expanded by "look #name"."""
import os, sys, time, re, tempfile
sys.stdout.reconfigure(encoding="utf-8")
D = os.path.join(tempfile.gettempdir(), "cdp-gfx")
HERE = os.path.dirname(os.path.abspath(__file__))
def looks():
    out, name = {}, None
    for line in open(os.path.join(HERE, "looks.txt"), encoding="utf-8"):
        line = line.split("//")[0].rstrip()
        if line.startswith("["): name = line.strip("[] "); out[name] = []
        elif line.strip() and name: out[name].append(line.strip())
    return out
def expand(lines):
    book = looks() if os.path.exists(os.path.join(HERE, "looks.txt")) else {}
    for line in lines:
        m = re.match(r"\s*use\s+(\S+)", line)
        if m:
            yield "reset"
            yield from expand(book[m[1]]) if m[1] in book else sys.exit("no look " + m[1])
        elif re.match(r"\s*with\s+(\S+)", line): yield from expand(book[line.split()[1]])
        else: yield line.rstrip("\n")
def ask(lines, timeout=100):
    done = os.path.join(D, "done.txt")
    if os.path.exists(done): os.remove(done)
    tmp = os.path.join(D, "ask.tmp")
    open(tmp, "w", encoding="utf-8").write("\n".join(expand(lines)))
    os.replace(tmp, os.path.join(D, "ask.txt"))
    t = time.time()
    while not os.path.exists(done):
        if time.time() - t > timeout: return "TIMEOUT"
        time.sleep(.1)
    time.sleep(.15)
    return open(done, encoding="utf-8-sig").read()
if __name__ == "__main__":
    src = sys.stdin.readlines() if sys.argv[1] == "-" else open(sys.argv[1], encoding="utf-8").readlines()
    print(ask(src))
