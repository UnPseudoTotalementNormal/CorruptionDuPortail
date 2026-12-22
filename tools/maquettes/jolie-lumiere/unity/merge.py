"""Joins the studio's .cs files into one (their usings gathered at the top): `unity command run_script` compiles one file.
merge.py <folder> <out.cs>  |  merge.py --show  (prints a run_script answer read on stdin)"""
import glob
import json
import os
import re
import sys

if sys.argv[1] == "--show":
    text = sys.stdin.read()
    try:
        data = json.loads(text)
    except ValueError:
        print(text[:4000]); sys.exit(1)
    if data.get("success"):
        print(data.get("result")); sys.exit(0)
    for item in data.get("diagnostics") or []:
        print(item if isinstance(item, str) else " ".join(str(v) for v in item.values()))
    print(str(data.get("error") or data.get("output") or data)[:3000]); sys.exit(1)

usings, body = set(), []
for path in sorted(glob.glob(sys.argv[1] + "/*.cs")):
    if os.path.basename(path) == "Dump.cs":
        continue
    for line in open(path, encoding="utf-8"):
        if re.match(r"using [\w.]+;\s*$", line):
            usings.add(line.strip())
        else:
            body.append(line)
    body.append("\n")
os.makedirs(os.path.dirname(sys.argv[2]), exist_ok=True)
with open(sys.argv[2], "w", encoding="utf-8") as out:
    out.write("\n".join(sorted(usings)) + "\n" + "".join(body))
