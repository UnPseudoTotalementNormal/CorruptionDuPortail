---
name: maquettes
description: Have Poyo pick a game screen on mockups before coding it — an HTML page of numbered variants drawn as real 16:9 game screens (real art, real menu background, interactive when the screen is), opened on his phone through "Aperçu de l'appli" or in a browser, with 👍/👎 votes and remarks sent back to Claude, one capture per variant, then the choice recorded. Use for any new screen or visible UI change of the game ("fais-moi des maquettes", "maquette", "montre-moi avant de coder", "mockups", "propose plusieurs designs"), and before coding any new interface (the ui-slop rule says to show mockups first) — without waiting for him to say « maquettes », also in the middle of another skill or task that leads to a visible change.
metadata:
  template: maquettes
  template-version: 1.13.2
---

# Maquettes (Corruption du Portail)

Poyo chooses on evidence: a screen is coded only after his vote on mockups, even a « c'est moche » that looks obvious.
Everything lives in `tools/maquettes/`: one folder per subject, one precise question (`roles-book`, not a whole part of
the game), one page per round (`v1.html`, `v2.html`…; the old one stays). Kit: `common/mock.css`, `common/mock.js`
(always the last script) and what the project adds to it; server `serve.py` (port 5198). The technical detail (kit,
server, captures, layouts, placing, what this project adds) is in `tools/maquettes/reference.md`: read it when the step
needs it, not before.

## 1. Before drawing

- Read the screen's code, `CLAUDE.md`, the project's memory and `~/.claude/ui-slop.md` (what he refuses).
- A screen that exists is drawn from the real one, open next to it: same lines in the same order, same words, same
  sizes; only what is in question changes. Safest: its real capture of the day as the background, and on top only what
  changes or is touched (`reference.md`). A screen drawn from memory makes the frame useless.
- **His past choices.** What he asks to change was often chosen by him on mockups. Before drawing, find who decided it:
  `grep -rn` the element's words (name of the screen or line, its labels, its numbers) in the project's memory, in
  `CLAUDE.md` and `.claude/rules/` (lines « maquettes vN : X ») and in `tools/maquettes/*/retours.txt` of the main
  checkout (out of git, a worktree does not have them).
  - It is his choice: say so in the message's first sentence, with its reference (« Cette ligne, c'est ton choix :
    <subject> v<N>, <variant>, le <date> ») and in the page's « Aujourd'hui » header. That choice stays the default
    variant (`X0`), and a section asks what bothers him now (one variant per possible reason).
  - A variant that undoes another of his choices (an entry he placed, a gesture he wanted, a label) says so in its
    sentence, with the reference (« défait ton <variant> de <subject> v<N> »).
- **His tastes already said.** Gather from the memory and his remarks in the project those that touch what is about to be
  shown (a colour too strong, an effect refused, a size). Write them at the top of the page with their reason (« Déjà dit :
  trop orange »), never the variant's name alone, and reread each variant against that list; one that goes against it says so.
- The page's header says, before any variant:
  - **Référence**: two or three games that already do the thing, seen for real, with links (the one he cites first).
    To look at, not to trace: at least one variant in Corruption du Portail's own style.
  - **Aujourd'hui**: what Corruption du Portail does now, read in the code, what is missing, and what he chose himself.
  - **La scène**: one concrete moment of a game where it matters, the same on every frame.
  - **Sans question**: what has only one sensible answer, and the technical means (settled by Claude, never voted).
