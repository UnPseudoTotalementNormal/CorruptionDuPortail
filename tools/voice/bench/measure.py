"""Compares each out_<case>_<mode>.wav with the clean TTS voice: STOI, noise left between words, clipping, roughness."""
import os, glob
import numpy as np, soundfile as sf
from scipy.signal import resample_poly, correlate
from pystoi import stoi

D = os.path.dirname(os.path.abspath(__file__))
ref48, _ = sf.read(os.path.join(D, "in_propre.wav"), dtype="float64")
ref = resample_poly(ref48, 1, 2)  # 24 kHz like the outputs
FR = 240  # 10 ms


def frames_rms(v):
    f = v[: len(v) // FR * FR].reshape(-1, FR)
    return np.sqrt((f ** 2).mean(axis=1) + 1e-12)


rr = frames_rms(ref)
speech = rr > rr.max() * 0.05
silence = rr < rr.max() * 0.003
db = lambda v: 20 * np.log10(v + 1e-12)

rows = []
cases = ["propre", "souffle", "souffle_fort", "ventilo", "clavier", "sature", "sature_souffle", "abime", "wouh"]
for case in cases:
    for mode in [m for m in ["avant", "Off", "Normal", "Strong"] if os.path.exists(os.path.join(D, f"out_{case}_{m}.wav"))]:
        p = os.path.join(D, f"out_{case}_{mode}.wav")
        y, sr = sf.read(p, dtype="float64")
        if case == "wouh":
            r = frames_rms(y)
            rows.append((case, mode, None, db(np.sqrt((r[r > r.max() * 0.1] ** 2).mean())), None,
                         100 * np.mean(np.abs(y) > 0.99), None))
            continue
        # latency: cross-correlation on the first 6 s
        c = correlate(y[: sr * 6], ref[: sr * 6], mode="full", method="fft")
        lag = int(np.argmax(c[len(ref[: sr * 6]) - 1:]))
        y = y[lag:]
        n = min(len(y), len(ref))
        yy, rf = y[:n], ref[:n]
        s = stoi(rf, yy, sr, extended=False)
        yr = frames_rms(yy)
        m = min(len(yr), len(speech))
        sp = db(np.sqrt((yr[:m][speech[:m]] ** 2).mean()))
        nz = db(np.sqrt((yr[:m][silence[:m]] ** 2).mean()))
        d = np.diff(yy)
        rough = (d[speech.repeat(FR)[: n - 1]] ** 2).sum() / max(1e-12, (yy[1:][speech.repeat(FR)[: n - 1]] ** 2).sum())
        rows.append((case, mode, s, sp, sp - nz, 100 * np.mean(np.abs(yy) > 0.99), rough, lag / sr * 1000))

print(f"{'cas':15} {'mode':7} {'STOI':>5} {'voix dB':>7} {'voix/bruit dB':>13} {'écrêté %':>8} {'rugosité':>8} {'retard ms':>9}")
for r in rows:
    case, mode, s, sp, snr, clip, rough = r[:7]
    lat = r[7] if len(r) > 7 else None
    f = lambda v, fmt: (fmt % v) if v is not None else "-"
    print(f"{case:15} {mode:7} {f(s,'%.3f'):>5} {f(sp,'%.1f'):>7} {f(snr,'%.1f'):>13} {f(clip,'%.2f'):>8} {f(rough,'%.3f'):>8} {f(lat,'%.0f'):>9}")
