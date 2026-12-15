"""Is what a player hears still a voice, or noise? (playtests 2026-11-14 → 2026-12: « ça sature »)

    python -X utf8 tools/voice/heard.py <fmodoutput.wav | autoplay run folder> [--source tools/autoplay/voices/phrase.wav]

Reads what the game's mixer played (scenario `voice-sound`: -autoplay-voice-record writes fmodoutput.wav in the run folder
of each process; given a folder, the file with the most sound is taken) and measures it where someone speaks:

  roughness  energy of the sample-to-sample steps over the energy of the sound (the game's own `voice.level roughness`):
             under 0.1 for a voice at 48 kHz, 2 for white noise

and the same on the voice that was sent. Exit 0 = a voice, 1 = noise, 2 = nothing proven (less than 2 s of sound).
Standard library only: a scenario's analyzer runs with whatever `python` the runner finds.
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
            if channels == 1:
                return [v / scale for v in x], rate
            return [sum(x[i:i + channels]) / (channels * scale) for i in range(0, len(x), channels)], rate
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


def main():
    args = sys.argv[1:]
    source = None
    if "--source" in args:
        i = args.index("--source")
        source = args[i + 1]
        del args[i:i + 2]
    if len(args) != 1:
        sys.exit(__doc__)
    heard_path = pick(args[0])
    heard = measure(*read_wav(heard_path))
    print(f"heard  {heard}  {heard_path}")
    sent = None
    if source:
        sent = measure(*read_wav(source))
        print(f"sent   {sent}  {source}")
    if heard["seconds"] < 2.0:
        print(f"NOT PROVEN: only {heard['seconds']} s of sound was played")
        sys.exit(2)
    if heard["roughness"] > MAX_ROUGHNESS:
        print(f"NOISE: what is heard is no longer a voice (roughness {heard['roughness']} > {MAX_ROUGHNESS}"
              + (f", {sent['roughness']} sent)" if sent else ")"))
        sys.exit(1)
    print(f"VOICE: roughness {heard['roughness']}" + (f" ({sent['roughness']} sent)" if sent else ""))


if __name__ == "__main__":
    main()