- **Open request** (a style, a mood, a redesign, « j'aime aucun »): first a fan, 8 to 10 directions with nothing in common,
  no other section. Each as detailed as if it were alone: its key screens and its moments, real texts, finished; never a
  sketch nor a single screen, which cannot be judged. His 👍 are dug into on the next round. None in the looks an AI falls
  into by itself (`reference.md`).
- The questions: only those whose answer changes the code and that he would not settle with his eyes closed, including
  those that do not show (rules, what happens on failure, what counts). A wording alone does not make a section. Each
  variant can be coded (engine limits checked before showing it). What he only has to see has no vote buttons
  (`data-a-voir`).
<!-- local:regarder -->
- The screen's controller, UXML/USS or Canvas prefab, and `project-context.md`'s UI gotchas.
- Autoplay captures (`AutoplayRuns/**.png`), the scene's sprites, the art files.
<!-- /local -->
<!-- local:gouts -->
- Visuals stay **placeholder and design-owned**: no invented palette, reuse the game's art, fonts and
  tokens. Diegetic, not web/SaaS (the grimoire won over a web look).
- Player text in French, no em dash (« — »).
- No wax seal: refused twice (T21, then the roles board), Claude had put it back.
- Only fonts the game ships (IM FELL English, EB Garamond): a variant in Georgia was voted then could
  not be coded. Fell's digits read badly (« 1 » read as « I »).
<!-- /local -->

## 2. The page

- One section per question; 2 to 5 **really different** variants (8 to 10 for a fan), the most direct one included; the one
  Claude would take marked « (par défaut) » in its name. Never a single proposal « to approve ».
- Reworking a screen that exists: an « Actuel » variant (`X0`) in each section, and all of the screen's information kept.
- A rule or a behaviour is shown as a concrete scene on the real screen (before, after), starting from the real state
  before and going through the states the feature will meet (moving, a long wait at its real duration).
- What appears, goes or changes place does it smoothly, never at once.
- What moves moves (looping scenario, key moments bar, `?at=`), what is touched can be touched, a gesture is played, a
  place is dragged rather than guessed. How: `reference.md`.
- **Placing, sizing, framing in the 3D scene**: the game's real models in the page (.glb and three.js, `reference.md`),
  moved with a finger, the fullest case (14 players) one touch away. The page says what the object hides; the place and the
  camera go with his votes, at the game's scale. The final look (light, matter): an image of the game.
- Real texts and real data, Corruption du Portail's colours, fonts and images. The fullest, the emptiest and the longest
  case are one touch away (fourteen players, a two-line name).
- A label he chose never changes in passing (changing it is asked, in variants).
- **What changes the whole screen comes first.** A section whose answer changes the whole screen (its style, shape,
  layout, where the thing goes) is the page's first one, marked `data-forme`; each section after it is drawn in its
  choice (`data-suit`, `reference.md`). He sees his choices add up from one section to the next. Never a section drawn
  in the old screen while a section above or below changes it.
- The round's number: the first free `v<N>`, taken right before writing. The page's classes prefixed (the kit's are
  reserved), in its head `<meta name="clawd-session" content="…">` with the value of `$CLAWD_SESSION` if it exists (his
  votes then wake this session), its script in `(() => { … })()`, written with Write or Edit. At the bottom `<textarea
  id="global">` and `<button id="send">`.

## 3. Reread, capture

- Reread the page critically and redo what does not pass: full header; each section a real question with several
  answers; what moves moves; each remark of the round before visible; no error in the console; neither less polished
  nor less alive than a page he liked.
- **Push the drawing.** The page right, one more pass on what is drawn (scenery, object, character, icon, mood): light,
  matter, depth, movement. A menu keeps the game's style and nothing is added to it: look there for what must be seen
  first, wasted room, cut titles, spacing. Round of edits: only what changes, he is waiting in front of his page.
- This folder's server runs and comes back by itself at PC start; if it serves another folder, a free port
  (`reference.md`).
- One capture per variant in `<subject>/captures/v<N>/<id>.jpg`, plus the whole page at a phone's width.
- **Look like him.** Enlarge each capture and its busy spots, and fix before showing what he would point out: hidden, cut,
  too small or too dark (black on black); overlapping, sticking out, floating or not touching; upside down, or not
  recognisable without its name; the variant understood only with its sentence. A movement: three instants. One pass only,
  a doubt is left. A long render (film, build) goes after, reread on one still per variant.
- **Next to the real thing.** An image he gives, a screen or an object that exists: reference and variant on one sheet,
  same size, with their numbers (light, colour, size, place). A gap that is not the question gets fixed, or is said in the
  variant's sentence. That sheet is for rereading: in the page and the message the variant keeps its full width, never
  shrunk to make room for the real one, which goes under it or one touch away.

## 4. Show it, read his votes

- The message gives the page's link, bare and alone on its line (http://127.0.0.1:5198/<subject>/v<N>.html, never in
  backticks, server checked before), the captures as images one per line, and « vote sur la page » (« puis dis-moi » when
  it cannot wake the session). The site is the decision channel: never the same choices through AskUserQuestion; a question off the screen becomes a
  section of word variants.
- His votes land in `<subject>/retours.txt`, next to the page and in the main checkout, which keeps them when the worktree
  goes: read it first, even if he does not mention it. « Envoyer et relancer » wakes
  the session, « Envoyer seulement » keeps the votes and starts nothing (he will write himself). Only a page's last send
  counts. Nothing new while he says he voted: `retours.log`, and the text to paste the button gives
  him; code nothing.
