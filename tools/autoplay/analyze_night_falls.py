"""The night falls (scenario night-falls): the day's picture fades to black, with nothing else in between.

    python -X utf8 tools/autoplay/analyze_night_falls.py <run>

On each process, the frame-by-frame recording started at the last phase of the day (state.enter ... ChainingState) holds the
moment the night starts. From the frame where the driver sees the night (journal) until the black, no picture may break with
the one before (the cats gone, the view moved, a cut to black), and the way down takes several pictures. A slow player may
still be coming back from the dark of the chaining: the fade then starts from there. The fade lasts 0.6 s of real time and a recording runs slower than that: some 8 pictures.
Exit 0 = pass, 1 = fail, 2 = not covered on one of them (no such recording: the one before still ran, or the night starts outside it).
"""
import glob
import json
import os
import subprocess
import sys

DARK = 2.0        # mean level (0-255) under which a picture is black
CUT = 3.0         # mean change that is a break (measured at 30 pictures / s: under 2 while it fades, 5 when the lamp's glow went out)
BEFORE = 2
FEWEST = 4        # pictures on the way from the day to the black
LONGEST = 40
WIDTH, HEIGHT = 96, 54
SIZE = WIDTH * HEIGHT * 3
# Without what is drawn over the dark: the parchment across the middle, « Development Build » bottom right.
KEPT = [slice(WIDTH * 3 * a, WIDTH * 3 * b) for a, b in ((0, 21), (34, 50))]


def pictures(files):
    """Each file as small raw colours, the kept bands only (ffmpeg: the runner's Python has no image library)."""
    seen = []
    for path in files:
        raw = subprocess.run(["ffmpeg", "-v", "error", "-i", path, "-vf", f"scale={WIDTH}:{HEIGHT}:flags=area", "-pix_fmt", "rgb24",
                              "-f", "rawvideo", "-"], capture_output=True, check=True).stdout
        assert len(raw) == SIZE, path
        seen.append(b"".join(raw[k] for k in KEPT))
    return seen


def level(im):
    return sum(im) / len(im)


def change(im, last):
    return sum(abs(a - b) for a, b in zip(im, last)) / len(im)


def judge(frames, night):
    """frames: the picture files in order; night: index of the frame where the night was seen. (ok, what was seen)"""
    names = [os.path.basename(f) for f in frames[max(0, night - BEFORE):night + LONGEST]]
    seen = pictures(frames[max(0, night - BEFORE):night + LONGEST])
    last = seen[0]
    day, down = level(last), 0  # day: the brightest seen
    for im, name in zip(seen[1:], names[1:]):
        now = level(im)
        if change(im, last) > CUT:
            return False, f"{name} breaks with the picture before it (level {level(last):.1f} then {now:.1f})"
        day = max(day, now)
        if now <= DARK < day:
            return down >= FEWEST, f"from {day:.1f} to black at {name}, {down} pictures on the way"
        down += now < day * 0.97
        last = im
    return False, "never black"


def main(run):
    covered = missed = failed = 0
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
            missed += 1
            print(f"{name}: not covered (recording {rec}, night at {night}, {len(frames)} pictures)")
            continue
        covered += 1
        ok, seen = judge(frames, night - start)
        failed += not ok
        print(f"{name}: {'ok' if ok else 'FAIL'}: {seen} (night seen at picture {night - start})")
    return 1 if failed else 0 if covered and not missed else 2


if __name__ == "__main__":
    sys.exit(main(sys.argv[1]))
