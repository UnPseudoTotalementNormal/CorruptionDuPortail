# Maquettes: the technical detail

Read by the `maquettes` skill when a step needs it, not before. Copied from the kit of the `maquettes` template: what
the project adds (its own kit, its captures, its model pages) goes in the last section, « Own to the project ».
A session in a worktree (`.claude/worktrees/<name>/`) writes its pages in its worktree's `tools/maquettes/`: the main
checkout's server serves them too and writes their feedback there, no copies. Mocking up another app: with that app's
maquettes skill, in its folder.

## Look at the real thing

- A screen that exists: its real capture or the game running, next to you while drawing. Rereading: a frame's capture
  and the real capture side by side; every gap that is not the question gets fixed.
- A reference: the game, app or site opened for real, a video or captures, a search; gestures and timings included,
  sources as links.

## The kit (`tools/maquettes/common/`)

- `mock.css`: page chrome, `.phone` frames (360 × 740, variants side by side in `.row`) and `.screen` frames (16:9
  drawn at 1600 × 900 in `.stage`, variants one under the other in `.stack`); the project's colours and fonts.
- `mock.js`, **loaded last**: theme, scaling, `?only=E1` (one frame alone, for captures), votes, checked send, pinch
  and « Taille réelle | En entier » on the phone, keyboard only on a real touch of a field.
- A variant: `<div class="variant" data-id="E1">` with `.vhead` (`.vid` + `.vname`), `.vdesc` (one or two sentences:
  what changes and why), then the `.screen` frame. Models: the pages listed in « Own to the project », or the last page
  made. A word variant (a question off the screen) has no frame.
- Kit classes are reserved: `page`, `row`, `stack`, `stage`, `variant`, `vhead`, `vid`, `vname`, `vdesc`, `phone`,
  `screen`, `card`, `nav`, `toggle`, `vote`, `send`… (see `mock.css`). The page's own carry a prefix (`rb-page`). Its
  script in `(() => { … })()`: a global `const top` or `name` breaks the page (`window.top`).
- Redrawing a frame (moment, tab, animation) replaces only the frame (or its content), never the `.variant` nor the
  section: `mock.js` put the votes there.
