"""The sounds Wouh has not approved yet, filed in the team's sounds Drive (folder « Ajout de l'IA / Placeholder dev »).

  python tools/sound/drive.py check              every FMOD event has its place in drive.json (the commit hook runs this)
  python tools/sound/drive.py list               what goes where, what is already sent
  python tools/sound/drive.py push [--dry-run]   send what is new or changed, archive what the game no longer plays

`push` runs by itself: the watcher of tools/build/local_ci.py calls it when the FMOD project changes on Dev. drive.json
says where each event goes. What is sent, per event ("as"):
  takes (default)  its audio file, or one numbered file per random take
  mix              the event exactly as the game plays it (rendered from the banks), and its parts in « Morceaux »
  files            its audio files under their own names (a source of the team, kept recognizable)
A file already sent and unchanged is never sent again: once Wouh moves it to one of his folders, or removes it, it stays
gone. A sound taken out of the game, or replaced by a new version, is never deleted: it moves to « Archive », under the
same folders, with the date (asked by Poyo, 2026-12-26). What was sent is remembered on this PC (%LOCALAPPDATA%/CdpLocalCI/sounds_drive.json).

rclone remote: `gdrive-sons`, scope drive.file (sees only the files it created), with the game's own Google client.
"""
import argparse
import datetime
import glob
import hashlib
import json
import os
import shutil
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
from concurrent.futures import ThreadPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, "..", ".."))
sys.path.insert(0, os.path.join(ROOT, "tools", "fmod"))
import banks  # noqa: E402

ASSETS = os.path.join(banks.PROJECT, "Assets")
CONF = json.load(open(os.path.join(HERE, "drive.json"), encoding="utf-8"))
STATE = os.path.join(os.environ.get("LOCALAPPDATA", os.path.expanduser("~")), "CdpLocalCI", "sounds_drive.json")
MODES = ("takes", "mix", "files")
PIECES = "Morceaux"
ARCHIVE = "Archive"


def event_files():
    """{event path: [audio files of the FMOD project it plays]}."""
    meta = os.path.join(banks.PROJECT, "Metadata")
    asset = {}
    for f in glob.glob(os.path.join(meta, "AudioFile", "*.xml")):
        obj = ET.parse(f).getroot().find("object")
        asset[obj.get("id")] = obj.find("property[@name='assetPath']/value").text
    names, out = banks.project_events(), {}
    for f in glob.glob(os.path.join(meta, "Event", "*.xml")):
        root = ET.parse(f).getroot()
        ids = [d.text for d in root.iterfind(".//relationship[@name='audioFile']/destination")]
        out[names[root.find("object[@class='Event']").get("id")]] = sorted({asset[i] for i in ids if i in asset})
    return out


def problems(events):
    out = []
    for path, files in sorted(events.items()):
        ours = [f for f in files if f not in CONF["wouh"]]
        if path in CONF["unused"]:
            continue
        if ours and path not in CONF["sounds"]:
            out.append(f"{path}: no place in the Drive ({', '.join(ours)})")
        if not ours and path in CONF["sounds"]:
            out.append(f"{path}: in `sounds`, but every file it plays is Wouh's: take it out of `sounds`")
    for path, entry in CONF["sounds"].items():
        if path not in events:
            out.append(f"{path}: in drive.json, not in the FMOD project")
        if entry.get("as", "takes") not in MODES or entry["to"].endswith("/") != (entry.get("as") == "files"):
            out.append(f"{path}: `as` is one of {', '.join(MODES)}; `to` ends with / only for `files`")
    out += [f"{p}: in `unused`, not in the FMOD project" for p in CONF["unused"] if p not in events]
    return out


def plan(events):
    """[(path in the Drive folder, audio file or None, event rendered or None)]."""
    out = {}
    for path, entry in CONF["sounds"].items():
        files, to, how = [f for f in events[path] if f not in CONF["wouh"]], entry["to"], entry.get("as", "takes")
        ext = [os.path.splitext(f)[1].lower() for f in files]
        if how == "files":
            out.update({to + os.path.basename(f): (f, None) for f in files})
        elif how == "takes":
            out.update({to + (f" {i}" if len(files) > 1 else "") + ext[i - 1]: (f, None) for i, f in enumerate(files, 1)})
        else:
            out[to + ".wav"] = (None, path)
            if len(files) > 1:
                folder = f"{to.rpartition('/')[0]}/{PIECES}/"
                for f, e in zip(files, ext):
                    out[folder + CONF["pieces"].get(f, os.path.splitext(os.path.basename(f))[0]) + e] = (f, None)
    return sorted((dest, src, event) for dest, (src, event) in out.items())


