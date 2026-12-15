"""Is what a player hears still a voice, or noise? (playtests 2026-11-14 → 2026-12: « ça sature »)

    python -X utf8 tools/voice/heard.py <fmodoutput.wav | autoplay run folder> [--source tools/autoplay/voices/phrase.wav]

Reads what the game's mixer played (scenario `voice-sound`: -autoplay-voice-record writes fmodoutput.wav in the run folder
of each process; given a folder, the file with the most sound is taken) and measures it where someone speaks:

  roughness  energy of the sample-to-sample steps over the energy of the sound (the game's own `voice.level roughness`):
             under 0.1 for a voice at 48 kHz, 2 for white noise

and the same on the voice that was sent. With --source it also follows the sentence heard along the sentence sent (the
talker holds the key and loops the file, so the heard voice must be the sent one, never ahead, never behind):

  cut        a hole of silence the sent voice does not have, a piece of the sentence missing, or a piece played twice,
             of 12 ms or more (followed on the waveform: numpy). A silence of 2 s or more is the microphone closed
             by the game or the voice sent to someone else (the night), not a cut.

Exit 0 = a voice without a cut, 1 = noise or a cut, 2 = nothing proven (less than 2 s of sound).
Standard library, plus numpy to follow the sentence (--source).
"""
import array
import glob
import math
import os
import struct
import sys

FRAME = 0.02
ACTIVE_DB = -45.0
MAX_ROUGHNESS = 0.5


def read_wav(path):
    """Mono floats from PCM16 / PCM32 / float32, any channel count, a header whose lengths were never written included."""
    data = open(path, "rb").read()
    pos, fmt, channels, rate, bits = 12, 1, 1, 48000, 16
    while pos + 8 <= len(data):
        chunk, size = data[pos:pos + 4], struct.unpack_from("<I", data, pos + 4)[0]
        if chunk == b"fmt ":
            fmt, channels, rate = struct.unpack_from("<HHI", data, pos + 8)
            bits = struct.unpack_from("<H", data, pos + 22)[0]
            if fmt == 0xFFFE:  # extensible: the real format is in the sub-format GUID
                fmt = struct.unpack_from("<H", data, pos + 32)[0]
        elif chunk == b"data":
            unknown = size in (0, 0xFFFFFFFF) or pos + 8 + size > len(data)
            body = data[pos + 8:] if unknown else data[pos + 8:pos + 8 + size]
            if fmt == 3:
                code, scale = "f", 1.0
            elif bits == 16:
                code, scale = "h", 32768.0
            elif bits == 32:
                code, scale = "i", 2147483648.0
            else:
                sys.exit(f"{path}: unsupported sample format {fmt}/{bits} bits")
            x = array.array(code)
            x.frombytes(body[:len(body) - len(body) % (x.itemsize * channels)])
            if sys.byteorder == "big":
                x.byteswap()
            # a voice is a 2D mono sound: every channel of the mixer carries the same thing, the first one is enough
            return [v / scale for v in (x if channels == 1 else x[::channels])], rate
        pos += 8 + size + (size & 1)
    sys.exit(f"{path}: no data chunk")


def measure(x, rate):
    n = int(rate * FRAME)
    floor = 10 ** (ACTIVE_DB / 10) * n
    active, energy, steps, peak = 0, 0.0, 0.0, 0.0
    for start in range(0, len(x) - n + 1, n):
        frame = x[start:start + n]
        e = sum(v * v for v in frame)
        if e <= floor:
            continue
        active += 1
        energy += e
        steps += sum((frame[i] - frame[i - 1]) ** 2 for i in range(1, n))
        peak = max(peak, max(frame), -min(frame))
    return {
        "seconds": round(active * FRAME, 2),
        "roughness": round(steps / energy, 3) if energy > 0 else 0.0,
        "peakDb": round(20 * math.log10(peak), 1) if peak > 0 else -120.0,
    }


WINDOW = 0.2         # piece of the heard voice looked up in the sent one
STEP = 0.05          # one look-up every STEP
NEAR = 0.02          # first looked for where the sentence should be, this far around
MIN_CUT = 0.012      # a slip of the sentence shorter than this is not a cut
MIC_CLOSED = 2.0     # a silence this long, the sentence going on after it: the game closed the microphone
CONFIRM = 5          # pieces in a row that must agree on a new place of the sentence
RECOGNISED = 0.6     # correlation of the two waveforms from which a piece is placed