- Pages and scripts with Write or Edit, never with a bash heredoc (apostrophes, `\`).
- A page long to prepare (images to render) is written `v<N>.brouillon.html`, renamed `v<N>.html` when everything is
  ready: the contents page shows it only then.

## Layouts, movement, gestures, placing

- `<section data-forme="P1 P2 P3">`: the section that decides the screen's shape, its style included, always the page's
  first (the variants the others can be drawn in; no list: all of them). Each section that depends on it:
  `<section data-suit>`, its frames drawn in each layout (`<div class="screen" data-dans="P1">`, the kit hides the
  others), or redrawn on the `mockforme` event (`detail {forme, section}`). The kit shows them in the deciding
  section's last 👍 (else its « (par défaut) »), writes « Dessinée dans P3 » above with a way to see another, and his
  feedback says which one he looked at. Capture: `?only=C2&forme=P3`.
- Movement: short looping scenario, a key moments bar at the top (one button per step, « ▶ En boucle ») that freezes
  every frame at the same instant, `?at=<ms>` for captures, a « Ralenti » for a short movement.
- A gesture (hold, drag, pinch, double tap): the frame answers it (pointer events, finger and mouse).
- A place: `<img class="place" data-name="bougie" data-x="391" data-y="757" data-scale="1">` inside a `.stage` (x, y =
  its anchor in stage pixels, bottom centre by default), dragged with the finger or the mouse; `data-scale` adds a size
  slider (`data-scale-min` / `-max`) and « Remettre ». The kit sends it with the remarks; `mockplace`
  (`detail {variant, name, x, y, scale}`) to react, `el.dataset.info` for what the code will need (e.g. the world
  position under it).
- A setting he makes himself: an element whose `data-retour` is not empty goes as is with his votes.
- Media: a video plays; a text a model will write is written by that model (its real prompt), otherwise the variant
  says it is a target.

## Server

- `curl -s http://127.0.0.1:5198/qui` must print the path of this `tools/maquettes/`. Nothing: start `serve.py`
  detached from the main checkout (Windows, through PowerShell: `Start-Process pythonw -ArgumentList
  'tools/maquettes/serve.py' -WorkingDirectory <main checkout> -WindowStyle Hidden`; from Git Bash, `start` included,
  it dies with the command; macOS and Linux `nohup python3 tools/maquettes/serve.py >/dev/null 2>&1 &`), check again.
- It comes back by itself after the PC restarts (old pages are reopened outside any session): if it is not registered,
  register it at login (Windows: value `Maquettes-Corruption du Portail` of
  `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, `pyw.exe` or `pythonw.exe` followed by the full path of
  `tools/maquettes/serve.py`; macOS and Linux: `@reboot` in `crontab -e`).
- Another path or another answer: the port is held by another project or another server (Clawd's mockups use 5199),
  take a free port (`PORT` of `serve.py` and the skill). Pages are shown only through this server (opened as a file,
  by a static server, the project's dev server or a preview panel, the votes go nowhere). After a change of
  `serve.py`, restart it.
- With Clawd: the preview lists only running servers; server just started, request `/` once, then
  `curl -s -o /dev/null -w "%{http_code}" http://127.0.0.1:8766/code/preview/p/5198/qui` = 200 (a 404: wait).
  It opens `/`, the contents page served by `serve.py` (no `index.html`: it would hide it).

## Captures

- One per variant in `<subject>/captures/v<N>/<id>.jpg` (headless Edge, own profile):
  ```bash
  E="/c/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"
  "$E" --headless=new --disable-gpu --user-data-dir="$TEMP/mock-shot" --hide-scrollbars \
    --force-device-scale-factor=1 --window-size=1600,900 --virtual-time-budget=3000 \
    --screenshot="$(cygpath -w $PWD/E1.png)" "http://127.0.0.1:5198/<subject>/v1.html?only=E1"
  ```
  then convert to a 1200 px JPEG (PIL) to keep the repo light.
- The whole page at a phone's width: headless Edge does not go below 492 px (narrower, the capture is cropped and shows
  a false overflow), so the page in a 412 px iframe from a local file (`$TEMP/tel.html`: `<body style=margin:0><iframe
  src="http://127.0.0.1:5198/<subject>/v<N>.html" width=412 height=900 style=border:0>`), captured with
  `--window-size=412,900`. `?only=` captures have neither the header nor the sections: a style clash hides there.
- Read them (Read) to check, then put them in the answer: `![E1](C:\…\E1.jpg)`, one per line (Poyo may follow from
  his phone).

## Feedback

The « Envoyer mes retours à Claude » button appends to `<subject>/retours.txt` (dated) the page's whole state: a new
send of the same page replaces the previous one (`--- … (remplace 14:02)`). `retours.txt` is out of git
(`tools/maquettes/.gitignore`). A send the server did not take says so on the button and gives the text to paste
(`Page : …` then one line per variant): it reads like a send, and the server is repaired before the next round.
`tools/maquettes/retours.log` says what was received, ignored, and in which folder.

The link tapped in Clawd Code on the phone opens in « Aperçu de l'appli »; on the PC, in the browser.

## Own to the project

- Frame: `.screen` (16:9 game screen drawn at 1600 × 900, variants one under the other). Model page:
  `personnalisation/v1.html` (interactive layered cat, vignettes, menu mock); an object rendered from the game with a
  transparent background: `compte-a-rebours/v3.html` (the real candle, the seated view's camera fitted on the capture,
  its place mirrored on the night's top view). How to render: the skill's last sections (Blender, Unity headless).
- Shared art in `common/` (`menu_bg.jpg`, book textures `parchment`, `leather`, `waxseal`) and `fonts/` (IM FELL
  English, the role book's font).
- A subject that exists in the main checkout gets its `retours.txt` there, even when the page is served from a
  worktree: read both. « C'est nickel » with no send read is not a vote: never guess « all of them » (2026-11-18, his
  👍 landed in the main checkout's file a moment later, two cries he had left out went into the game).
- A remark that adds something to see is a new round even under a 👍 (2026-12-04, role-nuit v1: « 👍 avec un bouton
  pour le cacher/montrer de façon smooth » was coded as an invented tab; Poyo: « j'aurais aimé une maquette, c'est
  quand même un nouveau visuel »).
