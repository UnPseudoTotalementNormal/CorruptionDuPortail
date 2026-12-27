"""The night falls into the dark (scenario night-falls): no lit picture between the day's last one and the black.

    python -X utf8 tools/autoplay/analyze_night_falls.py <run>

On each process, the frame-by-frame recording started at the last phase of the day (state.enter ... ChainingState) holds the
moment the night starts. Around the frame where the driver sees the night (journal), the first picture that is not a
follow-up of the one before (the cats gone, the view moved) must be black, and stay black for a few pictures: the dark lasts
0.6 s of real time, and a recording runs slower than that (7 to 9 pictures seen).
Exit 0 = pass, 1 = fail, 2 = not covered (no such recording, or the night starts outside it).
"""
import glob
import json
import os
import sys

from PIL import Image, ImageChops, ImageStat

DARK = 2.0        # mean level (0-255) under which a picture is black
CUT = 10.0        # mean change that is not a movement (measured: 5 at most by day, 33 when the grey room showed)
BEFORE, HELD = 6, 5


def picture(path):
    im = Image.open(path).convert("L")
    w, h = im.size
    # Without what is drawn over the dark: the parchment across the middle, « Development Build » bottom right.
    kept = Image.new("L", (w, int(h * 0.4) + int(h * 0.3)))
    kept.paste(im.crop((0, 0, w, int(h * 0.4))), (0, 0))
    kept.paste(im.crop((0, int(h * 0.62), w, int(h * 0.62) + int(h * 0.3))), (0, int(h * 0.4)))
    return kept


def level(im):
    return ImageStat.Stat(im).mean[0]


def judge(frames, night):
    """frames: the picture files in order; night: index of the frame where the night was seen. (ok, what was seen)"""
    first = max(1, night - BEFORE)
    last = picture(frames[first - 1])
    for i in range(first, min(len(frames), night + BEFORE)):
        im = picture(frames[i])
        if level(ImageChops.difference(im, last)) > CUT:
            lit = [k for k in range(i, min(len(frames), i + HELD)) if level(picture(frames[k])) > DARK]
            if lit:
                return False, f"{len(lit)} lit picture(s) after the day's last one, first {os.path.basename(frames[lit[0]])}"
            return True, f"black from {os.path.basename(frames[i])}, held"
        last = im
    return False, "the picture never changed around the start of the night"


def main(run):
    covered = failed = 0
    for journal in sorted(glob.glob(os.path.join(run, "*", "events.ndjson"))):
        folder = os.path.dirname(journal)
        name, start, rec, night = os.path.basename(folder), None, None, None
        for line in open(journal, encoding="utf-8-sig"):
            e = json.loads(line)
            if e["kind"] == "record.start" and "ChainingState" in e["detail"]:
                start, rec = e["frame"], e["detail"].split(" -> ")[1].split(" (")[0]
            elif start and e["kind"] == "state.enter" and "ChainingState" not in e["detail"]:
                night = e["frame"]
                break
        frames = sorted(glob.glob(os.path.join(folder, rec or "-", "f*.png")))
        if night is None or night - start >= len(frames) - 1:
            print(f"{name}: not covered (recording {rec}, night at {night}, {len(frames)} pictures)")
            continue
        covered += 1
        ok, seen = judge(frames, night - start)
        failed += not ok
        print(f"{name}: {'ok' if ok else 'FAIL'}: {seen} (night seen at picture {night - start})")
    return 1 if failed else 0 if covered else 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
