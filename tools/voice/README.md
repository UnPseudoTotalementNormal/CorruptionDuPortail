# Voice bench (T22): look inside the voice, stage by stage

Real Steam Voice, no second PC, no human talking. A French TTS voice is played into the virtual
"Steam Streaming Microphone", the real Steam client records it, compresses and decompresses it exactly
like the game (`ISteamUser` via `steam_api64.dll`, app 480), then the game's own `VoiceLeveler` runs on it
in the headless editor. Each stage is a WAV; the scripts measure it.

Steps (Git Bash; ~15 s with the user's default microphone switched, so say it and switch it back):

1. `pwsh -File tools/voice/mic.ps1 get` (note the current default capture id), then
   `mic.ps1 set "{0.0.1.00000000}.{9cb683b8-be15-4c27-bd1c-49b2694bfbec}"` (Steam Streaming Microphone on Poyo's PC).
2. In parallel: `pwsh -File tools/voice/speak.ps1 -Seconds 9 -Volume 3` (3 = a normal voice, 8 = a hot microphone;
   100 saturates the virtual mic itself), `ffmpeg -f dshow -i audio="Microphone (Steam Streaming Microphone)" -t 10
   -ac 1 -ar 48000 src.wav` (the source), `python tools/voice/capture.py 10` (→ `%TEMP%/voice-bench/steam_decoded.wav`).
3. `mic.ps1 set <the id noted in 1>`.
4. Leveler: `unity command eval` reading the WAV, `new VoiceLeveler(48000).Process` in 60 ms packets, writing it back.
5. `python tools/voice/stats.py <wav…>` (peak, speech level, crest, clipped %, flat tops) and
   `python tools/voice/dist.py <name>` (run in the folder: wave-shape distortion per pitch period of `steam_<name>.wav`
   vs `steam_<name>_old.wav` / `_new.wav`, two leveler versions, same timeline).

Reading: Opus hides a clipped source (32 % clipped samples in, 4.7 % out): judge the source by its crest
factor (peak minus speech level), ~15-19 dB for a clean voice, ~3-5 dB for a saturated one. The second
Steam client in the Sandboxie box records nothing (`voice.mic … packets=0`): use the main Steam here.

First run (2026-11-21): Steam's codec adds nothing (levels and crest kept); the leveler brings a hot mic down
9 dB, output peak -10 dBFS, 0 % clipped, the limiter never reached; spectrograms show no added distortion.

## What a player hears (`heard.py`): the only bench that goes to the end

The two benches below stop before the playback. The « ça sature » of every playtest from 2026-11-14 to 2026-12-15 was
after them: `VoicePlayback` wrote each PCM16 voice one byte off in its FMOD ring (a prebuffer of 7679 bytes: 96000 ×
0.08f), which plays loud white noise shaped like the voice. Five fixes missed it because nothing ever listened to the
game's output; the logs measured the voice just before it.

`tools/autoplay/autoplay-tool.sh run_scenario.py tools/autoplay/scenarios/voice-sound.json` (autoplay build, ~4 min,
silent): a real client speaks `tools/autoplay/voices/phrase.wav` through the real microphone chain and the network, the
host writes what its FMOD mixer plays to `<run>/<host>/fmodoutput.wav`, and `python -X utf8 tools/voice/heard.py <run>
--source tools/autoplay/voices/phrase.wav` says VOICE or NOISE (
roughness, the game's own measure: about 2 for the noise, under 0.1 for a voice). Listen to the file itself when in doubt, and look at it:
`ffmpeg -i fmodoutput.wav -lavfi showspectrumpic=s=1100x420:stop=16000 spectre.png`.

With `--source` it also follows the sentence heard along the sentence sent, on the waveform (numpy): the talker holds
the key and loops the file, so a hole of silence, a piece missing or a piece played twice of 12 ms or more is a **cut**
made by the game, listed with its time in the file (`CUTS`, exit 1). « Ça coupe » of 2026-12-15, after the noise was
fixed: the page of the fix itself cut every 2 s because the probe let go of the key 1 s out of 3 (it now holds it with
a recorded voice), and under it one real hole of 96 ms: the chains being built froze the listener's frame for 90 ms and
the 80 ms of lead ran dry (`voice.cut kind=dry` in the logs). Since then the lead is 120 ms and grows after a cut
(`VoiceRingCursor`), the end of a word is kept when the key is let go (150 ms of tail), the voice of a frozen frame is
all sent, a lost packet is filled by Opus.

`voice-sound-lag.json` is the same game on a bad line (80 ms, 30 ms of jitter, 2 % lost): a few short cuts are accepted
there (`--max-cuts`, `--max-cut-ms`), the voice must not fall apart.

**A report that the voice sounds bad: replay these scenarios and listen to the file before reading any code.** And a
sound shown to Poyo as proof goes through `heard.py --source` first: the bench must not add a defect of its own.

## Noise bench (`bench/`): the game's own cleaning chain, offline

No microphone, no Steam: a French TTS voice with injected noise goes through the real C# chain of a game (speaker
`OpusMicCodec`: cleaner + limiter + Opus, then the listener's decode at 24 kHz and `VoiceLeveler`), once per « Bruit »
setting and once without cleaning (`avant`). Everything lives in `%TEMP%\vbench`.

1. `pwsh -File tools/voice/bench/tts.ps1 -Out "$TEMP\vbench\clean.wav"` (mkdir it first), then
   `python tools/voice/bench/degrade.py` run from that folder (copy it there): `in_<case>.wav` (propre, souffle,
   souffle_fort, ventilo, clavier, sature, sature_souffle, abime). Any other 48 kHz mono WAV named `in_*.wav` is taken too.
2. `unity command --project-path <checkout> eval --code "$(cat tools/voice/bench/bench.cs)"` on an open headless editor:
   it queues the run (the eval itself times out after 5 s) and writes `result.txt` (packets, speaker CPU, cleaner
   stats) and `out_<case>_<mode>.wav`.
3. `python measure.py` there (numpy, scipy, soundfile, pystoi: Python314): STOI against the clean voice, voice-to-noise
   ratio between words, clipping, roughness, latency.

2026-12-03 (Normal = default): every case at least as good as without cleaning, propre 0.956 = 0.956, souffle
0.889 → 0.944, souffle_fort 0.827 → 0.913, ventilo 0.849 → 0.921, sature 0.860 → 0.894, sature_souffle 0.799 → 0.857,
abime 0.888 → 0.942; ~30 ms more latency. It caught a full second leveler on the speaker's side (clean voice 0.928).
Then (#250) « Gardé » on a clipped microphone with hiss fell under « avant » (0.755 vs 0.799): the speaker's gain now
follows the loudest peak of the last 4 s instead of the speech level; all 8 cases × 3 settings ≥ « avant » (Gardé:
clipped + hiss 0.810, clipped 0.907).
