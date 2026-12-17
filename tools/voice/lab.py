"""The voice lab: one voice through the game's whole voice chain in many situations, each one measured.

    python tools/voice/lab.py inputs                  the microphones (TEMP/vlab/in): rates, channels, levels, noise
    python tools/voice/lab.py run [--only REGEX]      every situation through Tests.Editor.VoiceLab (headless editor of
                                                      this checkout, open), then the measures
    python tools/voice/lab.py measure [--only REGEX]  the measures again, on the files already made

Needs numpy, scipy, soundfile and pystoi (Python314 on Poyo's PC). The situations are in CASES below; what is measured
is in quality.py. A situation that fails here is replayed in a real game (voice-sound scenarios) before any fix.
"""
import json
import os
import re
import subprocess
import sys
import tempfile
import time

import numpy as np
import soundfile as sf
from scipy.signal import resample_poly

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
LAB = os.path.join(tempfile.gettempdir(), "vlab")
IN = os.path.join(LAB, "in")
OUT = os.path.join(LAB, "out")
PHRASE = os.path.join(ROOT, "tools", "autoplay", "voices", "phrase.wav")


def speech_rms(v):
    f = v[: len(v) // 480 * 480].reshape(-1, 480)
    r = np.sqrt((f ** 2).mean(axis=1))
    return np.sqrt((r[r > r.max() * 0.1] ** 2).mean())


def db(v):
    return 10 ** (v / 20)


def inputs():
    os.makedirs(IN, exist_ok=True)
    x, sr = sf.read(PHRASE, dtype="float64")
    if x.ndim > 1:
        x = x.mean(axis=1)
    assert sr == 48000
    rng = np.random.default_rng(7)
    x = x * (db(-20) / speech_rms(x))  # speech at -20 dBFS: a well set microphone

    def write(name, v, rate=48000, channels=1):
        if rate != 48000:
            v = resample_poly(v, rate, 48000)  # a device that really samples at this rate: nothing above its half
        v = np.clip(v, -1, 1)
        if channels > 1:
            v = np.stack([v] * channels, axis=1)
        sf.write(os.path.join(IN, name + ".wav"), v, rate, subtype="PCM_16")

    write("ref", x)                                   # what the person says: every measure compares with it
    write("m48", x)
    write("m48_2ch", x, channels=2)
    write("m48_4ch", x, channels=4)
    write("m44", x, 44100)
    write("m32", x, 32000)
    write("m16_2ch", x, 16000, 2)                     # Plantronics Blackwire 3220 (Poyo's headset, logs 2026-12-15)
    write("m8", x, 8000)
    for level in (-30, -35, -45):                     # real playtests: -30 to -35 dBFS
        write(f"quiet{-level}", x * db(level + 20))
    write("loud8", x * db(12))                        # speech at -8 dBFS: peaks clip a little
    write("clip", np.clip(x * 8, -1, 1))              # far too hot, hard clipped
    hiss = rng.standard_normal(len(x))
    write("hiss", x + hiss * db(-38))                 # SNR ~18 dB
    write("hiss_loud", x + hiss * db(-30))            # SNR ~10 dB
    write("m16_hiss", x + hiss * db(-38), 16000, 2)
    write("quiet35_hiss", (x + hiss * db(-38)) * db(-15))
    print("inputs in", IN)


def case(name, wav="m48", **more):
    c = {"name": name, "wav": os.path.join(IN, wav + ".wav"), "seconds": 20.0, "out": os.path.join(OUT, name)}
    c.update(more)
    return c


def every(period, length, start=3.0, until=18.0):
    out, t = [], start
    while t < until:
        out += [t, length]
        t += period
    return out


def keys(pattern, start=1.0, until=19.0):
    """pattern: [(held seconds, released seconds)…] repeated."""
    out, t, i = [], start, 0
    while t < until:
        held, released = pattern[i % len(pattern)]
        out += [t, min(t + held, until)]
        t += held + released
        i += 1
    return out


CASES = [
    # A. the microphones
    case("mic_48k_mono"),
    case("mic_48k_stereo", "m48_2ch"),
    case("mic_48k_4ch", "m48_4ch"),
    case("mic_44k", "m44"),
    case("mic_32k", "m32"),
    case("mic_16k_stereo", "m16_2ch"),
    case("mic_8k", "m8"),
    # B. the levels
    case("level_quiet30", "quiet30"),
    case("level_quiet35", "quiet35"),
    case("level_quiet45", "quiet45"),
    case("level_loud8", "loud8"),
    case("level_clipped", "clip"),
    # C. « Bruit »
    case("noise_clean_off", noise="Off"),
    case("noise_clean_strong", noise="Strong"),
    case("noise_hiss_off", "hiss", noise="Off"),
    case("noise_hiss_normal", "hiss"),
    case("noise_hiss_strong", "hiss", noise="Strong"),
    case("noise_hissloud_normal", "hiss_loud"),
    case("noise_16k_hiss_normal", "m16_hiss"),
    case("noise_quiet35_hiss_normal", "quiet35_hiss"),
    case("stage_no_leveler", leveler=False),
    # D. « Ma voix »
    case("own_min", ownGain=0.15),
    case("own_low", ownGain=0.5),
    case("own_max", ownGain=1.0 / 0.7),
    case("own_max_loud", "loud8", ownGain=1.0 / 0.7),
    # E. the listener's playback rate
    case("play_44k", playRate=44100),
    case("play_24k", playRate=24000),
    case("play_44k_mic16", "m16_2ch", playRate=44100),
    # F. frame rates
    case("fps_speaker20", speakerFps=20),
    case("fps_speaker30", speakerFps=30),
    case("fps_speaker144", speakerFps=144),
    case("fps_listener20", listenerFps=20),
    case("fps_listener30", listenerFps=30),
    case("fps_listener144", listenerFps=144),
    case("fps_both15", speakerFps=15, listenerFps=15),
    case("fps_both240", speakerFps=240, listenerFps=240),
    # G. frozen frames
    case("freeze_listener_100", listenerHitches=every(4, 0.10)),
    case("freeze_listener_150", listenerHitches=every(4, 0.15)),
    case("freeze_listener_300", listenerHitches=every(4, 0.30)),
    case("freeze_listener_700", listenerHitches=every(6, 0.70)),
    case("freeze_speaker_100", speakerHitches=every(4, 0.10)),
    case("freeze_speaker_300", speakerHitches=every(4, 0.30)),
    case("freeze_speaker_700", speakerHitches=every(6, 0.70)),
    case("freeze_speaker_1500", speakerHitches=every(8, 1.5)),
    # H. the line
    case("line_jitter30", delayMs=60, jitterMs=30),
    case("line_jitter80", delayMs=60, jitterMs=80),
    case("line_jitter150", delayMs=60, jitterMs=150),
    case("line_loss2", lossPct=2),
    case("line_loss5", lossPct=5),
    case("line_loss10", lossPct=10),
    case("line_bad", delayMs=80, jitterMs=30, lossPct=2),
    case("line_awful", delayMs=150, jitterMs=100, lossPct=8),
    # I. two sound cards never count the same second (open microphone: the voice never stops)
    case("drift_mic_fast500", micPpm=500, seconds=120.0),
    case("drift_mic_slow500", micPpm=-500, seconds=120.0),
    case("drift_mic_fast150", micPpm=150, seconds=240.0),
    case("drift_mic_slow150", micPpm=-150, seconds=240.0),
    # J. push to talk
    case("ptt_words", keys=keys([(0.5, 0.5), (1.2, 0.4), (0.3, 0.3), (2.0, 1.0)])),
    case("ptt_again_in_tail", keys=keys([(0.8, 0.08), (0.8, 0.12), (0.8, 0.5)])),
    # a Realtek card (Poyo's PC, tools/voice/open_latency.cs): opening it freezes the game 200 ms, its sound starts
    # 220 ms after the call and with 90 ms of silence
    case("ptt_realtek_reopened", keys=keys([(1.0, 0.6)]), keepOpen=False, openDelayMs=220, openDeadMs=90, openFreezeMs=200),
    case("ptt_realtek_kept", keys=keys([(1.0, 0.6)]), openDelayMs=220, openDeadMs=90, openFreezeMs=200),
    case("ptt_words_realtek_reopened", keys=keys([(0.5, 0.5), (1.2, 0.4), (0.3, 0.3), (2.0, 1.0)]), keepOpen=False, openDelayMs=220, openDeadMs=90, openFreezeMs=200),
    case("ptt_words_realtek_kept", keys=keys([(0.5, 0.5), (1.2, 0.4), (0.3, 0.3), (2.0, 1.0)]), openDelayMs=220, openDeadMs=90, openFreezeMs=200),
    # the others' voices while the listener's own game freezes (he presses his key on a reopened Realtek: 200 ms)
    case("freeze_listener_200", listenerHitches=every(4, 0.20)),
    # an hour of open microphone is where two sound cards drift apart: ten minutes of it
    case("drift_long_fast150", micPpm=150, seconds=600.0),
    case("drift_long_slow150", micPpm=-150, seconds=600.0),
    case("ptt_fps30", keys=keys([(1.0, 0.6)]), speakerFps=30, listenerFps=30),
]


def unity(*args):
    env = dict(os.environ, UNITY_NO_BANNER="1")
    return subprocess.run(["unity", "command", "--project-path", ROOT, *args, "--result-only"], capture_output=True,
                          text=True, encoding="utf-8", errors="replace", env=env, shell=os.name == "nt").stdout


def run(cases):
    os.makedirs(OUT, exist_ok=True)
    batch = os.path.join(OUT, "batch.json")
    report = os.path.join(OUT, "report.txt")
    json.dump({"cases": cases}, open(batch, "w", encoding="utf-8"))
    if os.path.exists(report):
        os.remove(report)
    # eval answers within 5 s: the batch is queued in the editor and writes its report when done
    code = ("string b = @\"%s\"; string r = @\"%s\"; UnityEditor.EditorApplication.delayCall += () => { string o; "
            "try { o = (string)System.Type.GetType(\"Tests.Editor.VoiceLab, Tests.Editor\").GetMethod(\"RunBatch\")"
            ".Invoke(null, new object[] { b }); } catch (System.Exception e) { o = \"ERROR \" + e; } "
            "System.IO.File.WriteAllText(r, o); }; return \"queued\";") % (batch, report)
    print(unity("eval", "--code", code).strip()[:300])
    start = time.time()
    while not os.path.exists(report):
        if time.time() - start > 3600:
            sys.exit("the editor never wrote the report")
        time.sleep(2)
    time.sleep(0.5)
    text = open(report, encoding="utf-8").read()
    print(f"lab ran {len(cases)} case(s) in {round(time.time() - start)} s")
    return text


def main():
    args = sys.argv[1:]
    if not args:
        sys.exit(__doc__)
    only = None
    if "--only" in args:
        i = args.index("--only")
        only = re.compile(args[i + 1])
        del args[i:i + 2]
    cases = [c for c in CASES if only is None or only.search(c["name"])]
    if args[0] == "inputs":
        inputs()
        return
    counters = {}
    if args[0] == "run":
        text = run(cases)
        for line in text.splitlines():
            name, _, rest = line.partition(": ")
            counters[name] = rest
        json.dump(counters, open(os.path.join(OUT, "counters.json"), "w"))
    elif args[0] == "measure":
        path = os.path.join(OUT, "counters.json")
        counters = json.load(open(path)) if os.path.exists(path) else {}
    else:
        sys.exit(__doc__)
    import quality
    rows = []
    for c in cases:
        if "ERROR" in counters.get(c["name"], ""):
            print(c["name"], counters[c["name"]][:600])
            continue
        q = quality.measure_case(c, os.path.join(IN, "ref.wav"))
        q["counters"] = counters.get(c["name"], "")
        rows.append(q)
        print(quality.line(q))
    json.dump(rows, open(os.path.join(OUT, "quality.json"), "w"), indent=1)


if __name__ == "__main__":
    sys.path.insert(0, HERE)
    main()
