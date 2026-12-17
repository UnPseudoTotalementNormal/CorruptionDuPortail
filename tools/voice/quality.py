"""What a voice lost on its way, measured against what was said (used by lab.py; numpy, scipy, soundfile, pystoi).

The heard file is followed along the looped sentence (heard.follow), then, where the sentence is recognised:

  cuts        holes, missing or repeated pieces of 12 ms or more (heard.py)
  latency     from the mouth to the mixer, in ms
  level       the speech level played (dBFS) and its peak
  gain        heard level minus said level, 10 ms at a time, where the person speaks: its spread (p05..p95 around the
              median), « eaten » = ms of speech played 12 dB or more under the rest (a gate or a gain that swallows a
              syllable), « pushed » = ms played 8 dB over it
  crest       peak over speech level: a voice squashed by a limiter or clipped loses several dB of it
  stuck       samples sitting at the very top of the file, per second of speech: a flat top is a clipped wave
  clicks      jumps of the wave no voice makes (a seam, a sample lost or doubled), per minute, the said voice's removed
  bands       energy of each band against the said voice's, in dB (bass, low, mid, high, air): a dull or a harsh voice
  stoi        intelligibility against the said voice (1 = the same)
  head/tail   push to talk: ms of speech lost after the key went down / before it came up (worst press)
"""
import os

import numpy as np
import soundfile as sf
from scipy.signal import resample_poly, welch

import heard as heard_py

FRAME = 0.01
BANDS = (("bass", 60, 300), ("low", 300, 1000), ("mid", 1000, 3400), ("high", 3400, 8000), ("air", 8000, 16000))


def load(path):
    x, rate = sf.read(path, dtype="float64")
    return (x.mean(axis=1) if x.ndim > 1 else x), rate