- **Clear**: a single 👍 in the section; two 👍 and his answer under the section (together, a choice in the settings, pick
  for me); or a 👍 whose remark codes as is (a threshold, a condition, « X par défaut, Y à un tap »). Two 👍 and « autre »
  (the starting choice): what he wants is in his remarks; no remark, ask him.
- **New round** on that piece: a 👍 that asks to imagine (« mais », « plutôt », « combine », another idea); a remark
  that ADDS something to see (a button, an icon, a panel, an animation), even under a 👍: never drawn, so never coded as
  is; a remark that reads two ways (one variant per reading). The rest of the vote can be coded meanwhile: say so.
- A question in a remark, or a message that contradicts the votes: answer before coding. A section without a vote: say
  the « (par défaut) » taken, never silently.
- « Pas clair », « pas intuitif »: study the rule under the screen and show it with the real numbers, not a new layout.
  « Ça fait X » without a why: a section of hypotheses. Everything refused: ask why in one line.
- « J'aime l'idée mais mal fait »: three or four drawings of the same idea on the next round, not an edit.
- A round of edits shows again only what is still open, the choices made said at the top; a subject voted piece by piece
  is shown again assembled. A chosen variant + an edit = that edit alone, literally.

## 5. Code the vote

- Before, in the message: what will be coded, variant by variant; nothing from a variant not chosen; a gap forced by the
  code is said (a round if it changes what he sees). A visible change that was on no mockup is mocked up.
- After: each choice and each remark ticked, a capture of the real screen next to the chosen variant.

## 6. Keep the choice

`retours.txt` is a draft, out of git (`tools/maquettes/.gitignore`): the choice is kept as follows.
- In the page, at the top: `<meta name="choix" content="v2 : A1 + B2, 2026-12-23">` (`v2`: this page's round), before the
  commit. He answered in words, or the subject is dropped: the same, with his words (`v2 : abandonné, « laisse tomber »,
  2026-12-23`). With no vote received and without this line, the contents page keeps the page in « À voter ».
<!-- local:garder -->
- Commit the page and its captures with the task (never a mockup-only commit): they are the spec's
  visual reference. Cite the chosen variants in the spec / memory (« maquettes personnalisation v1 : E2, B2 »).
<!-- /local -->
- A new taste or a clear refusal goes to the memory (and to `~/.claude/ui-slop.md` if it is UI slop).
<!-- local:propre -->

## Rendering game art with Blender (headless)

Game art in mockups is rendered from the source (`.blend`) rather than drawn as placeholders; crop and
save as `.webp` to keep the repo light. Shared art lives in `common/` (`menu_bg.jpg`, book textures
`parchment`, `leather`, `waxseal`) and `fonts/` (IM FELL English, the role book's font).

`"C:/Program Files/Blender Foundation/Blender 5.2/blender.exe" -b file.blend --python script.py`. Traps met:
drivers can force `hide_render` (remove the object's `hide_render` drivers before hiding); to render one
part alone but correctly occluded, set the other parts `is_holdout = True` (transparent film); textures
are resolved relative to the `.blend` (keep the Drive's folder layout).

## Rendering a game object from Unity (headless) for a mockup

To place a real 3D object of the game on captures (the vote candle, T19): render it from your own headless editor
(`tools/HEADLESS_UNITY.md`), same viewpoint as the capture, alone, with a transparent background.
- Fit the capture's camera first (seated vote view: eye ≈ (0, −4.1, −15.4), pitch 33°, vertical field 40°, fitted on
  the table corners) so the object lands where the game would draw it.
- Put the object's parts on a **free layer** (25) and cull to it. An outline (hover, vote…) comes from the
  renderers' rendering layer bits, not the GameObject layer: `gameObject.SetOutline(OutlineState.Hover)` to show it.
- Transparency: render twice, on black then on white (post-processing on, it is the game's look), alpha =
  1 − (white − black) / (white₀ − black₀) with the backgrounds' own values (tonemapping keeps white below 1), colour =
  (black − black₀(1 − alpha)) / alpha. Additive parts (a flame) come out right this way; add their glow in the page
  (CSS radial gradients, `mix-blend-mode: screen`).
- Note in the page script the image's scale against the game's (focal ratio) and the pixel under the object's foot: the
  page sizes it with the depth where it is dropped.
<!-- /local -->
