"""Sounds Drive guard - a sound that enters the game has its place in the team's sounds Drive.

Hook: PreToolUse (Bash | PowerShell). On a `git commit` that touches FMODProject or tools/sound/drive.json, runs
`tools/sound/drive.py check` and blocks the commit (exit 2) when an FMOD event has no place there.
Why: Poyo wants every sound Wouh has not approved in the Drive folder made for them, from 2026-12-26 on, whichever
session adds it. The upload itself is done by the watcher of tools/build/local_ci.py once the commit is on Dev.

Any failure of the hook itself lets the commit through: a broken guard must never block work.
"""
import json
import os
import shutil
import sys

from fmod_guard import commit_changes, run

WHY = """Sounds Drive guard: tools/sound/drive.json does not say where these sounds go in the team's Drive:
{out}

Add each event to `sounds` ("to": "<role or Générale>/<moment>/<name in French>", same folders as the entries there;
"as": "mix" for an event made of layers), or its audio files to `wouh` when Wouh made or approved them. Nothing to
upload by hand: it leaves by itself once on Dev. See tools/sound/README.md, « Sounds waiting for Wouh »."""


def problem(payload: dict) -> str:
    repo, changed = commit_changes(payload, "FMODProject", "tools/sound/drive.json")
    script = os.path.join(repo, "tools", "sound", "drive.py")
    if not changed or not os.path.isfile(script):
        return ""
    code, out = run(shutil.which("python") or sys.executable, "-X", "utf8", script, "check")
    # Another code, or a traceback: the checker itself broke, let the commit through.
    return WHY.format(out=out.strip()) if code == 1 and "Traceback" not in out else ""


if __name__ == "__main__":
    try:
        why = problem(json.loads(sys.stdin.buffer.read().decode("utf-8", "replace") or "{}"))
    except Exception:
        why = ""
    if why:
        sys.stderr.buffer.write((why + "\n").encode("utf-8", "replace"))
        sys.exit(2)
