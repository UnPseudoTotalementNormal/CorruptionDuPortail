"""Makes the bench inputs: a clean French TTS voice and the same voice with injected noise, 48 kHz mono PCM16."""
import sys, os
import numpy as np, soundfile as sf
from scipy.signal import butter, lfilter

D = os.path.dirname(os.path.abspath(__file__))
x, sr = sf.read(os.path.join(D, "clean.wav"), dtype="float64")
if x.ndim > 1:
    x = x.mean(axis=1)
assert sr == 48000
rng = np.random.default_rng(7)


def speech_rms(v):
    f = v[: len(v) // 480 * 480].reshape(-1, 480)
    r = np.sqrt((f ** 2).mean(axis=1))
    return np.sqrt((r[r > r.max() * 0.1] ** 2).mean())


x = x * (10 ** (-20 / 20) / speech_rms(x))  # speech at -20 dBFS, a normal microphone
n = len(x)
t = np.arange(n) / sr


def db(v):
    return 10 ** (v / 20)


def white(level_db):
    return rng.standard_normal(n) * db(level_db)


def fan(level_db):
    b, a = butter(2, 900 / (sr / 2))
    w = lfilter(b, a, rng.standard_normal(n))
    w = w / np.sqrt((w ** 2).mean())
    hum = np.sin(2 * np.pi * 50 * t) + 0.5 * np.sin(2 * np.pi * 100 * t) + 0.3 * np.sin(2 * np.pi * 183 * t)
    hum = hum / np.sqrt((hum ** 2).mean())
    return (0.8 * w + 0.6 * hum) * db(level_db)


def keyboard(level_db):
    k = np.zeros(n)
    for start in rng.integers(0, n - 2000, size=int(n / sr * 6)):
        click = rng.standard_normal(600) * np.exp(-np.arange(600) / 80)
        k[start:start + 600] += click
    return k / np.abs(k).max() * db(level_db)


cases = {
    "propre": x,
    "souffle": x + white(-38),          # hiss, SNR ~18 dB
    "souffle_fort": x + white(-30),     # hiss, SNR ~10 dB
    "ventilo": x + fan(-32),            # PC fan + 50 Hz hum
    "clavier": x + keyboard(-8),        # typing next to the microphone
    "sature": np.clip(x * 8, -1, 1),    # microphone far too hot, hard clipped
    "sature_souffle": np.clip((x + white(-36)) * 8, -1, 1),
    "abime": np.round((x + white(-40)) * 2 ** 5) / 2 ** 5,  # crunchy: 6-bit voice, like a broken driver
}
for name, v in cases.items():
    sf.write(os.path.join(D, f"in_{name}.wav"), np.clip(v, -1, 32767 / 32768), sr, subtype="PCM_16")
    print(name, round(20 * np.log10(np.abs(v).max() + 1e-9), 1), "dB peak")
