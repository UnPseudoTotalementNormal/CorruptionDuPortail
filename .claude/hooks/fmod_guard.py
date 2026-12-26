"""FMOD guard - the FMOD project and the banks built from it are committed together.

Hook: PreToolUse (Bash | PowerShell). On a `git commit` whose changes touch Assets/FMODBanks or FMODProject, runs
`tools/fmod/banks.py diff` (banks vs project, event by event) on the working tree and blocks the commit (exit 2) if they
disagree. Same check as the CI job .github/workflows/fmod-sync.yml, caught before the push.
Why: banks were once built from a project copy never committed; rebuilding from the repo then lost the menu music.

Any failure of the hook itself lets the commit through: a broken guard must never block work.
Was a PowerShell script until 2026-12-23: its start alone made every command wait half a second.
"""
import json
import os
import re
import shutil
import subprocess
import sys

COMMIT = re.compile(r"\bgit\b(\s+-C\s+\S+)?(\s+-c\s+\S+)*\s+commit\b", re.I)
REPO_C = re.compile(r"""\bgit\s+-C\s+("([^"]+)"|'([^']+)'|(\S+))""", re.I)
REPO_CD = re.compile(r"""(?:^|[;&|]\s*)(?:cd|Set-Location)\s+("([^"]+)"|'([^']+)'|([^\s;&|]+))""", re.I)
ALL = re.compile(r"\scommit\b.*\s(-a\b|--all\b|-[a-zA-Z]*a[a-zA-Z]*\s)", re.I)
ADD = re.compile(r"[\"'\s]add\s|^git add\s", re.I)
WHY = """FMOD guard: the banks in Assets/FMODBanks and the project in FMODProject/ disagree (tools/fmod/banks.py diff):
{out}

banks_only / renamed: the banks were built from a project that is not the committed one. project_only: the
project has events never built. Fix: build every bank from this project (tools/fmod/fmod.sh build), then commit
FMODProject/ and Assets/FMODBanks/ together. See tools/fmod/README.md."""


def run(*cmd: str) -> tuple[int, str]:
    p = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, text=True, encoding="utf-8", errors="replace",
                       creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
    return p.returncode, p.stdout


def commit_changes(payload: dict, *paths: str) -> tuple[str, list[str]]:
    """(repository, files under `paths` that this command commits); ("", []) when it is not a commit."""
    cmd = str((payload.get("tool_input") or {}).get("command") or "")
    if not COMMIT.search(cmd) or re.search("--dry-run", cmd, re.I):
        return "", []
    # Repository the commit runs in: `git -C <dir>`, else `cd <dir> &&`, else the hook cwd.
    m = REPO_C.search(cmd) or REPO_CD.search(cmd)
    repo = re.sub(r"^/([a-zA-Z])/(.*)$", r"\1:/\2", next(g for g in m.groups()[1:] if g) if m else str(payload.get("cwd") or ""))
    if not repo or not os.path.exists(repo):
        return "", []
    if ADD.search(cmd[:COMMIT.search(cmd).start()]):  # `git add … && git commit`: nothing is staged yet
        code, changed = run("git", "-C", repo, "status", "--porcelain", "-uall", "--", *paths)
    else:
        code, changed = run("git", "-C", repo, "diff", "HEAD" if ALL.search(cmd) else "--cached", "--name-only", "--", *paths)
    return repo, [] if code else changed.splitlines()


def problem(payload: dict) -> str:
    repo, changed = commit_changes(payload, "Assets/FMODBanks", "FMODProject")
    script = os.path.join(repo, "tools", "fmod", "banks.py")
    if not changed or not os.path.isfile(script):
        return ""
    code, out = run(shutil.which("python") or sys.executable, script, "diff")
    return WHY.format(out=out.strip()) if code == 1 else ""  # another code: the checker itself broke, let the commit through


if __name__ == "__main__":
    try:
        why = problem(json.loads(sys.stdin.buffer.read().decode("utf-8", "replace") or "{}"))
    except Exception:
        why = ""
    if why:
        sys.stderr.buffer.write((why + "\n").encode("utf-8", "replace"))
        sys.exit(2)
