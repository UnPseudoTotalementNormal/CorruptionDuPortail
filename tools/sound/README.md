# Sound maker

Free sound effects found on the internet, shaped and leveled to sit with the project's sounds, credited. Workflow:
the `sound-maker` skill. Tool: `sound.py` (`python sound.py -h`). Needs `ffmpeg` / `ffprobe` and Python 3 (`sheet`
needs Pillow).

## Files

| Path | What | Git |
|---|---|---|
| `sound.json` | project name, credits file, secret command for a Freesound API key | yes |
| `loudness.json` | categories, the project's measured loudness, the target of each category | yes |
| `engine.py` (optional) | how this project plays a sound and takes a new one (`engine.example.py`) | yes |
| `work/<subject>/` | downloads (`raw/`), `candidates.json`, `sources.json`, drafts | ignored |
| `recipes/<subject>.json` | how each finished sound was made, + `<subject>.sources.json` | yes |
| credits file (`sound.json` → `credits`) and its `.md` page | every outside sound, its license, where it is used | yes |

## Licenses

Allowed: **CC0** and **CC BY** (credit the author), or a license that allows the project's use without credit
(Kenney CC0, Sonniss GDC bundles, Pixabay Content License). Never **NonCommercial** for anything that may be
sold, never Sampling+, never a sound whose license is unclear. `fetch` refuses NC and Sampling+ by itself; for
`add`, check the license page.

## Recipe

```json
{
 "out": "Assets/Audio/SoundMaker/door",
 "sounds": [
  {"name": "door_open", "category": "ui", "event": "<name of the sound in the engine>", "mono": true,
   "layers": [
    {"src": "../work/door/raw/fs123456.ogg", "start": 0.1, "end": 0.9, "fade_out": 0.2, "highpass": 80},
    {"src": "../work/door/raw/fs654321.ogg", "pitch": -5, "gain": -6, "delay": 0.05, "lowpass": 4000,
     "eq": [[300, -3, 1.2]]}
   ]}
 ]
}
```