def frames_rms(x, n):
    f = x[: len(x) // n * n].reshape(-1, n)
    return np.sqrt((f ** 2).mean(axis=1) + 1e-20)


def speech_level(x, n):
    r = frames_rms(x, n)
    return float(np.sqrt((r[r > r.max() * 0.1] ** 2).mean())) if len(r) else 0.0


def dbv(v):
    return float(20 * np.log10(max(v, 1e-9)))


def clicks(x, rate):
    """Samples where the wave bends far more than around it: per minute of the file."""
    d2 = np.abs(np.diff(x, 2))
    half = int(0.004 * rate)
    power = np.concatenate([[0.0], np.cumsum(d2 * d2)])
    idx = np.arange(len(d2))
    lo, hi = np.maximum(idx - half, 0), np.minimum(idx + half + 1, len(d2))
    around = np.sqrt(np.maximum(power[hi] - power[lo] - d2 * d2, 0) / np.maximum(hi - lo - 1, 1))
    hit = (d2 > 12 * around + 1e-4) & (d2 > 0.01)
    # one click = one place
    places = np.flatnonzero(hit)
    count = int((np.diff(places) > half).sum() + 1) if len(places) else 0
    return count * 60.0 / (len(x) / rate)


def band_levels(x, rate):
    f, p = welch(x, rate, nperseg=4096)
    out = {}
    for name, lo, hi in BANDS:
        if lo >= rate / 2:
            continue
        m = (f >= lo) & (f < min(hi, rate / 2))
        out[name] = 10 * np.log10(p[m].sum() + 1e-20)
    return out


def measure_case(c, ref_path):
    ref48, ref_rate = load(ref_path)
    x, rate = load(c["out"] + ".wav")
    ref = ref48 if rate == ref_rate else resample_poly(ref48, rate, ref_rate)
    loop = len(ref)
    n = int(FRAME * rate)
    q = {"name": c["name"]}
    ptt = bool(c.get("keys"))

    cuts, followed, placed = heard_py.follow(x, rate, ref, rate)
    q["followed_s"] = round(followed, 1)
    q["cuts"] = [(round(t, 2), kind, round(ms)) for t, kind, ms in cuts] if not ptt else []
    if not placed:
        q["error"] = "the sentence was never recognised"
        return q

    starts = np.array([p[0] for p in placed])
    leads = np.array([p[1] for p in placed])
    latency = ((-leads) % loop) / rate
    q["latency_ms"] = round(float(np.median(latency)) * 1000)
    q["latency_max_ms"] = round(float(np.percentile(latency, 95)) * 1000)

    # the said voice laid under the heard one, piece by piece
    said = np.zeros(len(x))
    known = np.zeros(len(x), dtype=bool)
    step = int(heard_py.STEP * rate)
    w = int(heard_py.WINDOW * rate)
    for k, (start, lead, speed) in enumerate(placed):
        a = start if k == 0 or start - placed[k - 1][0] > step else start + (w - step) // 2
        b = min(len(x), start + w if k == len(placed) - 1 or placed[k + 1][0] - start > step else start + (w + step) // 2)
        idx = np.round(start + lead + (np.arange(a, b) - start) * speed).astype(np.int64) % loop
        said[a:b] = ref[idx]
        known[a:b] = True

    ref_speech = speech_level(ref, n)
    heard_speech = speech_level(x[known], n) if known.any() else 0.0
    q["speech_db"] = round(dbv(heard_speech), 1)
    q["peak_db"] = round(dbv(np.abs(x).max()), 1)
    q["crest_db"] = round(dbv(np.abs(x).max()) - dbv(heard_speech), 1)
    q["crest_said_db"] = round(dbv(np.abs(ref).max()) - dbv(ref_speech), 1)

    rs, rh = frames_rms(said, n), frames_rms(x, n)
    kn = known[: len(known) // n * n].reshape(-1, n).all(axis=1)
    speaking = kn & (rs > ref_speech * 10 ** (-30 / 20))
    if speaking.sum() > 20:
        gain = 20 * np.log10(rh[speaking] / rs[speaking])
        med = float(np.median(gain))
        q["gain_db"] = round(med, 1)
        q["gain_p05"] = round(float(np.percentile(gain, 5)) - med, 1)
        q["gain_p95"] = round(float(np.percentile(gain, 95)) - med, 1)
        q["eaten_ms"] = int((gain < med - 12).sum() * FRAME * 1000)
        q["pushed_ms"] = int((gain > med + 8).sum() * FRAME * 1000)
        q["speech_s"] = round(float(speaking.sum() * FRAME), 1)

    top = np.abs(x).max()
    speech_seconds = max(1e-3, float(speaking.sum() * FRAME))
    q["stuck_per_s"] = round(float((np.abs(x) >= top * 0.999).sum()) / speech_seconds, 1) if top > 0.05 else 0.0
    q["clicks_per_min"] = round(clicks(x, rate) - clicks(ref, rate), 1)

    if known.sum() > rate:
        hb, sb = band_levels(x[known], rate), band_levels(said[known], rate)
        base = hb["mid"] - sb["mid"] if "mid" in hb else 0
        q["bands"] = {k: round(hb[k] - sb[k] - base, 1) for k in hb if k in sb}
        try:
            from pystoi import stoi
            q["stoi"] = round(float(stoi(said[known], x[known], rate, extended=False)), 3)
        except Exception as e:  # noqa: BLE001
            q["stoi"] = None
            q["stoi_error"] = str(e)[:80]

    if ptt:
        heads, tails = [], []
        active_h = rh > heard_speech * 10 ** (-35 / 20)
        loop_s = loop / rate
        ref_active = frames_rms(ref, n) > ref_speech * 10 ** (-30 / 20)
        keys = c["keys"]
        for i in range(0, len(keys) - 1, 2):
            press, release = keys[i], keys[i + 1]
            near = (starts / rate > press) & (starts / rate < release + 0.5)
            lat = float(np.median(latency[near])) if near.any() else float(np.median(latency))
            f0, f1 = int(press / FRAME), int(release / FRAME)
            said_now = np.array([ref_active[int(((f * FRAME) % loop_s) / FRAME) % len(ref_active)] for f in range(f0, f1)])
            if not said_now.any():
                continue
            shift = int(round(lat / FRAME))
            got = np.array([active_h[f + shift] if f + shift < len(active_h) else False for f in range(f0, f1)])
            both = said_now & got
            first_said, last_said = np.flatnonzero(said_now)[0], np.flatnonzero(said_now)[-1]
            if not both.any():
                heads.append((last_said - first_said + 1) * FRAME * 1000)
                continue
            heads.append(max(0, np.flatnonzero(both)[0] - first_said) * FRAME * 1000)
            tails.append(max(0, last_said - np.flatnonzero(both)[-1]) * FRAME * 1000)
        q["head_lost_ms"] = round(max(heads)) if heads else None
        q["head_lost_median_ms"] = round(float(np.median(heads))) if heads else None
        q["tail_lost_ms"] = round(max(tails)) if tails else None
        q["presses"] = len(heads)
        q["heads_ms"] = [round(h) for h in heads]
        q["tails_ms"] = [round(t) for t in tails]
    return q


def line(q):
    if "error" in q:
        return f"{q['name']:28s} ERROR {q['error']}  {q.get('counters', '')}"
    cuts = q.get("cuts", [])
    worst = max((c[2] for c in cuts), default=0)
    bands = " ".join(f"{k}{v:+.0f}" for k, v in q.get("bands", {}).items())
    out = (f"{q['name']:28s} cuts {len(cuts):2d} (max {worst:4d} ms)  lat {q['latency_ms']:4d}/{q['latency_max_ms']:4d} ms  "
           f"speech {q['speech_db']:6.1f} peak {q['peak_db']:6.1f} crest {q['crest_db']:4.1f} (said {q['crest_said_db']:4.1f})  "
           f"gain {q.get('gain_db', 0):+6.1f} [{q.get('gain_p05', 0):+5.1f} {q.get('gain_p95', 0):+5.1f}] "
           f"eaten {q.get('eaten_ms', 0):4d} pushed {q.get('pushed_ms', 0):4d} ms  stuck {q['stuck_per_s']:5.1f}/s  "
           f"clicks {q['clicks_per_min']:5.1f}/min  stoi {q.get('stoi')}  [{bands}]")
    if "head_lost_ms" in q:
        out += f"  head {q['head_lost_ms']} (med {q['head_lost_median_ms']}) tail {q['tail_lost_ms']} ms over {q['presses']} presses"
    return out


if __name__ == "__main__":
    import sys
    print(line(measure_case({"name": os.path.basename(sys.argv[1]), "out": sys.argv[1][:-4], "keys": []}, sys.argv[2])))
