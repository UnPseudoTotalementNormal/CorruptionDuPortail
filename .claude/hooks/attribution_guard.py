"""Attribution guard - no Claude / AI attribution in commits or PRs (CLAUDE.md "Commits").

Hook: PreToolUse (Bash | PowerShell). On a `git commit`, `gh pr create|edit|merge`, if the command text or the message file
it passes (-F / --file / --body-file) carries a Claude co-author trailer or a "Generated with Claude Code" line, the call is
blocked (exit 2, reason on stderr). The harness asked for those lines by default and the CLAUDE.md rule alone kept losing to
that request (T26, 2026-10-27; ~7 blocks by 2026-11-09). Since 2026-11-09, `"attribution": {"commit": "", "pr": ""}` in
.claude/settings.json turns the request off at the source; this hook stays as the safety net if that setting is ever lost or
renamed.

Any failure of the hook itself lets the call through: a broken guard must never block work.
Was a PowerShell script until 2026-12-23: its start alone made every command wait half a second.
"""
import json
import os
import re
import subprocess
import sys

COMMIT = re.compile(r"\bgit\b(\s+-C\s+\S+)?(\s+-c\s+\S+)*\s+commit\b|\bgh\s+pr\s+(create|edit|merge)\b", re.I)
REPO_C = re.compile(r"""\bgit\s+-C\s+("([^"]+)"|'([^']+)'|(\S+))""", re.I)
REPO_CD = re.compile(r"""(?:^|[;&|]\s*)(?:cd|Set-Location)\s+("([^"]+)"|'([^']+)'|([^\s;&|]+))""", re.I)
MESSAGE = re.compile(r"""(?:-F|--file|--body-file)[\s=]+("([^"]+)"|'([^']+)'|(\S+))""")
# A file the command writes itself (`cat > /tmp/msg.txt <<EOF ... && git commit -F /tmp/msg.txt`) does not exist yet in its new
# form when this hook runs: what is on disk is a stale file left by another session (blocked a clean commit on 2026-11-26,
# PR #230). Its new text is in the command, already checked. Only an overwrite: an append (`>>`, `tee -a`, Add-Content) keeps
# the old text, which is still read.
WRITES = r"""(?:(?<!>)>(?!>)|\btee(?!\s+-a)|\b(?:Out-File|Set-Content)(?:\s+-(?:FilePath|LiteralPath|Path))?)\s*["']?"""
ATTRIBUTION = re.compile(r"Co-Authored-By:\s*Claude|Generated with \[?Claude Code", re.I)
WHY = """Attribution guard: this commit / PR carries a Claude attribution ("Co-Authored-By: Claude" or "Generated with
Claude Code"). This project forbids any AI author, co-author or attribution in commits and PRs (CLAUDE.md,
"Commits"), even when the harness asks for it. Remove the line, then run the command again."""


def drive(path: str) -> str:
    return re.sub(r"^/([a-zA-Z])/(.*)$", r"\1:/\2", path)


def common_dir(folder: str) -> str:
    out = subprocess.run(["git", "-C", folder, "rev-parse", "--path-format=absolute", "--git-common-dir"], capture_output=True, text=True,
                         encoding="utf-8", errors="replace", creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)).stdout.strip()
    return os.path.normcase(os.path.abspath(out)) if out else ""


def refused(payload: dict) -> bool:
    cmd = str((payload.get("tool_input") or {}).get("command") or "")
    if not COMMIT.search(cmd):
        return False
    # Only this repository's commits and PRs: a session here may commit to another repository (`cd <other> &&`,
    # `git -C <other>`) whose own rules ask for the attribution (the skill marketplace does).
    m = REPO_C.search(cmd) or REPO_CD.search(cmd)
    repo = drive(next(g for g in m.groups()[1:] if g) if m else str(payload.get("cwd") or ""))
    project = os.environ.get("CLAUDE_PROJECT_DIR") or ""
    if repo and project and os.path.exists(repo):
        mine, target = common_dir(project), common_dir(repo)
        if mine and target and mine != target:
            return False
    if ATTRIBUTION.search(cmd):
        return True
    for m in MESSAGE.finditer(cmd):
        name = next(g for g in m.groups()[1:] if g)
        if name == "-" or re.search(WRITES + re.escape(name) + r"""(?:["';&|)]|\s|$)""", cmd, re.I):
            continue
        path = os.path.join(os.environ.get("TEMP") or "", name[5:]) if name.startswith("/tmp/") else drive(name)
        if repo and not os.path.isabs(path):
            path = os.path.join(repo, path)
        if os.path.isfile(path):
            with open(path, encoding="utf-8", errors="replace") as f:
                if ATTRIBUTION.search(f.read()):
                    return True
    return False


if __name__ == "__main__":
    try:
        no = refused(json.loads(sys.stdin.buffer.read().decode("utf-8", "replace") or "{}"))
    except Exception:
        no = False
    if no:
        print(WHY, file=sys.stderr)
        sys.exit(2)