def follow(heard_x, heard_rate, sent_x, sent_rate):
    """The cuts of the heard voice against the looped sent one, to the sample (needs numpy):
    ([(seconds in the file, kind, milliseconds)], seconds of the sentence followed)."""
    import numpy as np
    heard = np.asarray(heard_x, dtype=np.float64)
    sent = np.asarray(sent_x, dtype=np.float64)
    if sent_rate != heard_rate:
        n = int(len(sent) * heard_rate / sent_rate)
        sent = np.interp(np.arange(n) * sent_rate / heard_rate, np.arange(len(sent)), sent)
    rate, loop = heard_rate, len(sent)
    w, step, near = int(WINDOW * rate), int(STEP * rate), int(NEAR * rate)
    if loop < 2 * w or len(heard) < w:
        return [], 0.0
    sent2 = np.concatenate([sent, sent[:w + 2 * near]])
    energy2 = np.concatenate([[0.0], np.cumsum(sent2 * sent2)])
    size = 1 << int(loop + 2 * w).bit_length()
    spectrum = np.fft.rfft(sent2[:loop + w - 1], size)
    floor = max(10 ** (-50 / 20), float(np.abs(heard).max()) * 0.03)

    def score(piece, offsets, products):
        norms = np.sqrt(np.maximum(energy2[offsets + w] - energy2[offsets], 1e-12) * float(piece @ piece))
        r = products / norms
        k = int(np.argmax(r))
        return float(r[k]), int(offsets[k])

    def nearby(piece, expected):
        offsets = (expected + np.arange(-near, near + 1)) % loop
        windows = np.lib.stride_tricks.sliding_window_view(sent2, w)
        return score(piece, offsets, windows[offsets] @ piece)

    def anywhere(piece):
        # every place of the loop at once: the correlation by Fourier transform
        products = np.fft.irfft(np.conj(np.fft.rfft(piece, size)) * spectrum, size)[:loop]
        return score(piece, np.arange(loop), products)

    # 1. where each piece of the heard voice sits in the sentence: its lead on the file, in samples (modulo the loop)
    placed = []  # (heard sample, lead)
    lead = None
    for start in range(0, len(heard) - w, step):
        piece = heard[start:start + w]
        if np.sqrt(piece @ piece / w) < floor:
            continue  # a pause: nothing to recognise
        r, at = (0.0, None)
        if lead is not None:
            r, at = nearby(piece, (lead + start) % loop)
        if r < RECOGNISED:
            r, at = anywhere(piece)
        if r < RECOGNISED:
            continue  # not recognised (another sound over the voice, a breath): no opinion
        lead = (at - start) % loop
        placed.append((start, lead))

    # 2. a cut is a lead that changes and stays changed: one piece placed a pitch period off, or wrongly, is not one
    def off(value, reference):
        return ((value - reference + loop // 2) % loop) - loop // 2

    def agree(k):
        near_k = sum(1 for _, v in placed[k + 1:k + 1 + CONFIRM] if abs(off(v, placed[k][1])) < MIN_CUT * rate)
        return near_k >= min(CONFIRM, len(placed) - k - 1) - 1

    first = 0
    while first < len(placed) - 2 and not agree(first):
        first += 1  # the very first pieces placed wrongly are not where the sentence starts
    cuts, level, i = [], [], first
    while i < len(placed):
        start, value = placed[i]
        if not level:
            level.append(value)
            i += 1
            continue
        reference = level[len(level) // 2] if len(level) < 3 else int(np.median(level[-15:]))
        slip = off(value, reference)
        if abs(slip) < MIN_CUT * rate:
            level.append(reference + slip)
            i += 1
            continue
        ahead = [off(v, reference) for _, v in placed[i:i + CONFIRM]]
        same = [d for d in ahead if abs(d) >= MIN_CUT * rate and (d > 0) == (slip > 0)]
        if len(ahead) >= 2 and len(same) >= max(2, len(ahead) - 1):
            slip = int(np.median(same))
            before = placed[i - 1][0] + w
            if start - before >= MIC_CLOSED * rate:
                pass  # nothing was heard for a long while: the game closed the microphone or sent the voice elsewhere
            elif slip > 0:
                cuts.append((start / rate, "missing", slip * 1000.0 / rate))
            else:
                quiet = int((np.abs(heard[placed[i - 1][0]:start + w]) < floor * 0.1).sum())
                cuts.append((start / rate, "silence" if quiet >= -slip * 0.5 else "repeated", -slip * 1000.0 / rate))
            level = [reference + slip]
        i += 1
    # a slip taken back within a second by the opposite one is a piece placed wrongly for a moment, not two cuts
    kept, k = [], 0
    while k < len(cuts):
        undone = (k + 1 < len(cuts) and cuts[k + 1][0] - cuts[k][0] <= 1.0
                  and (cuts[k][1] == "missing") != (cuts[k + 1][1] == "missing")
                  and abs(cuts[k][2] - cuts[k + 1][2]) < MIN_CUT * 1000)
        if undone:
            k += 2
            continue
        kept.append(cuts[k])
        k += 1
    return kept, len(placed) * STEP


def pick(path):
    if os.path.isfile(path):
        return path
    best, best_loud = None, -1
    for f in glob.glob(os.path.join(path, "**", "fmodoutput.wav"), recursive=True):
        # the listener's file: the speaker never hears himself, his own file is silence
        x, _ = read_wav(f)
        loud = sum(1 for v in x[::50] if abs(v) > 0.003)
        if loud > best_loud:
            best, best_loud = f, loud
    if best is None:
        sys.exit(f"no fmodoutput.wav under {path}")
    return best


def with_numpy():
    """The sentence is followed with numpy. A scenario's runner may start a `python` that does not have it (on Windows
    the one next to its own): the same command is then run again by the first interpreter of the PATH that has it."""
    try:
        import numpy  # noqa: F401
        return
    except ImportError:
        pass
    import subprocess
    if os.environ.get("HEARD_PY_RETRY"):
        print("NOT PROVEN: numpy is missing, the sentence cannot be followed (pip install numpy)")
        sys.exit(2)
    names = ("python.exe", "python3.exe", "python", "python3")
    found = [os.path.join(d, n) for d in os.environ.get("PATH", "").split(os.pathsep) for n in names
             if d and os.path.isfile(os.path.join(d, n))]
    for python in found + ["py"]:
        try:
            if subprocess.run([python, "-c", "import numpy"], capture_output=True, timeout=60).returncode == 0:
                env = dict(os.environ, HEARD_PY_RETRY="1")
                sys.exit(subprocess.run([python, "-X", "utf8", os.path.abspath(__file__)] + sys.argv[1:], env=env).returncode)
        except (OSError, subprocess.TimeoutExpired):
            continue
    print("NOT PROVEN: numpy is missing, the sentence cannot be followed (pip install numpy)")
    sys.exit(2)


def main():
    args = sys.argv[1:]
    source = None
    if "--source" in args:
        i = args.index("--source")
        source = args[i + 1]
        del args[i:i + 2]
    allowed = {"--max-cuts": 0.0, "--max-cut-ms": 0.0}  # a bad line on purpose: how many cuts, how long, are accepted
    for name in allowed:
        if name in args:
            i = args.index(name)
            allowed[name] = float(args[i + 1])
            del args[i:i + 2]
    if len(args) != 1:
        sys.exit(__doc__)
    if source:
        with_numpy()
    heard_path = pick(args[0])
    heard_x, heard_rate = read_wav(heard_path)
    heard = measure(heard_x, heard_rate)
    print(f"heard  {heard}  {heard_path}")
    sent, cuts = None, []
    if source:
        sent_x, sent_rate = read_wav(source)
        sent = measure(sent_x, sent_rate)
        print(f"sent   {sent}  {source}")
        cuts, followed = follow(heard_x, heard_rate, sent_x, sent_rate)
        print(f"followed {round(followed, 1)} s of the sentence, {len(cuts)} cut(s)")
        for seconds, kind, ms in cuts[:40]:
            print(f"  cut at {seconds:8.2f} s  {kind:8s} {ms:6.0f} ms")
    if heard["seconds"] < 2.0:
        print(f"NOT PROVEN: only {heard['seconds']} s of sound was played")
        sys.exit(2)
    if heard["roughness"] > MAX_ROUGHNESS:
        print(f"NOISE: what is heard is no longer a voice (roughness {heard['roughness']} > {MAX_ROUGHNESS}"
              + (f", {sent['roughness']} sent)" if sent else ")"))
        sys.exit(1)
    worst = max((ms for _, _, ms in cuts), default=0)
    if cuts and len(cuts) <= allowed["--max-cuts"] and worst <= allowed["--max-cut-ms"]:
        print(f"VOICE: roughness {heard['roughness']}, {len(cuts)} cut(s) on a bad line, the longest {round(worst)} ms "
              f"(accepted: {int(allowed['--max-cuts'])} of {int(allowed['--max-cut-ms'])} ms)")
        return
    if cuts:
        print(f"CUTS: the voice is a voice (roughness {heard['roughness']}) but it cuts {len(cuts)} time(s), "
              f"{round(sum(ms for _, _, ms in cuts))} ms in all, the longest {round(worst)} ms")
        sys.exit(1)
    print(f"VOICE: roughness {heard['roughness']}" + (f" ({sent['roughness']} sent)" if sent else "")
          + (", no cut" if source else ""))


if __name__ == "__main__":
    main()
