# Maquettes: the technical detail

Read by the `maquettes` skill when a step needs it, not before. Copied from the kit of the `maquettes` template: what
the project adds (its own kit, its captures, its model pages) goes in the last section, « Own to the project ».
A session in a worktree (`.claude/worktrees/<name>/`) writes its pages in its worktree's `tools/maquettes/`: the main
checkout's server serves them too, no copies. Mocking up another app: with that app's
maquettes skill, in its folder.

## Look at the real thing

- A screen that exists: its real capture or the game running, next to you while drawing. Rereading: a frame's capture
  and the real capture side by side; every gap that is not the question gets fixed.
- **The real capture as the background**: an image at the screen's size in `background`; to insert a line, two slices of
  the same image shifted (`background-position`), the line drawn between them with the font and colours read on the image
  (PIL `getpixel`). What is touched or moves is drawn on top. Capture of the day only (redo it first if the screen changed).
  A page where nearly everything changes is redrawn.
- A reference: the game, app or site opened for real, a video or captures, a search; gestures and timings included,
  sources as links.
- **Looks an AI falls into by itself**, to avoid in a fan: cream background, serif title and terracotta accent; black with
  a single bright accent; thin newspaper rules; rounded cards all alike; small capital labels, « A · B ».

## The kit (`tools/maquettes/common/`)

- `mock.css`: page chrome, `.phone` frames (360 × 740, variants side by side in `.row`) and `.screen` frames (16:9
  drawn at 1600 × 900 in `.stage`, variants one under the other in `.stack`); the project's colours and fonts.
- `mock.js`, **loaded last**: theme, scaling, `?only=E1` (one frame alone, for captures), votes, checked send, pinch
  and « Taille réelle | En entier » on the phone, keyboard only on a real touch of a field.
- A variant: `<div class="variant" data-id="E1">` with `.vhead` (`.vid` + `.vname`), `.vdesc` (one or two sentences:
  what changes and why), then the `.screen` frame. Models: the pages listed in « Own to the project », or the last page
  made. A word variant (a question off the screen) has no frame.
- `<section data-a-voir>`: what must be seen to judge the rest (the current screen moving, the starting scene), without a
  question: no thumbs, no remark, nothing sent.
- Two 👍 in a section: a line opens under it (« Ensemble », « Au choix dans les réglages », « Choisis pour moi », « Autre »,
  chosen beforehand). His answer goes with his votes (`E1 + E2 : au choix dans les réglages`).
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
- **One program serves the mockups of every project of the PC**, each on its port, and comes back with the PC (old pages are
  reopened outside any session): `~/.claude/maquettes/serveur-unique.py`, its list `projets.txt` beside it. `--liste` says
  who answers on each port; `--ajouter 5198 <full path of tools/maquettes/>` puts this project in it, `--demarrage`
  registers it at logon and starts it. It rereads the list and each `serve.py` every 20 s: a changed `serve.py` takes effect
  with nothing to restart. What failed: `~/.claude/maquettes/serveur.log`.
- Never `python -m http.server` to show a page: it has no `/retours`, his votes go nowhere, and it keeps a project's port.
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
  "$E" --headless=new --use-angle=d3d11 --ignore-gpu-blocklist --user-data-dir="$TEMP/mock-shot" --hide-scrollbars \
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

- **Magnifier**: `python common/cote-a-cote.py --loupe <capture> <out.png> 640,220,280,150 …` enlarges the busy spots,
  several on one sheet. A small thing is not judged on the whole capture.
- **Next to the real thing**: `python common/cote-a-cote.py <reference> <variant> <sheet.png>` writes the sheet and both sets of
  numbers (light, lit part, saturation, colour). In the page the variant keeps its full width; the real one goes under it
  (`<figure>` of the same width) or one touch away.
- **Scouting** (filmed game, 3D): one still per variant, all on one sheet, reread before filming; places and settings in a
  file read at launch, to correct without a new build.
- **Format**: a kept capture is saved as WebP (PIL, `quality=88`), 6 to 10 times lighter than PNG for a game image. A film over
  5 MB stays out of git (`*.mp4` in the subject's `.gitignore`), one still in its place.

## Feedback

**« Envoyer et relancer ».** A page whose head has `<meta name="clawd-session" content="…">` (the value of `$CLAWD_SESSION`,
given by Clawd to its sessions) has two buttons. « Envoyer et relancer » keeps the votes then tells Clawd (`wake` of
`serve.py`, `POST /code/voted` on this PC): the session goes on with them, and the agent that launched it knows. « Envoyer
seulement » keeps them, he will write himself. No Clawd, too old, or a session it does not know: the button says « dis-le à
Claude dans la session ». Without that line, one button. `serve.py` refuses a send coming from another site.

The « Envoyer mes retours à Claude » button appends to `<subject>/retours.txt` (dated) the page's whole state: a new
send of the same page replaces the previous one (`--- … (remplace 14:02)`). `retours.txt` is out of git
(`tools/maquettes/.gitignore`). A send the server did not take says so on the button and gives the text to paste
(`Page : …` then one line per variant): it reads like a send, and the server is repaired before the next round.
`tools/maquettes/retours.log` says what was received, ignored, and in which folder.

A page written in a worktree: its votes go to the main checkout, which keeps them, with a copy next to it. The contents page
puts in « À voter » the last round of each subject, unless it received a vote (`retours.txt` or `retours.log`), its choice is
written in the page (`<meta name="choix" content="v<N> : …">`, step 6), or there is nothing to vote on (only `data-a-voir`
sections, or a page without `common/mock.js`).

The link tapped in Clawd Code on the phone opens in « Aperçu de l'appli »; on the PC, in the browser.

## The game's 3D objects in the page

- `blender -b --python common/fbx2glb.py -- <model.fbx> <out.glb> 9000`: a few seconds per model, faces reduced, measures
  printed. The scale is read in the scene, not in the model (GameScene stretches the table by 6.42 × 9.59 × 7.49). Textures
  apart, as 1024 px JPEG.
- three.js local (`three.module.min.js`, `GLTFLoader.js`, same version, `importmap` in the head), loaded when the section comes
  near the screen, drawn only while visible.
- The camera is fitted on a real capture (same table edges), a side view one touch away. Cards, cork board: taken from the
  capture. The page says what the object hides.
- `touch-action: pan-y` on the canvas, and `preventDefault` on `touchmove` only during a drag: the page scrolls otherwise.
- What goes with the votes: `data-retour`, filled only once he moved something, in the game's units.
- Captures: headless Edge with `--use-angle=d3d11 --ignore-gpu-blocklist`, never `--disable-gpu` (empty image, no error).
- Worked example, this game's night table and candle, 6 to 14 players: `C:/Users/azert/Projects/clawd/maquettes/skill-maquettes/trois/`
  (`table.js`, the two `.glb`, three.js).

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