Per layer: `start` / `end` (s, cut), `reverse`, `pitch` (semitones, speed follows), `highpass` / `lowpass` (Hz),
`eq` (`[freq, gain dB, Q]`…), `fade_in` / `fade_out` (s), `gain` (dB), `delay` (s). Layers are summed.
Per sound: `category` (target from `loudness.json`), `target_max_m` to override it (a level picked by ear; `check`
honours it), `event` (its name in the engine, for `check` and the credits), `mono`, `reverb` (`{"delays":
"40|73|117", "decays": "0.35|0.25|0.15"}`, a small room; an engine's reverb send is better), `trim_lead: false` to
keep leading silence. Every sound is normalized: loudest 400 ms (`max_m`, LUFS) = its target, true peak under
-1 dBTP.

## Loudness

`loudness.json` holds what the project already sounds like (`sound.py reference`: with `engine.py`, every sound
rendered as played; otherwise `--files` on the project's audio files) and a target per category. Set the targets
by hand from the reference (median per category is the default) and say why in `targets_why`. Placeholders go in
`exclude`. A short click is measured padded with silence: the 400 ms window needs it.

## Sounds waiting for Wouh (`drive.py`)

Every sound of the game Wouh has not approved is in the team's sounds Drive, folder [« Ajout de l'IA / Placeholder
dev »](https://drive.google.com/drive/folders/1cpS-sggUEdglMW09x3cNfZB5SxfljnXH), sorted like his own folders next to it
(role or `Générale`, then the moment). Asked by Poyo on 2026-12-26 for the sounds of that day and all the next ones.

- `drive.json`: every FMOD event is either in `sounds` (where it goes, French name), or plays only files listed in
  `wouh` (his own, or approved by him), or in `unused`. `drive.py check` says what is missing; the `sound_drive_guard`
  hook runs it on each commit that touches the FMOD project.
- Upload: by itself, by the watcher of `tools/build/local_ci.py`, when the FMOD project changes on Dev. By hand:
  `python tools/sound/drive.py push` (`--dry-run` to look).
- A layered event is sent as the game plays it, its parts in `Morceaux`. Random takes are numbered.
- **Wouh moves a sound to one of his folders, or removes it**: it is never sent again as long as it does not change.
- **Wouh approves or replaces a sound**: its audio files go in `wouh`, its event leaves `sounds`.
- **A sound leaves the game, or gets a new version**: ours is never deleted, it moves by itself to `Archive`, under the
  same folders, with the date (Poyo, 2026-12-26).
- rclone remote `gdrive-sons` (scope `drive.file`: it only sees the files it created), with the game's own Google client
  « Corruption du Portail sons » (Google Cloud project `corruption-du-portail`, published: a client left in test mode
  loses its access after 7 days). Google asks a published client for a home page and a privacy page:
  `firebase/hosting/` (`cd firebase && firebase deploy --only hosting`). To set it up again on another PC: the client's
  id and secret are in the Google Cloud console (Google Auth Platform, Clients), then `rclone config create gdrive-sons
  drive scope=drive.file client_id=… client_secret=…`.

## This project: FMOD (`engine.py`)

`engine.py` makes `sound.py` speak FMOD: `reference` and `check` render events from the built banks with the game's
own FMOD runtime (`tools/fmod/banks.py`), and `sound.py fmod <spec>` puts finished sounds into events. Finished
sounds go to `FMODProject/Corrupted/Assets/SoundMaker/<subject>/`, credits to `FMODProject/credits.json` →
`CREDITS.md`, specs next to their recipe as `recipes/<subject>.engine.json`. Measured here: clicks ≈ -29, table
objects -24, game moments ≈ -19.5, powers ≈ -14, ambience ≈ -23, music ≈ -22. Code may scale a sound further
(`GameAudioManager.PlayOneShot(event, volume)`): the candle ignites at 0.8.

### Spec (`sound.py fmod`)

```json
{"bank": "VoteCandle",
 "events": [
  {"path": "event:/Interface/VoteCandleIgnite", "files": ["SoundMaker/vote-candle/candle_ignite.wav"],
   "bus": "bus:/Sfx", "volume": 0, "pitch_random": 0.6, "volume_random": 1.5}
 ]}
```

A sound made of several parts at their own moments (a scene: a rise, chains closing on cue, a drone) is a
**layered** event: `layers` instead of `files`, one audio track each, the timing done by FMOD rather than baked
into one file:

```json
{"path": "event:/Interface/ChainLift", "bus": "bus:/Sfx", "volume": 2.5,
 "layers": [
  {"name": "Rise", "files": ["SoundMaker/chain-reveal/rise_dark.wav"], "start": 0, "volume": 0},
  {"name": "Cuff R", "files": ["SoundMaker/chain-reveal/chain_1.wav"], "start": 0.78, "volume": -5, "pitch_random": 1},
  {"name": "Drone", "files": ["SoundMaker/chain-reveal/drone_evil.wav"], "start": 1.8, "volume": -9}
 ]}
```

Per layer: `files` (several = random), `start` (s on the event's timeline), `volume` (dB), `pitch` (semitones),
`pitch_random`, `volume_random`; per event: `volume` (dB, the whole event: set it so `check` lands on target).
`fade_out` (s, per event): how long it fades when the code stops it before its end (`StopEventInstance`), instead of
being chopped.
Each part is one take of the recipe (normalized to its category alone); the layer volumes give the balance. A scene
the code follows beat by beat (a sound per moment of an animation) is one event **per beat**, played by the code at
that beat's time: the sound stays on the picture even when a frame drags.

An existing event keeps its GUID, effects and references: its audio tracks are emptied, the first kept, the others
deleted.
Several `files` = one random take per play (multi instrument). `pitch_random` (semitones) / `volume_random` (dB)
add FMOD random modulators, so a sound heard often never repeats exactly. Then every bank is built and checked
against the project (`tools/fmod/README.md`).