def md5(path):
    return hashlib.md5(open(path, "rb").read()).hexdigest()


def build(items, folder):
    """Every file of the plan under `folder`, at its place; returns {path in the Drive: md5}."""
    def one(item):
        dest, src, event = item
        out = os.path.join(folder, *dest.split("/"))
        os.makedirs(os.path.dirname(out), exist_ok=True)
        if src:
            shutil.copyfile(os.path.join(ASSETS, *src.split("/")), out)
        else:
            subprocess.run([sys.executable, os.path.join(ROOT, "tools", "fmod", "banks.py"), "recover", event, out],
                           check=True, capture_output=True)
        return dest, md5(out)
    with ThreadPoolExecutor(4) as pool:
        return dict(pool.map(one, items))


def load_sent():
    return json.load(open(STATE, encoding="utf-8")) if os.path.exists(STATE) else {}


def save_sent(sent):
    os.makedirs(os.path.dirname(STATE), exist_ok=True)
    with open(STATE + ".tmp", "w", encoding="utf-8", newline="\n") as f:
        json.dump(sent, f, indent=1, ensure_ascii=False, sort_keys=True)
    os.replace(STATE + ".tmp", STATE)


def rclone(*args):
    done = subprocess.run(["rclone", *args, "--drive-root-folder-id", CONF["folder"]], capture_output=True, text=True,
                          encoding="utf-8", errors="replace")
    if done.returncode:
        raise SystemExit(f"rclone {args[0]} -> {done.returncode}: {done.stderr.strip()[-600:]}")
    return done.stdout


def archive(dests, remote):
    """Moves these files of ours to « Archive ». One Wouh already moved or removed is his: nothing to do."""
    there = set(rclone("lsf", "-R", "--files-only", remote).splitlines()) if dests else set()
    when = datetime.datetime.now().strftime("%Y-%m-%d %Hh%M")
    ours = sorted(dests & there)
    for dest in ours:
        name, ext = os.path.splitext(dest)
        rclone("moveto", remote + dest, f"{remote}{ARCHIVE}/{name} (retiré le {when}){ext}")
    return len(ours)


def cmd_check(_):
    found = problems(event_files())
    print("\n".join(found) or "every FMOD event has its place in tools/sound/drive.json")
    return 1 if found else 0


def cmd_list(_):
    sent = load_sent()
    for dest, src, event in plan(event_files()):
        print("sent " if dest in sent else "  -  ", dest, " <- ", src or event)
    return 0


def cmd_push(a):
    events = event_files()
    found = problems(events)
    if found:
        raise SystemExit("tools/sound/drive.json is not up to date:\n" + "\n".join(found))
    sent, remote = load_sent(), CONF["remote"] + ":"
    with tempfile.TemporaryDirectory(prefix="cdp-sounds-") as work:
        built = build(plan(events), work)
        new = {dest: h for dest, h in built.items() if sent.get(dest) != h}
        for dest in built.keys() - new.keys():
            os.remove(os.path.join(work, *dest.split("/")))
        gone = sent.keys() - built.keys()
        for dest in sorted(gone):
            print("archive", dest)
        for dest in sorted(new):
            print("replace" if dest in sent else "send   ", dest)
        archived = 0
        if not a.dry_run:
            archived = archive(gone | (new.keys() & sent.keys()), remote)
            sent = {dest: h for dest, h in sent.items() if dest in built and dest not in new}
            save_sent(sent)
        if new and not a.dry_run:
            rclone("copy", work, remote, "--checksum")
            there = dict(line.split("  ", 1)[::-1] for line in rclone("md5sum", remote).splitlines())
            missing = [dest for dest, h in new.items() if there.get(dest) != h]
            save_sent({**sent, **{dest: h for dest, h in new.items() if dest not in missing}})
            if missing:
                raise SystemExit("not in the Drive after the copy:\n" + "\n".join(missing))
    print(f"{len(built)} sounds waiting for Wouh, {len(new)} {'to send' if a.dry_run else 'sent'}, {archived} archived. "
          f"{CONF['folder_url']}")
    return 0


def main():
    if sys.stdout is not None:
        sys.stdout.reconfigure(encoding="utf-8")
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("check").set_defaults(fn=cmd_check)
    sub.add_parser("list").set_defaults(fn=cmd_list)
    p = sub.add_parser("push")
    p.add_argument("--dry-run", action="store_true")
    p.set_defaults(fn=cmd_push)
    a = ap.parse_args()
    sys.exit(a.fn(a))


if __name__ == "__main__":
    main()
