"""Media reminder - a finished visible feature proven by autoplay goes to Poyo unasked (clip + capture).

Hook: PostToolUse (Bash | PowerShell). When a command's output shows an autoplay scenario that PASSED and was filmed
(`VERDICT: PASS` + a `video:` line), adds a reminder to the session, once per run folder. Never blocks.
Why: the rule lived only in memory and was forgotten (tooltip rework, 2026-11-09: « Tu m'as envoyé un clip ? »).

Any failure of the hook itself stays silent: a broken reminder must never disturb work.
Was a PowerShell script until 2026-12-23: its start alone made every command wait half a second.
"""
import json
import os
import re
import sys
import tempfile

SEEN = "cdp_media_reminder_seen.txt"
REMINDER = ("Autoplay PASS filmed ({run}). If this run proves a finished visible feature (not a work / tuning / "
            "network run): BEFORE answering, send Poyo a short clip cut on the useful moment (Discord DM via Robot, it "
            "also lands in the Clawd Medias tab) and the key capture (Medias tab send.py), one sentence each. Recipe: "
            "autoplay skill section 5. Otherwise ignore.")


def reminder(payload: dict) -> str:
    said = payload.get("tool_response")
    if isinstance(said, dict):
        said = "\n".join(str(said[k]) for k in ("stdout", "output", "stderr") if said.get(k))
    if not isinstance(said, str) or not re.search(r"VERDICT:\s*PASS", said, re.I) or not re.search(r"^\s*video:\s*\S", said, re.I | re.M):
        return ""
    m = re.search(r"VERDICT:\s*PASS\s*\(([^)]+)\)", said, re.I)
    run = m.group(1).strip() if m else "unknown"
    path = os.path.join(tempfile.gettempdir(), SEEN)
    if os.path.isfile(path):
        with open(path, encoding="utf-8", errors="replace") as f:
            if run.lower() in (line.rstrip("\r\n").lower() for line in f):
                return ""
    with open(path, "a", encoding="utf-8") as f:
        f.write(run + "\n")
    return REMINDER.format(run=run)


if __name__ == "__main__":
    try:
        text = reminder(json.loads(sys.stdin.buffer.read().decode("utf-8", "replace") or "{}"))
        if text:
            print(json.dumps({"hookSpecificOutput": {"hookEventName": "PostToolUse", "additionalContext": text}}))
    except Exception:
        pass
