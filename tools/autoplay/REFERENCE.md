# Autoplay — feature reference (Corruption du Portail)

Everything the autoplay framework can do today, in one place. How to *use* it (goal → run → evidence → answer):
the `autoplay` skill (`.claude/skills/autoplay/SKILL.md`). How to *add* to it: the package's `EXTENDING.md`.
Headless editor + Unity CLI workflow: `tools/HEADLESS_UNITY.md`.

Keep this file exact: a lever, event or check that is added, renamed or removed is updated here in the same commit.

## The package lives in its own repository

The game-agnostic part is [`com.unpseudo.autoplay`](https://github.com/UnPseudoTotalementNormal/com.unpseudo.autoplay), pinned by tag in `Packages/manifest.json`
(`…com.unpseudo.autoplay.git#vX.Y.Z`). Unity installs it in `Library/PackageCache/com.unpseudo.autoplay@<hash>/`:
read-only, renamed on every update, **never edit it**. Its docs (`README.md`, `EXTENDING.md`, `CHANGELOG.md`) and
tools (`Tools~/`) are there; `tools/autoplay/autoplay-tool.sh --dir` prints the tools folder and
`tools/autoplay/autoplay-tool.sh <tool> [args]` runs one (`run_scenario.py`, `contact_sheet.py`, `compare_runs.py`…).
Python game tools use `tools/autoplay/autoplay_pkg.py`; a scenario's analyzer command writes `{tools}`.

- **Update**: bump the tag in `Packages/manifest.json` (releases: the package's `CHANGELOG.md`), let Unity resolve
  (`packages-lock.json` changes too), compile, run the relevant scenarios, commit both files.
- **Change the package** (anything that works for any game): clone it into `Packages/com.unpseudo.autoplay/`
  (gitignored here; an embedded package overrides the manifest, and the tools resolve to it), work and test against
  this game, commit + push there, release a tag (`package.json` version + `CHANGELOG.md` entry), bump the tag here,
  delete the clone. Anything that knows this game stays in the adapter (`Assets/Scripts/Autoplay`) or `tools/autoplay`.
- A worktree without `Library` yet borrows the main checkout's tools (the resolver says so on stderr).

## Layers

| Layer | Where | Owns |
|---|---|---|
| Package (game-agnostic, [`com.unpseudo.autoplay`](https://github.com/UnPseudoTotalementNormal/com.unpseudo.autoplay)) | `Runtime/` | runner, journal, captures + state export, animation recorder, command line, dev-build bootstrap, window guard, virtual mouse / keyboard (`AutoplayVirtualInput`) |
| Package tools | `Tools~/` (`tools/autoplay/autoplay-tool.sh --dir`) | `unityctl.sh`, launchers, `run_scenario.py`, `campaign.py`, `compare_runs.py`, `contact_sheet.py` |
| Game adapter | `Assets/Scripts/Autoplay` | `CdpAutoplayGame` (levers, host/client roles), `AutoplayDriver` (bot brain; real-input partials `AutoplayDriverRealInput`, `AutoplayDriverTour`, `AutoplayDriverLobby`), `AutoplayUiLocator`, `AutoplayMenuTour`, `AutoplayInputMask`, `AutoplaySelectionAutopilot`, `AutoplayComposition` |
| Game tools | `tools/autoplay` | `unityctl.sh` wrapper (FMOD guarded files), `autoplay-tool.sh` / `autoplay_pkg.py` (package tools finder), analyzers, sweep, campaign, `scenarios/*.json` |
| Prod seams (dev use only) | `SelectionFlowService.Autopilot` (`ISelectionAutopilot`), read-only `CardPickerManager` accessors | |

## Commands (`tools/autoplay/unityctl.sh`)

| Command | Does |
|---|---|
| `compile` | refresh + compile in your headless editor, prints errors (refuses while a PlayMode run is in flight) |
| `editmode [filter]` / `playmode [filter]` | run tests in the headless editor |
| `build` | windowed Development build into `Builds/Autoplay/` (FMOD settings guarded) |
| `play-build <seed> [port]` | one player: host + 7 simulated bots, in the background |
| `play-net <clients> <seed>` | host + N real UDP clients (separate processes), bots fill to 8 |
| `last-run` | summary of the newest run (outcome, trace, counters, deduplicated errors) |

`play-build` / `play-net` refuse to start (exit 6) when a script, scene, prefab, shader or UI file under `Assets/` is newer than the last build (`Builds/Autoplay/build-result.json`; a rebase or a pull counts): run `build` first. `AUTOPLAY_STALE_OK=1` plays the old build anyway and marks the run `BUILD-STALE.txt`: its captures show the old code, never present them as the branch or Dev. Every run gets `build.txt` (commit, branch, uncommitted files of its build): read it before saying what a capture shows.

Environment: `AUTOPLAY_MAX_PARALLEL` (exactly N runs at once, no memory condition; 1 = alone; unset = two when the memory allows it; give each lane its own port: `run_scenario.py --port`), `AUTOPLAY_ARGS` (every process), `AUTOPLAY_CLIENT_ARGS` (every client), `AUTOPLAY_CLIENT1_ARGS` (client 1
only), `AUTOPLAY_TIMESCALE`, `AUTOPLAY_TIMEOUT`, `AUTOPLAY_SCENARIO`, `AUTOPLAY_VISUAL_PICKER=1`, `AUTOPLAY_PROJECT`,
`AUTOPLAY_GUARDED_FILES`.

## Player arguments (`-autoplay-<key> [value]`)

`-autoplay` turns the mode on. A bare flag reads `true`. Unknown keys still reach the adapter (`config.Option(key)`).

### Package (any game)

| Arg | Meaning |
|---|---|
| `game <name>` | adapter to run (default: the only registered one, `cdp`) |
| `scenario <name>` | label of the run folder (default `build`) |
| `seed N` | seeds bots, composition and `UnityEngine.Random` |
| `timescale X` | game speed |
| `timeout S` | real-seconds budget before the run fails |
| `port N` / `port-strict` | UDP port (next free one is taken unless strict); use 7850–7899 |
| `out <dir>` | runs root (default `persistentDataPath/AutoplayRuns`, the wrapper points it at `AutoplayRuns/`) |
| `no-png` | captures write the state JSON only |
| `png` | screenshots on even with `no-png` (the net launcher gives every client `no-png`) |
| `sound` | do not mute |
| `restore-hwnd <hwnd>` | window to hand focus back to (set by the launcher) |
| `real-input` | the window guard lets the game lock the cursor while the player is unfocused (an unfocused lock never captures the OS cursor, measured); the game adapter drives the UI by virtual devices (below) |
| `fast-phases <regex>` + `fast-timescale X` | phases matching the regex run at X (paused while recording) |
| `record "kindRegex:seconds[,…]"` | record N game seconds frame by frame after each matching journal event |
| `record-fps N` / `record-width W` | recording rate (default 20) and frame width |
| `fps N` | cap this process's frame rate (`launch-net.ps1 -ClientFps`, 30 by default for clients); game time unaffected |
| `budget "regex:seconds;…"` | watchdog: real-seconds budget override for the steps / phases whose name matches (`boot`, `host`, `setup`, `start`, `phase <label>`) |
| `stall-idle S` / `stall-factor F` / `no-watchdog` | watchdog: a step is suspect once over budget AND no game event for S s (25); it fails at F× budget (3); off |

### Corruption du Portail adapter

| Arg | Meaning |
|---|---|
| `role host\|client` · `connect <ip>` | process role in `play-net` (set by the launcher) |
| `players N` · `bots N` · `clients N` | seats; the host waits for N clients, then fills with bots. 5 to 14 players in all (the classic presets): fewer fails at the start with « no classic RolePreset », about two minutes lost |
| `force-roles A,B` | role-name fragments guaranteed in the composition |
| `role-holder host\|client\|bot` | who holds the forced roles (a comma list gives one holder per forced role, in order, e.g. `force-roles Dryade,Messager` + `role-holder host,bot`; `seat:<id>` = that exact seat, e.g. `seat:1` with client1 connecting first through `connect-delay` on the others): they are SEATED there (dev seam `RoleAttributionState.DevSeatOrder` reorders who receives the drawn roles, the draw is untouched; journal `composition.seat`), then checked; a mismatch (role not drawn) fails fast and `run_scenario` retries the next seed |
| `vote-focus <role text>[,<role text>…]` | every bot votes the holder of that role; a comma list is a priority order (first listed role whose holder is still free: `Mage,Abyss` = the Mage, then Abyss) |
| `max-days N` | stop after day N (fact `stopped-after-day`) |
| `netsim delay,jitter,loss` | Multiplayer Tools Network Simulator on that process (put it in client args) |
| `quit-at <phase text>` | this process leaves when that phase starts (client 1 args) |
| `visual-picker` | bots hover and click the real picker cards (captures every opening) |
| `picker-hover-tour` | with `visual-picker`: before its pick, each role picker hovers its first, middle and last card in turn (fan order), capture `pickerNNN-tourII-role:<name>` each, journal `picker.hover.tour`. With `real-input` the virtual mouse slides to each card's strip at rest (measured on screen before anything rises): the card under it must be that one (maquettes eventail-roles v2, Z1: the places at rest decide), else journal `picker.hover.lost` (index, card hovered instead); without, the picker is told (`CardPickerManager.HoverFanCard`). The risen card's images must stay whole on screen, else journal `picker.hover.offscreen` (index, screen rect) |
| `picker-hover-tour-dwell <seconds>` | with `picker-hover-tour`: hover EVERY card left to right, each this many game seconds (0.25 checks them all within the 12 s of a power, 0.5 at timescale 1 reads on a video), after the fan rested twice as long; captures stay first / middle / last |
| `picker-film <words>` | a choice whose sentence holds these words journals `picker.film` as it opens, so `record picker.film:15` films it from its first step; with `picker-hover-tour` + `-dwell`, the mouse rests on three of the players, then on five roles of the fan |
| `picker-fan-climb` | with `visual-picker` and `real-input`: before its pick, each role picker plays on every card (the outer ones first) what a player does: onto its strip, then up to the middle of the risen card as drawn, which must keep the pointer. Journal `picker.fan.climb` (`strip=`, `kept=`, `after=`, `off=` pixels between the risen card as drawn and where the picker takes it to be, `grow=` its size on screen against its size at rest); captures `pickerNNN-climbII-role:<name>` for the first, middle and last card |
| `picker-back <n>` | with `visual-picker`: the first n picker steps offering the back (maquettes bouton-retour v1) are left with it instead of picked, alternately Backspace and a click on its key hint (with `real-input`; else `CardPickerManager.RequestBack`). Captures `pickerNNN-back-offered` / `-back-after`, journal `picker.back.done` (what was open before and after), `picker.back.none` for a step without a back, `picker.back.miss` when the input did not reach it |
| `picker-back-step2` | with `picker-back`: only a second step (a card pinned on the right) and the step its back reopens are left, so a whole sequence shows: role, then player, then closed |
| `picker-back-portal` | with `picker-back`: only steps opened while the portal is taken down are left (the night powers are picked as usual) |
| `fast-fakes` | fake roles go back to sleep after ~1 s |
| `target-focus client\|host\|bot\|fake\|<role text>` | power targets: pick among the valid candidates matching it when any does |
| `target-focus-power <power text>` | limit `target-focus` to picks made while that power is used |
| `hold-power <power text>:<day>,…` | bots keep a matching power unused before that day (journal `power.hold`), e.g. an Incomplet that reincarnates on day 3 |
| `role-guess "right,wrong"` | a power that names a player then his role (Embrace of Shadows): the next guesses are right / wrong in that order, and it is used again while some are left. Journal `role.guess` |
| `target-map "<power text>=<focus>;…"` | per-power `target-focus` (first matching power wins, before `target-focus`): aims each step of a chain of copies (`incarnation=Imposteur;lange=fake`) |
| `steal <power text,…>` | host: Ugës's Marque d'Hurluberluges steals the eligible powers whose name contains these fragments FIRST (in this order), the rest of its random draw is kept (dev seam `PMarqueHurluberluges.DevStealPreference`; journal `steal.prefer`) |
| `force-fakes <role text,…>` | host: these roles are drawn as factices: swapped with a real draw (same faction first) or replacing a fake (dev seam `RoleAttributionState.DevFakeRoles`; journal `composition.fake <role> via=swap\|replace\|already with=<role>`); checked after the attribution (`roles.fakes`), a miss fails `composition mismatch` (next seed). With `target-focus <role>` + `target-focus-power lange`, Luma picks that absent role and copies it |
| `chat` | every player writes one tokenized line per phase in each private channel it belongs to |
| `chat-words` | every player writes plain sentences, in « Général » too: the chat on the left reads like a real game's on the captures (not for `analyze_chat.py`, which needs `chat`'s tokens) |
| `build-version <v>` | this client sends another build version (client 1 args; builds only) |
| `stall-load <seconds>` | this client's scene loads are held that long after synchronization starts (client 1 args) |
| `expect-clients N` | host: real clients that must join (when some are meant to be refused) |
| `spawn-during-load <seconds>` | host: that long after a joiner starts synchronizing (and while it still is), seat a simulated player (a Character spawned, then its owner / parent / roster entry written) — the late-joiner desync trigger |
| `connect-delay <seconds>` | this client waits that long before its first connect attempt (stagger joins; put it in client args) |
| `relay` | every process: the session goes through Unity Gaming Services as players do: real login screen (anonymous UGS sign-in, one profile per process), the host clicks Host (Relay allocation + UGS lobby, journals `relay.lobby <code>`), the launcher passes the code to the clients (`join-code`), which type it and click Join; the rejoin button reconnects through Relay. Needs internet; creates anonymous UGS players and a short-lived public lobby. Text fields get key events through `TMP_InputField.ProcessEvent` (`input.type mode=events`; TMP reads IMGUI events, not Input System devices) |
| `join-code <code>` | client, set by the launcher in relay runs |
| `steam-list` | Steam build only (`AUTOPLAY_STEAM=1 unityctl.sh build` → `Builds/AutoplaySteam/`), one Steam account per process (second Steam client in a Sandboxie box): the host clicks Host (Steam lobby, journals `relay.lobby <code>`; pair with `clients 1` so it waits), the client opens Rejoindre, waits for that code's row in the main menu's lobby list, clicks it then Connect (journals `steam.list`, `relay.join`, `connected`). Launched by hand, no launcher yet |
| `video` | film this process: the screen at `video-fps` (10) real-time frames, turned into `video.mp4` in its run folder by `Tools~/make_videos.py` (run by `play-build` / `play-net`; needs ffmpeg). `run_scenario.py --video [all\|client1]` or scenario key `"video"` adds it. Windowed players only |
| `net-log` | NGO's own developer log (approvals, disconnect events and which side closed) in this process's player log |
| `rejoin-after <seconds>` | with `quit-at` (client): the client drops instead of leaving (no Leave button, like a crash or a lost connection), goes back to the main menu by the real client path, waits that long, reconnects with its session token and must get its seat back, then plays on. Captures `rejoin-before` / `rejoin-menu` / `rejoin-after` (burst 1/3/6 s) for `analyze_rejoin.py` |
| `rejoin-via menu` | with `rejoin-after`: the rejoin goes through the main menu's "Rejoindre la partie en cours" button, clicked with the virtual pointer (the disconnect notification dismissed first; the UGS login screen lifted, the autoplay never signs in to the cloud); a failed attempt is clicked again, up to 3 times |
| `crash-at <phase text>` | client, player build only: the game process is killed at that phase (journal `crash` first: no Leave, no disconnect message, nothing run on the way out). Captures `rejoin-before`. With scenario `client1Relaunch` the launcher starts the game again |
| `relaunched` | added by the launcher to the relaunched game (scenario `client1Relaunch` args): it keeps the session saved on the PC, rejoins through the menu button, journals `rejoin.relaunch` / `rejoin.seat`, plays its original seat |
| `rejoin-grace <seconds>` | host: a mid-game leaver's seat stays reserved that long instead of `GameValues.REJOIN_GRACE_SECONDS` (120 s), so a run sees the expiry |
| `real-input` | every seat with a screen acts through the real UI: virtual Input System mouse + keyboard (real ones disabled, settings cloned with `IgnoreFocus`); the pointer glides to the target or, cursor locked (seated vote), the camera turns until the target is under the reticle; each click must produce its effect, else `input.miss` + direct fallback. A role-fan card is pointed at through its strip at rest (the fan lifts the card whose place at rest is under the pointer, eventail-roles v2 Z1), checked lifted, then clicked there (`picker.hover … at=rest-strip`; not lifted = `picker.hover.lost … at=rest-strip`, then the generic path). Implies `lobby-ui` and `visual-picker` |
| `lobby-ui` | lobby through the tablet by mouse (UI Toolkit in a RenderTexture): the "Classique" composition, wheel + "Au moins" "›" per `force-roles`, each seat's "Prêt", start by `LobbyState.TryAutoStart` (no `ForceStart`) |
| `real-input-tour` | once per process: tooltip (the richest reachable trigger: a power with keywords first; capture `tour-tooltip` 0.2 s after the bubble opens), pause menu (button, audio slider on the host only: PlayerPrefs are shared by the processes and always put back, the Essais menu (capture `tour-pause-trials`) then Audio again, close; then Escape opens and closes it); the role book: « Livre » of the pause menu opens it, Escape closes it without reopening the menu (`tour.pause-book-open`, `tour.pause-book-escape`); a keyword card of the tooltip whose word the book defines opens it there (`tour.tooltip-book`, free cursor only; the tour prefers such a tooltip), a role's page opened from the tablet's table (`tour.role-page`, `-escape`, `-tab`, as by day under `tour-day-stand`), the chat on the left (Enter, Tab, typing keys, Escape, Enter, a click on a tab), tablet (Tab, arrow, Tab) at night while idle; emote wheel (hold E, mouse, release) at the vote recap, then `tour-emote-view` 0.8 s into the emote + journal `tour.emote-view` (every camera's pose and mask, the own cat's renderers). With `quit-at`, a real-input client leaves through the pause menu's Leave button |
| `tour-dwell <seconds>` | with `real-input-tour`: extra real seconds each tooltip / pause menu / tablet state stays on screen (a video can be read; default 0). The pointer rests on each open bubble meanwhile: journal `tour.tooltip-still ok|miss` says how far it moved by itself (under a pixel), and `object=` how far its object did (0 = nothing was checked). Clients start at 640 x 360: film the host (1280 x 720) for legible UI |
| `tour-tooltip-targets <name,name…>` | with `real-input-tour`: hover these tooltip triggers (GameObject names) in order instead of the richest one, the pointer going straight from one to the next (neighbouring triggers handing the bubble over); capture `tour-tooltip-<name>` each. `Name*` = every trigger of that name with something to say, richest first (`Card(Clone)*`: every marked card) |
| `tour-tooltip-on-turn` | with `real-input-tour`: only the tooltips, 4 s after this process's own seat wakes for its turn, before it plays: before its turn a power has no uses yet, so the objects that move (the corruptors) are not there. Scenario `tooltip-power-still` |
| `tour-day <N>` | with `real-input-tour`: the night tour waits for night N (T9: card marks exist from the second night); 0 = the first night. Named tooltip targets sharing a name (every card is `Card(Clone)`) take the richest one |
| `tour-role-page` | with `real-input-tour`: the night tour does only the tablet's table (a role's page, Escape, Tab, then the book over the tablet: an arrow turns its page and leaves the tablet, `tour.role-page-book`, `-book-escape`), so that it fits in the first night; the whole tour reaches its tablet part by day in a game of bots. The phase is in the detail (`phase=AwakeningState`) |
| `tour-sheet-word` | with `real-input-tour`: the night tour does only the role sheet on the right: its first red word hovered (card), then clicked as long as a hand does, the book must open on it, twice (`tour.sheet-word`). Give the client a role whose text has a word of the vocabulary (`force-roles Orpheline`). Scenario `night-sheet-word` |
| `ink-answer no` | The Messager's call (`AutoplayDriverInkCall`): by default a process whose seat is called picks the old phone up 2.4 to 3.2 s after it starts ringing (a real click with `real-input`); `no` lets it ring until the call is lost (20 s). Journal `ink.shelf out\|in`, `ink.ring on\|off`, `ink.answer ok\|miss\|lost\|let-ring` (a choice open over the board is finished first); with `turn-captures`, `ink-ring-*` and `ink-line-*`. A simulated bot picks up by itself on the server after 2.5 s. Scenarios `ink-voice-night`, `ink-call-missed` |
| `letter-burn <words>` | host only: the first night is held on the host's own turn and one real anonymous message is sent per word through the real panel (`candle`; `front` = as if the candle were not on the table yet, it takes fire by itself; `-asleep` = while another one plays; `hand` = with `real-input`, opened, put away (Escape, key hint), pulled half way then all the way with the virtual mouse, `tour.letter-*`, scenario `letter-writing`). Journal `letter.film` just before each send (the envelope is about to be opened; film it: `record letter.film:10` + `record-fps 60`), `letter.gone ok` or `miss`, `letter.done`. `letter-only`: the run stops there, without a report (films only, never in a scenario). Scenario `letter-burns` |
| `tour-day-stand` | with `real-input`: at the first vote, this process's own seat takes with the reticle what lies on the small table beside its chair (`MessageStationStand`): the letter's bubble, then the rule book and the tablet opened and closed (journal `tour.day-letter\|day-book-open\|day-book-close\|day-tablet-open\|day-tablet-close ok\|miss`, captures `tour-day-*`); with the tablet up, the Mage Occulte at the top of its table opens its page, Escape closes the page alone, Tab the tablet and the page (`tour.day-role-page`, `-escape`, `-tab`). Scenario `stand-props-day` |
| `tour-pause-recap` | with `real-input`: at the first night recap, Escape opens the pause menu while the corruption is counted, the recap's journal arrives under it; F8 opens the report window over both and its Escape closes it alone; the next Escape closes the menu, the journal still there (journal `tour.pause-recap-open\|pause-recap-under\|pause-recap-report\|pause-recap-escape ok\|miss`, captures `tour-pause-recap-*`). Scenario `pause-over-recap` |
| `tour-free-camera` | with `real-input`: in the lobby, on the first night, at the first vote and during the first chaining, the team's free camera by its real shortcut (Ctrl + Shift + F10), flown with the real keys, mouse and wheel, then left with Escape (the shortcut at night): no overlay canvas left in the picture, the player's cat and the game's camera still, Tab and Enter blocked, everything given back (journal `tour.free-camera-<lobby\|night\|day>-on\|flight\|game-still\|zoom\|clean\|keys-blocked\|back ok\|miss`, captures `tour-free-camera-*`). Scenario `free-camera` |
| `tour-mouse-sensitivity` | with `real-input`: at the first vote, from the chair, the view turned by a known move of the mouse, then Escape, Affichage, the paw of « Sensibilité de la souris » dragged low, near the middle (it catches on 1,00) and to the end (4,00), Escape, and the same move again: the view turns four times more. The PC's own choice (PlayerPrefs) is put back (journal `tour.mouse-sensitivity-normal\|display\|rest\|low\|catch\|high\|close\|fast ok\|miss`, captures `tour-mouse-sensitivity-*`). Scenario `mouse-sensitivity` |
| `tour-me-mark` | with `real-input`: « Moi » over the player's own card is watched: on the first night while the pointer goes on the card and off, twice (it must not fade), then at the first vote, from the chair, while the head turns from side to side for 6 s and while the pointer, freed for it, goes on the card and off again (it must not fade), then while key 1 puts the row away and back (journal `tour.me-mark-over\|still\|turning\|day-over\|card-leaves\|card-back ok\|miss`, with the mark's alpha and where the bubble of the card's own marks went, `bubble=none\|clear\|hides`; captures `tour-me-mark-*`). Scenario `me-mark` |
| `tour-image-quality` | with `real-input`: at the first vote, Escape, Affichage, real clicks on « Qualité de l'image » through its four choices, the game captured at each level (`tour-image-quality-<i>-menu` / `-game`); journal `tour.image-quality-<choice>` (word shown, quality level drawn). The PC's own choice is given back |
| `image-quality high\|normal\|light` | draw this process at that level instead of what the graphics card gets |
| `gfx-live <folder>` | host: the first night held, then each `ask.txt` dropped in the folder is played line by line (settings of URP, lights, materials, volumes; captures; frame times) and answered in `done.txt`: compare rendering settings on the same picture without a build. `role <n> <1 or 0>` = the pointer on a print of the roles' board; by day `key 1` / `key 2` (the cards, the roles), `vote <n>` (the player's real vote for card n, 0 = its own), `size 1280 800` (another screen); `set art.<field>=…` then `board` = its pictures and sizes (`RoleBoardArt`) tried live. Tools and examples: `tools/maquettes/reglages-graphiques/banc/` (`play.sh`, `ask.py`, `looks.txt`, `cout.sh`; `play.sh -force-device-index 1` = the PC's integrated graphics) |
| `tour-after-turn` | with `real-input-tour`: the night tour waits until the process's own seat (the host's 0, not a possessed bot) has had its turn that night, then for a moment where no seat it plays is awake (a fake-role layer: force one with `force-fakes`). For what the own power puts on the board (the Robot's hack lasts until the next vote) |
| `menu-ui` | main menu tour, login screen lifted first (first screen captured, Host / Join panels, audio slider, then the options' menus: Vocal, its microphone test started and stopped, « Entrée » to the next microphone of the PC and a test on it, the player's choice put back, Affichage, back to Audio; captures `menu-options-*`, journal `menu.options-*`, `devices=` = microphones FMOD sees); with `real-input`, a refused join checks the disconnect notification is on top and closes on Dismiss |
| `role-book` | main menu role book by real input (UGS login screen lifted first): "Personnages" opens it (cover swing), the dog-eared corner turns two pages, the right arrow key one, three quick presses three more with every sheet landing (`book.turn-spam`), each shown ribbon opens its chapter (Règles, Vocabulaire, the factions), a vocabulary word turns to the vocabulary and « Retour » back (`book.word`, `book.word-back`, `book.word-back-page`), then a turn forward and one back, the close tab closes it. Captures `book-*` after each step |
| `cat-custo` | (host / solo only) main menu cat customization by real input (UGS login screen lifted first): a click on the menu's cat opens the screen, every tab and every vignette is clicked (the cat changes, `cat.<slot>-<n> ok look=…`), the cat is turned (scripted, no virtual drag) then thrown (`cat.throw ok` = it spun then stopped by itself), « Menu » closes it and the menu's cat wears the new look. The saved look is put back at the end. Captures `cat-*` after each step |
| `lobby-cat` | with `lobby-ui`: the lobby tablet's « Mon chat » tab by real clicks on each process: opens it, wears « Petit sourire » and « Sans yeux », shows « Tenue », back to « Rôles ». Journals `lobby.cat open\|mouth\|eyes\|back ok\|miss`, `lobby.cat-look` (own avatar's replicated look), captures `lobby-cat-*`. Combine with `cat-look` (saved looks stay in memory). Not played: dragging the cat (no press-and-hold in the virtual input) |
| `cat-look <f.o.e.m>` | this process's cat (fur.outfit.eyes.mouth ids of the cosmetics catalog), in memory only: processes of one PC share the saved look. Journals `cat.look`. Ex. `3.1.2.2`; `varied` = one preset per process from its scenario label (host, client1, client2…), to see different cats in a `play-net` game |
| `cat-anims` | (host / solo only) the customization screen's cat plays every animation of the artist through the game's Animator: emotes 1-4 (coucou, crying + tears, accusing + frown, fiery pose), chained then an emote tried while chained (struggle), the tablet. `catanim.<state> ok` = the Animator reached it. Captures `catanim-*` |
| `role-card-dwell <seconds>` | with `lobby-ui`: how long the role book, opened by a card of the lobby tablet, stays open before its close button is clicked (default 0.5; longer for a video) |
| `real-input-mask <GameObject name>` | breakage test (needs `real-input`, else the run fails): a transparent click-eating overlay covers that object; its clicks must end in `input.miss … hit=…AutoplayMask` |
| `real-input-control` | diagnostic: virtual devices without disabling the real ones (counts the user's own input events, `realEvents=`) |
| `power-use-probability <0..1>` | chance a bot uses each usable power (0 = every seat sleeps through the sleep button) |
| `vote-probability <0..1>` | chance a bot votes (else it skips; with `real-input` it clicks the board's skip button, "Passer le vote" during the vote) |
| `vote-skip <id,id…>` | these seats always skip the vote (no roll): with `vote-probability 1` + `vote-focus`, a scenario chains its target for sure and still exercises Skip |
| `vote-skip-cast` | a bot that skips the vote (roll failed, `vote-skip`, `vote-probability 0`) casts the Skip vote like the Skip button, instead of abstaining: a vote where everyone skips closes 5 s after the last one instead of waiting out its timer. Off by default (`idle-table` checks the abstention timer) |
| `vote-duration <s>` | host: every vote lasts this many seconds instead of the scene's 300 (journal `vote.duration`). To film the vote candle's whole last minute (T19) with `vote-probability 0` and `timescale 1`; a client's candle melts from its own copy of the duration |
| `linger-end <seconds>` | stay that long on the ending screen instead of ending the run when `GameEndingState` starts: journal `ending.linger`, captures `ending-*` (0.5 s, 2 s, end); each capture exports `boardCards` (owner seat of each card on the board) and `winners` (`team:ids` received by this peer, `GameEndingState.WinningTeams`) for `analyze_ending.py` |
| `host-quit-at <phase text>` | host only (give it in `args`, clients ignore it): the host leaves 1 s after that phase starts, through its pause menu's Leave with `real-input`, else what that button does (`ShutOffGameRpc`, a graceful end for everyone); journal `leave host leaves at …` |
| `host-crash-at <phase text>` | host only, player builds: the host process is killed 1 s after that phase starts (journal `crash host at …`, capture `host-crash`); the launcher gives the clients 20 s to end on their own; check the host with `"alsoAccept": ["Crashed"]` |
| `expect-host-loss` | client: the host is meant to vanish. On losing the session the client stops its bot, journals `host.lost at <phase>`, waits for the main menu, journals `host.lost.menu menu=reached\|missed notification=shown\|hidden text='…'` (the `ClientDisconnectHandler` notification), captures `host-lost`, ends completed with fact `host-lost=<phase>` |
| `replay N` | N more games in the same processes after the first (package `IAutoplayRounds`): at the end of a round the host clicks "Terminer la partie" (real click with `real-input`, else the button's `ShutOffGameRpc`), every process goes back to the main menu, then the host hosts again, the clients rejoin, seats / composition / start run again. Journal `round.end`, `round.shutoff` (`at= via=`), `round.menu`, `round.begin`; captures `final-roundN`. Meant with full games (no `max-days`) and `linger-end` |
| `card-visibility <layouts>` | first vote, on the host or a real client (its own seat and avatar): the card visibility probe (`AutoplayDriverVisibility`). Each card's face, vote button and vote count text are painted flat magenta for one frame; a sample point is visible when magenta reaches its pixel (anything over the card keeps it off; a dark card reads like a bright one). Time frozen meanwhile (vote held open). Layouts `name:key=v,…;…` (`/` also separates): `cur` = the game's own; keys `c` cards per line, `s` scale, `sx` / `sz` column / line spacing, `z0` first line z (+ = towards the characters bar), `x0`, `centre=1`, `preset=<CardGridPreset>` (the game's own placement). The game's layout is restored and the vote goes on. Lifts the phase stall limit to 30 min |
| `card-visibility-views <list>` | views the probe measures (default `top,top-hover,fps,fps-hover`): `top` board top view, `fps` seated first person with the head turned to each card, `fps-rest` head at rest, `powers`; `-hover` = the card hovered first (vote button out, first-person look-at); `fps-reticle` = played like a player with the real reticle and time running (aim at the card, then its vote button, hold 0.6 s: the reticle must hold that button and the card stay hovered, and looking at the card must not hover something behind it) |
| `card-layout <RaisedLeft\|Centred\|CentredTop>` | play that board arrangement (`BoardManager.cardGridPreset`) on every process |
| `seated-view <k=v,…>` | play a seated day view variant on this process (T16), never saved: `h` camera height above the eye, `pitch` rest pitch (+ = down), `clamp` ± pitch bound, `r` other players' seat radius, `scale` other players' seated cat scale, `round=1` round table, `stand=1` standing cards, `standamt` how far they stand (0..1); by day: `dayscale` the others' cat scale, `ringr` circle radius up to 4 players, `ringstep` metres more per extra player, `vis` share of every cat kept in sight, `chainshrink=1` chained cat shrunk at the middle, `fov` the seated view's vertical field, `botseats=1` the simulated players take a seat too and the host draws a still stand-in cat (copied from a real client's, lit) on each at the first vote's POV tour (journal `pov.standins`). Missing keys keep the scene's values; journal `seated.view`. Only real players have a seated cat: judge the cats with `play-net` clients |
| `seated-black <0\|1>` | seated first-person surroundings on this process (T11, `SeatedSurroundings`): `0` keeps the room, `1` pitch black around the table with the plank floor under the day's lamp fading out (the scene's default). Journal `seated.black` |
| `lamp-cost` | the time of a frame of the first vote's seated view, at 1920 x 1080 and not held back by the screen's rate: with the day's lamp (`DayLamp`), its air coarser then gone (its own steps on a slow game), without its dust either, without the lamp, then with all of it again (journal `lamp.cost part= ms= card=`, one capture each `lamp-<part>.jpg`). Measure with one light client (`play-net 1`); for an integrated card, give the build's exe the « power saving » card in Windows |
| `pov-tour` | T11 captures at the first vote, seated view head at rest / turned left / right (yaw clamp) / up / half down (the floor ahead: the day candle, T38), room shown, pitch black without then with the light per cat (`pov-<room\|black-nocatlights\|black>-<rest\|left\|right\|up\|down>.jpg`), each followed by a head sweep left → right → up (`pov-sweep-seconds`, default 6 game s, journal `pov.sweep`): film it with `record "pov\.sweep:10"` (+ `record-width 1280`). Journal `pov.tour`. Cats only sit for real players: run it with `play-net` clients |
| `pov-gaze-host` | with `pov-tour`: every real client holds its head turned toward the host's cat instead of touring (journal `pov.gaze-host`), so the host's captures show who looks at it |
| `pov-necks` | with `pov-tour`: the real clients hold their head up, down, then turned and tipped, and the host films each of their cats' necks close with a camera of its own: `neck-<look>-cat<n>-<side>.jpg` (looks up, down, up-left, down-right, level; sides front, side, back), journal `pov.neck` (look received, how far the head and the neck bone turned), `pov.necks` at the end. Scenario `cat-necks` |
| `pov-fovs <f,f…>` | with `pov-tour`: after the tour, the rest / left / right looks (black) again at each vertical field, with the day's rest pitch for it (`pov-fov<f>-<look>.jpg`, journal `pov.fov`) |
| `turn-captures` | T21 night parchment (`NightTurnBanner`): clean captures of this process's own seat (not the possessed bot) when it wakes (`turn-mine-d<day>-0` unrolled, `-1` whole, `-burn` burning, `-lit` the table once it is gone; the bot waits meanwhile, the host shows its own seat), when it falls asleep (`turn-sleep-d<day>-0` / `-burn`, also at the night's end), and once a night while another layer plays (`turn-other-d<day>-before` / `-after`). Journal `turn.capture` with `banner=<text shown>` (`none` = no parchment). Clients grow their window to 1600 x 900 for full-size captures. Scenario `turn-captures` |
| `voice-probe host|client|both[-steam]` | (`both`: host and client both talk, each into its own capture)  T22 voice + talking mouth (`CatTalk`) without a microphone (`-steam`: keep the real Steam Voice and only force push to talk, for a two-account run; the boxed Steam records nothing, see `tools/voice/README.md`):\|client` | T22 voice + talking mouth (`CatTalk`) without a microphone: every process swaps Steam Voice for a synthetic codec (`SyntheticVoiceCodec`, 60 ms of a voiced vowel per 4-byte packet), so the real path runs (push to talk forced by `VoiceChatManager.ForceTalk`, server routing, unreliable RPC, decode, `VoiceLeveler`, FMOD playback, mouth). The named side talks in the lobby, every day phase and at night (2 s on, 1 s off; at night the game lets only a private channel speak). At night the host journals `voice.mic.card seat= n=` when a card shows its microphone (mockups logo-micro N1) and captures `voice-night-card-<n>` (six at most). Every process journals `voice.probe seat= level= open= shown= cat= visible=` every 0.25 s while a cat talks (its own included), one capture per day `voice-d<day>`, and up to 12 off-screen close-ups of the talking face `voice-close-<n>-<state>-seat<s>-open<x>.jpg` (only when the cat is on screen, except 4 in the lobby). Scenario `voice-mouth` |
| `voice-wav <file.wav>` | With `voice-probe`: the talker speaks this recorded voice instead of the synthetic vowel, through the game's own microphone chain (`WavVoiceCodec` feeds the real `OpusMicCodec`: cleaning, limiter, Opus), and every listener decodes it with the real decoder at Steam's rate (48 kHz). A relative path is looked up from the project's root (`tools/autoplay/voices/phrase.wav`: a French synthetic voice, 9 s). The talker then holds the key without a break (journal `voice.probe.codec hold=True`), so any silence in the middle of a sentence is a cut made by the game. Scenarios `voice-sound`, `voice-sound-lag` |
| `voice-mic <FMOD device name>` | With `voice-probe`: the talker opens this microphone with the game's real capture (`OpusMicCodec`: FMOD recording, cleaning, Opus) instead of a file. With a voice played into a virtual microphone (`pwsh -File tools/voice/speak.ps1 -Seconds 200 -Volume 5` speaks into « Microphone (Steam Streaming Microphone) », silent on the PC) the whole chain of a real player runs, microphone included; the capture logs `voice.input.open`. The talker then ignores `voice-record` (FMOD only sees the microphones with its real output; `voice.input.none` otherwise) |
| `voice-keys` | With `voice-wav` or `voice-mic`: the talker presses the key 2 s and lets go 1 s instead of holding it, so each sentence has a start and an end (the microphone kept open between them, the slope and the closing frame of `OpusMicCodec`). `heard.py` without `--source` then (the sentence is cut by the key, not by the game) |
| `voice-options` | With `voice-probe`: the talker, once in the lobby and before it talks, opens the pause menu, clicks « Vocal » in its options and closes the pause menu (journal `voice.options step=… testRunning=`), as a player checking his microphone does. The Vocal menu listens to the PC's microphone: needs a process that sees one (`voice-mic`; with `voice-wav` the players see none, `voice.input.none`, and nothing is reproduced). Scenario `voice-after-options` |
| `voice-record` | With `voice-probe`: the process sends its FMOD mixer to FMOD's wav writer (`fmodoutput.wav` in its run folder, journal `voice.record result=`) instead of the speakers: the file is what this player hears, and the PC stays silent. Judged by `tools/voice/heard.py <run> --source <the voice sent>` (voice or noise, and every cut: hole, piece missing, piece played twice). Scenarios `voice-sound`, `voice-sound-lag` |
| `record-sound` | The process sends its FMOD mixer to `fmodoutput.wav` in its run folder for the whole game (journal `voice.record result=OK clock=`): what this player hears, and the PC stays silent. Real time: never with `record` (it advances picture by picture). Journal `power.sound <sound> volume= act= in-use= game= clock=`, always on: when the game starts each sound of a power object (`clock` = samples of the mixer, minus the `clock` of `voice.record` = the place in the file; for a film, `game` puts the sound track back), `phone.sound` the same for the Messager's phone. The window grows to 1280 x 720 and the error console stays shut: with `video` on the same process, a film with the game's own sound. Scenario `power-acts-sounds` |
| `lobby-hold S` | Host: stay S real seconds in the lobby, every player seated, before starting (journal `lobby.hold`). Used by `voice-mouth` (the playtest of 2026-11-20 only spoke in the lobby) |

## Journal events (`events.ndjson`, counters in `report.json`)

| Area | Kinds |
|---|---|
| Watchdog | `watchdog.slow` (1× budget, idle), `watchdog.stall` (2×), `watchdog.extend` / `watchdog.dump` (operator), `watchdog.error`; then `run.fail watchdog: <step> stalled …` (F×) — each with `waiting=<what the game waits on>` |
| Rounds | `round.end`, `round.shutoff`, `round.menu`, `round.begin`, `ending.linger` |
| Host loss | `host.lost`, `host.lost.menu`, host `leave` / `crash` |
| Run | `run.begin`, `session.ready` (Host step done: the net launcher starts clients after the host's), `run.fail`, `port`, `autoplay.begin`, `teardown.error` |
| Network | `connected` (with `load=` after a held load), `connect.retry`, `clients.joined`, `net.rtt`, `netsim`, `leave`, host `seat.grace`, `seat.reserved` (`<id> phase=`), `seat.released` (`<id> chained= left=`), host `relay.lobby`, `chat.grant` / `chat.revoke` (`<chatId> <seat>`), client `relay.join`, `login.ok`, `input.type` (`mode=keyboard|events|set`), `rejoin.drop`, `rejoin.menu`, `rejoin.reconnect` (`token present|missing`), `rejoin.click` / `rejoin.retry` (menu button), `rejoin.refused` (`reason= button=shown|hidden`: the host refused the rejoin, the run ends completed with `rejected=`), `crash` (`seat … token present`), `rejoin.relaunch`, `login.skip`, `rejoin.seat` (`seat <id> connection <id>`), `state.hash` (FNV of roles + flags + public-state component hashes, once per settled phase) |
| Join | `join.version`, `join.stall`, `join.synchronizing`, `join.stall.released`, `join.delay`, `connect.rejected` (`reason= \| after-sync=`), host `lobby.wait-loaders`, `lobby.loaders-done`, `join.spawn-during-load` |
| Chat | `chat.sent` (`chat= from= token= phase=`), `chat.recv` (every process, always: `chat= from= token= text=`), host `chat.members` |
| Composition | `composition`, `composition.force`, `composition.fake`, `steal.prefer`, `roles.assigned`, `roles.fakes`, `possess` |
| Phases | `state.enter` (every phase change), `awake`, `sleep`, `awake.layer`, `awake.layer.end`, `fake.sleep` |
| Powers | `power.start`, `power.end`, `power.skip`, `power.timeout`, `power.error`, `power.verdict`; copies (`AutoplayDriverCopies`, every process): `power.copies <phase> \| seat:[name{flags u=N},…] …` once per settled phase (flags `S` one-shot stolen copy / `P` permanent copy, `M` tied to a Marque then `L` locked / `U` usable), `power.copyuse <seat> <power> day=N <flags>` when a bot starts a copy |
| Selection | `select.character`, `select.role`, `select.error`, `picker.open`, `picker.hover`, `picker.click`, `picker.closed` |
| Vote / portal | `vote`, `vote.skip`, `vote.skip.click`, `portal.click` (`via=click\|direct` in real-input mode), `portal.title` (every process, 4.5 s into the step: the title on its screen, capture `portal-title`) |
| Real input | `input.install`, `input.uninstall` (devices disabled, `realEvents=` meaningful with `real-input-control` only), `input.click` (`<action> target= pos= hit= mode=pointer\|reticle\|key`), `input.miss` (same + `reason=`: target `not-found`, `inactive`, `zero-size`, `disabled`, `no-canvas`, `no-camera`, `behind-camera`, `off-screen`, `occluded` (with `uitk=` when a UI Toolkit panel took the click), `no-effect`, `lock-changed`; reticle `screen-fixed`, `look-clamped`, `out-of-reach`, `no-raycast-target`; UI Toolkit `hidden`, `not-laid-out`, `app-closed`, `picked-other`, `no-render-texture`, `no-convergence`, `degenerate`; lobby `not-open`, `scroll-stuck`), `input.skip` (effect already there: no click), `input.look` (a target out of view brought into view by turning the head), `input.view` / `input.view-try` (vote target reached by switching view with the arrow keys: `key=… <from>-><to>`, each failed try with what the locator saw), `input.reaim` (reticle target moved off before the click: aimed again once), `input.error` (exception in an input flow, then direct path), `input.scroll`, `input.mask`, `power.direct`, `vote.late`, `sleep … via=`, `picker.click … via=click\|direct\|none`, `vote … via=click\|click-late` |
| Lobby / tour / menu | `lobby.preset`, `lobby.force`, `lobby.ready` (`via=click\|already\|direct`), `lobby.role-card` (`open\|close ok\|miss`), `lobby.autostart`, `lobby.status`, `composition … via=`, `tour.<step>` (`ok\|miss`, `tour.aborted` when a seat wakes), `menu.<step>`, `book.<step>` (`open`, `turn-corner-N`, `turn-key`, `ribbon-N`, `turn-more`, `turn-back`, `close`, `menu-hidden`, `menu-back`; `ok\|miss page=<right folio>`), `menu.notification-top`, `menu.notification-dismiss`, `leave … via=` |
| Knowledge | `knowledge` (`viewer>target role= corrupt= force= hacked=` levels, on every change) |
| Card visibility | `vis.start`, `vis.card` (`layout= view= card= owner= at=x,z face= button= text=` percent visible, `(offN)` off screen, `hidden-by=[…]` best guess of the cover: `ui:<name>`, `card`, `3d:<renderer>`, `unknown`; `look=yaw,pitch` in `fps`), `vis.view` (`min-face= min-button= min-text=`, `-fx` variants = other cards' markers such as the Technomancien's beacon made see-through, `min-click=` a click on the vote button reaches it, `min-reach=` pointing at the face hovers the card and not a canvas behind it, `min-reticle=` in `fps-reticle`, `worst=`), `vis.done`, `vis.error`; the view as the player sees it before marks `vis-<layout>-<view>-clean.jpg` (unhovered views); annotated captures `vis-<layout>-<view>.jpg` (green / cyan visible, red hidden, magenta off screen) and `vis-<layout>-fps*-cNN.jpg` per imperfect card; `card.layout` |
| Captures | `capture`, `capture.state`, `capture.error`, `capture.state.error`, `record`, `record.start`, `record.skip`, `record.tracks.error` |

## Watchdog: nothing hangs silently

Package `AutoplayWatchdog` (every game, every mode). Each step (`boot`, `host`, `setup`, `start`) and each phase has a
budget in real seconds: the game's `IAutoplayWatchdogSource.BudgetFor` (here: the vote and night timers at the current
time scale + a network margin, the host's set-up grows with the clients), else the package defaults, overridable with
`-autoplay-budget`. A step is SUSPECT once over budget AND idle (no game event in the journal for `stall-idle` s: a long
but busy phase is not a stall). Escalation: `watchdog.slow` (1×) → `watchdog.stall` (2×) → the run fails with a report
(`stall-factor`×, 3), each alert with `DescribeWait()` (who is awake, which power is open, vote timer, clients…) and a
capture. The runner runs every step as its own coroutine, so a failed run stops waiting at once.

- Operator control: write `watchdog-control.txt` in the process folder: `extend <s>` (legit wait), `abort [reason]` (stuck:
  fail now, report written), `dump` (alert + capture now). `watchdog.json` there = heartbeat every 2 s.
- Launchers relay every `watchdog.*` / `run.fail` line, as it happens, to `<run>/alerts.log` and `AutoplayRuns/alerts.log`
  (with the folder to write the control file into). `launch-net.ps1`: a client that dies on its own (non-zero exit, not a
  `crash-at`) → `DIED`, run aborted 5 s later (exit 125). First come first served on the machine
  (`Tools~/launcher-queue.ps1`): the second launcher in line plays beside the first when it comes from another worktree
  and the free memory covers both runs plus 3 GB (1.4 GB per game process); two recorded runs never play together (each
  films half as fast), a run without a recording may pass the recorded ones that wait; otherwise it waits (`BUSY
  (<reason>…)`, 60 min max). Each start is a line of `%LOCALAPPDATA%/com.unpseudo.autoplay/queue.jsonl` (wait,
  reasons, free memory, runs beside): read it before changing the rule. When nothing has played for 15 s, waiters go one by one anyway (`queue: nothing played…`):
  covers launchers of another checkout still on the old rule.
- During any long run or campaign, watch `AutoplayRuns/alerts.log` (Monitor) and decide on each alert: extend or abort.
- Breakage tests: `watchdog-stall`, `watchdog-died` (`Tools~/check_alerts.py <run> <regex>…` checks the relay).

## Captured moments and exported state

- Automatic: every phase change, every power verdict (burst 0.15 / 0.5 / 1.2 s), every picker opening in
  `visual-picker` mode (burst 0 / 0.1 / 0.25 / 0.5 / 1 s + hover).
- Each capture writes `NNN-label.json` (time, phase, probes, game state under `"game"`: characters, flags, roles,
  powers, picker state, `frostAlpha`, pickable cards, knowledge) and `NNN-label.jpg` (JPEG q85; not in batchmode / `no-png`).
- Recordings: `rec-NNN-label/` with `f###.png`, `tracks.csv`, `manifest.json`. Tracks: `stateIndex`, `frost`,
  `lifted`, `card0..9` transforms (`.x .y .z` …).
- A player's-eye capture belongs on a **client**: the host's screen follows the bot it possessed last (its seat, its
  cards, everything that bot knows), and `GetLocalCharacter` follows it too; find the process's own seat by
  `ownerClientId == LocalClientId`. Clients start at 640 x 360: a lever that captures for a human grows the window
  (`Screen.SetResolution`, as `turn-captures` does).
- `The message header is corrupted and for security reasons connection will be terminated` (after `DisconnectMsg.Process`)
  on every process at the same instant is the dev player's connection to an editor / profiler, not the game's network:
  rerun before suspecting a change (seen 2026-10-16, then often in December 2026 while a headless editor of the same checkout was open: `noErrors` of `real-input-tour`, `marks-tooltip`, `heal-public-elu-marks` ignore it).

## Scenario checks (`run_scenario.py`)

`outcome` · `event` (kind / detail regex / min / max; `process` any|host|clients = total, all|every-client = each) ·
`noErrors` (ignore regexes) · `fact` · `roster` · `desync` (net) · `state` (path in capture JSON, op, quantifier) ·
`leaverChained` (net) · `analyzer` (external command, exit 0 = pass) · `animation` (start / end / reach / change /
monotonic, `onlyIf`, `window`). Any check takes `"severity": "warn"`. Full syntax: docstring of the
package's `Tools~/run_scenario.py`. In an `analyzer` command, `{run}` = the run folder, `{tools}` = the package's `Tools~`.

Scenario keys: `name`, `goal`, `mode` (build|net), `clients`, `seed`, `seedRetries`, `timescale`, `timeout`,
`visualPicker`, `args`, `clientArgs`, `client1Args`, `client1Relaunch` (`{"after": s, "args": [...]}`: the launcher
relaunches client1 once if its game crashes or dies first), `video` (`true` / `"client1"`), `expect`. `outcome` takes `"alsoAccept": ["Crashed"]` (a process killed by
`crash-at` writes no report; its journal ends with `crash`).

## Scenarios (regression set, `tools/autoplay/scenarios/`)

| Scenario | Proves |
|---|---|
| `mage-portal-client` | a Mage on a real client takes down the portal |
| `portal-title-standin` | no Va'ahl in the game: Abyss, last Anomaly chained, takes the portal down and every screen names Abyss (`portal.title`), client 1 in English |
| `picker-visual` | every picker opening: dark veil + lifted valid cards (analyzer) |
| `picker-animation` | picker opening animation, frame by frame |
| `role-fan-portal` | the role picker's fan: every role on screen at rest; the virtual mouse sliding along the fan hovers each card in turn (`picker-hover-tour` + `-dwell 0.25`, no `picker.hover.lost`) and the risen card stays on screen (no `picker.hover.offscreen`); real clicks reach the cards, the portal hides the roles already found, the target pinned, its back up while its role is hidden (`picker.open … pinned=back`) |
| `role-fan-climb` | the role picker's fan, first night only (about 2 min): the mouse going from a card's strip up onto the risen card keeps that card (`picker-fan-climb`: no `kept=false`), and the picker knows where the risen card is drawn (`off=` under 10 px), and it shows at the voted size (`grow=` about 1.22) |
| `picker-back-abyss` | the back of a player then role choice (maquettes bouton-retour v1 A1 + B1): host Abyss; from the role step the back reopens the player choice, from the player step it closes the power unused; Backspace and the key hint both reach it (no `picker.back.miss`); the player chosen is pinned on the right, back up and lit like the fan (`picker.open … pinned=back`) |
| `picker-look` | film (15 s) of a player then role choice as a player sees it: room darkened, cards lit, warm edge on the one aimed at, the chosen role laid on the player's card (GameLog `picker.chosen laid=on-player`) (maquettes ecrans-choix v3, P0) |
| `picker-back-portal` | the portal back (maquettes bouton-retour v1 B1): host Mage; the back of the role guess reopens the player choice (GameLog `portal.back`), the portal still ends |
| `turn-captures` | T21 night parchment on real clients: "Vous vous éveillez" when the seat wakes (then burnt), "Vous vous rendormez" when it falls asleep, nothing while another layer plays (`turn.capture … banner=`) |
| `ink-voice-night` | The Messager's call by real clicks: his phone comes out at nightfall, he calls the real client, who picks up; from then on only, each hears the other until the morning (microphone on the cards of both screens), the cord on both tables. Look at `ink-ring-*` / `ink-line-*` |
| `ink-call-missed` | The same, the player called lets it ring: lost after 20 s, no channel (so no voice), « … n'a pas répondu. » for the Messager |
| `voice-mic-night` | logo-micro N1: host and client are the two anomalies, the client talks at night: the microphone shows after his pseudo on his card (`voice.mic.card`, capture `voice-night-card-1`) |
| `voice-sound` | What a voice **sounds** like for whoever hears it: a client speaks a recorded voice (`voice-wav`), the host records its mixer (`voice-record`), `tools/voice/heard.py` fails when what was played is noise instead of that voice. Found the « ça sature » of the playtests of 2026-11-14 → 2026-12-15: every voice was written one byte off in the playback ring (white noise), then the « ça coupe » of 2026-12-15 (the lead of the playback ran dry on a frozen frame). `heard.py` also fails on a single cut of 12 ms. **Replay it after any change to the voice** |
| `voice-after-options` | Playtest 2026-12-19 (« the microphone test works, but in game nobody hears anyone »): the talking client looks at the Vocal menu of the pause menu, closes it, then talks into the virtual microphone (`voice-options` + `voice-mic`, `tools/voice/speak.ps1 -Seconds 300 -Volume 5` meanwhile). Before the fix the hidden pause menu kept the microphone for its own monitor: 0.0 s of sound at the host. Poyo's PC only |
| `voice-two-ways` | Two builds that talk to each other (`voice-probe both`): host and client each look at Vocal, run « Tester le micro » 2 s, close the pause menu, then both talk into the virtual microphone; each sees the other's cat talk (`voice.probe`) and logs `voice.decode.ok` + `voice.level` for the other speaker. No wav (both keep FMOD's real output): read `voice.level roughness` (≈ 0.01 = a voice) and `voice.cut` in the GameLog. Poyo's PC only |
| `voice-sound-lag` | `voice-sound` with the talking client behind 80 ms of latency, 30 ms of jitter and 2 % of lost packets: still a voice, at most a few short cuts (the lead grows after the first ones, lost packets are filled by Opus) |
| `voice-sound-mic` | A real player's whole chain with the key pressed and let go (`voice-mic` on the virtual « Steam Streaming Microphone » + `voice-keys`), a voice played into it by `tools/voice/speak.ps1`: one `voice.input.open` for the whole game, a voice at the host, no `voice.cut`. Poyo's PC only (that virtual microphone) |
| `voice-mouth` | T22: a real client talks (synthetic voice through the real path): on the host its cat opens the black mouth (close-ups of the face), and on the client its own cat does too (fix of 2026-11-21: one's own mouth never moved) |
| `watchdog-stall` | breakage test: an idle vote over a 10 s budget gives slow → stall → `run.fail watchdog:` with a report, relayed to alerts.log |
| `watchdog-died` | breakage test: a client dying outside `crash-at` is reported `DIED` and the run aborted within seconds |
| `client-leaves-at-vote` | a client leaving at the vote gets a reserved seat, chained when the (10 s) grace expires; the game goes on |
| `relay-game` | a game over Unity Relay set up through the real menus (login, Host, Join by code), played to the day limit; no desync |
| `relay-crash-relaunch` | the crash + relaunch rejoin over Relay: the relaunched game signs in again, clicks the rejoin button, reconnects through Relay |
| `relay-crash-relaunch-late` | the same crash + relaunch at day 3's awakening recap at real speed (no fast fakes), long past `RejoinSessionStore.FreshSeconds` after the client was seated: only the keep-alive refreshed while connected keeps the session open, so the button must still show and the rejoin succeed (check crash time minus `connected` > FreshSeconds in the journal) |
| `client-crash-relaunch` | a client's game is killed at the first awakening recap, the launcher relaunches it 3 s later; it finds its session, clicks the menu's rejoin button and takes its seat back (reserved, or taken over from the dead connection when the host has not noticed yet); `analyze_rejoin.py` pairs the crashed and the relaunched process |
| `client-rejoin` | a client drops at the first awakening recap, clicks the menu's rejoin button 8 s later: same seat, role, powers, chat channels, icons and knowledge (`analyze_rejoin.py`), no longer reserved nor left, votes again; no desync |
| `client-disconnect-reserved` | a client leaving at night: seat reserved (skipped, no vote), chained only when the 30 s grace expires; no hang, no desync |
| `lag-150ms` | a full game under 150 ms simulated latency |
| `heavy-loss` | a full game with 3 chatting clients under 250 ms latency, 80 ms jitter and 5 % loss; no desync |
| `net-sync-7clients-chat` | a full table of real players (host + 7 clients, no bot) chatting in private channels: zero desync on 8 processes, private lines delivered, no leak |
| `rejoin-at-vote` | a client drops in the middle of the day-1 vote and rejoins: the vote resolves, seat intact, votes again |
| `rejoin-at-night` | a client drops during a night (powers in use) and rejoins: no hang, seat intact (a use spent just before the drop is accounted for), every power list complete on the rejoined peer (`[DESYNC] component=Powers` before the `CharacterManager` re-scan fix) |
| `rejoin-under-lag` | the menu rejoin with 150 ms latency, 40 ms jitter, 2 % loss on every client |
| `mass-rejoin` | every real client drops at once and rejoins: three seats reserved and claimed concurrently, all intact |
| `rejoin-after-expiry` | a rejoin after the grace delay is refused with the game-in-progress wording, the saved session is dropped (button hidden), the game goes on |
| `net-sync-3clients` | zero desync on every public-state component |
| `full-game-victory` | a whole net game to its victory (no day limit), 3 chatting clients: every process reaches `GameEndingState`, no desync, no error |
| `full-game-ending` | the same, then 10 s on the ending screen: same winners on every process, board = the winners' cards, winners match their faction (`analyze_ending.py`) |
| `mage-first-portal-waits` | Mage (real client) chained first while Abyss (bot) is free: the portal step is skipped (`portal.decision reason=anomalies-free`), then plays exactly once when Abyss is chained (`vote-focus Mage,Abyss`) |
| `last-anomaly-leaves` | the other anomaly chained at the first vote, then the real client holding the last anomaly leaves and never comes back: grace expiry chains it, the leave victory re-check ends the game (chosen win) and the game STAYS on its ending screen (it wrapped back to the lobby before the 2026-10-06 fix) |
| `rejoin-while-chained` | a player chained on day 1 drops and rejoins through the menu: seat reserved like anyone's, taken back still chained, counted again at the table (decision 2026-10-07, D1) |
| `rejoin-at-chaining` | a client drops as the first chaining starts and rejoins 3 s later through the menu: seat intact, no error, no desync |
| `idle-table` | nobody acts (no power, every vote skipped) for 4 days: every phase ends on its own timer, no watchdog alert, no error |
| `full-table-lag-victory` | host + 7 real clients under 100 ms / 30 ms / 1 % loss, chatting, play a whole game and its ending screen: same winners everywhere, no desync on 8 processes |
| `real-input-full-game` | a whole game to its victory by real input (3 clients), then the ending screen; client misses reported as warnings |
| `last-anomaly-leaves-recap` | the N2 race forced: the last anomaly's grace expires DURING the day-2 vote recap; the recap's async flow must not advance the loop (host log "not advancing"), the game stays on its ending screen |
| `host-leaves-mid-game` | the host leaves by its Leave button during day 2's vote: every client back to the main menu without the "host lost" notification, no error |
| `host-crash-mid-game` | the host process is killed at day 2's awakening: every client shows "Connexion à l'hôte perdue" over the main menu, no error while the session dies under the night's flows |
| `late-join-refused` | a newcomer connecting 45 s late, game in progress, is refused "La partie a déjà commencé." (`connect.rejected`, `rejected=` fact); the game goes on |
| `replay-net` | two games in a row in the same processes ("Terminer la partie" → main menu → host again → clients rejoin): the second game starts, plays to its end, no stale state (errors, desync) |
| `client-owner-local-powers` | client-held Repenti / Orpheline reveals reach the owning client |
| `orpheline-contact-chosen` | Lack of Affection on a chosen real client: contact line + the Orpheline's role revealed to the target |
| `orpheline-contact-anomaly` | Lack of Affection on an anomaly real client: contact line, no reveal |
| `chat-private` | private channels (ink, anomaly): every line reaches every real member, never a real non-member |
| `join-version-mismatch` | a client with another build version is refused with the version wording (join error report) |
| `join-stuck-load-kick` | a joiner whose load never ends is kicked by the host at the 90 s cap; the lobby then starts without it |
| `join-slow-load-honest` | a load held 30 s is not kicked: the client joins and plays |
| `join-spawn-during-load` | a player seated while a joiner's load outlasts NGO's SpawnTimeout: every client still sees every owner and the full roster (late-joiner Characters desync, 2026-10-05) |
| `real-input-actions` | every power, card pick, vote (reticle), sleep and the Mage's portal card is a real click with its effect, host + 3 real clients, real devices disabled; vote skip through the board's skip button ("Passer le vote") must be a real click; only one exempted, warned design finding: role-picker cards off screen |
| `real-input-mask` | breakage test: a covered sleep button fails as `input.miss hit=…AutoplayMask` |
| `chat-hud` | the written chat on the left: Enter, Tab, Escape, a click on a tab, typing keys kept away from the game, by real input on every screen; captures at rest, writing, by day |
| `real-input-tour` | tooltip, pause menu + audio slider + Escape, chat on the left (`tour.chat-*`), tablet, emote wheel by real input on every screen; a client leaves through the pause menu and is chained |
| `power-acts-sounds` | the Occult Mage hears his objects: wings only while the power is in use, crunch, bump, embers, each at its moment; the host's mixer is recorded |
| `role-page-tablet` | a character of the bar at night, then a role's name at the top of the tablet's table, during the night and by day, open the role book on that role's page: real clicks on a real client, Escape then Tab; arrows turn the book's pages only, the time left stands above it |
| `emote-day-2p` | 2 real players by day (the report's day circle): an emote's orbit view shows the player's own cat from the front (`tour-emote-view`), not the inside of its head |
| `chained-card` | a real client is voted and chained: its votes grow under its card, the card turns over in front of the cat without cutting into it, the 3D chains wind round it and stay (day's row, table at night), the chat line, the chained player's parchment (client1's film). Logs: `vote.verdict`, `chain.prepared`, `chain.reveal.card-chained`, `chain.chat.line` |
| `night-falls` | the day ends straight into the dark: every picture around the start of the night is recorded, on the host and on a real client, and `analyze_night_falls.py` fails on any lit one between the day's last picture and the black |
| `cat-necks` | 4 real players by day (« y'a un trou dans le corps des chats »): the clients hold their head up, down, turned; the host films their necks close (`neck-*.jpg`): a furry neck lit like the cat, the arms there, the neck bone at half the head's turn |
| `tooltip-keyword` | a real client holds the Mage Occulte: resting the virtual mouse on Corruption Ciblée opens the parchment bubble with its keyword card (Concentration) beside it, then it closes; client filmed at 30 fps (640 x 360: `make_videos.py` keeps the first frame's size) |
| `tooltip-counters` | the two top-right HUD counters (CorruptionInfo, RobotInfo) open their bubble on their left, the pointer going straight from one to the other; host filmed at 30 fps |
| `key-hints-tour` | filmed real client: each key the corner hints show (Tab, arrow, Escape, T) does what its drawing says; the video shows the hints change (tablet open / closed, pause menu, seated vote) |
| `real-input-lobby` | lobby by mouse on the tablet: "Classique" composition, role card overlay (screen-space UI Toolkit) opened and closed, wheel + "Au moins" "›", every "Prêt", start by `TryAutoStart` |
| `real-input-menu` | first screen captured; a refused join's notification is above the login screen and closes on Dismiss |
| `copies-uges-client` | Ugës on a real client steals Soin Baveux first: no copy the night of the theft, one per night from night 2, spent copies gone everywhere, peers agree (`analyze_copies.py`) |
| `copies-uges-real-input` | the same through the real UI on the client (virtual mouse): Ugës clicks one copy per night in his power bar, every click lands (`input.click … hit=…BasePower`), no direct fallback |
| `host-leaves-relay` | over Unity Relay (real UGS lobby) the host leaves during day 1's vote: it deletes the cloud lobby while each client leaves it; no client shows "Impossible de quitter le lobby" nor keeps polling the deleted lobby (FAIL before L2, 2026-10-08) |
| `real-input-big-table` | `real-input-actions` at 14 seats (2 real clients): the shrunk two-line card grid (V1) and the vote panels between lines (V3) still take every real click |

Other tools: `campaign.sh` (all scenarios + random seeds → `summary.md`), `sweep_powers.py` (one forced-role run per
role → `coverage.md`), `sweep_chain_roles.py` (each role held by a real client and chained at the first vote, the game
goes on → `coverage.md`), `sweep_phases.py <template>` (one scenario template replayed at every phase of the day,
`{phase}` substituted → `coverage.md`; templates in `scenarios/templates/`: `phase-leave`, `phase-rejoin`,
`phase-host-crash`, `phase-host-leave`; not picked by `campaign.sh`), `analyze_ending.py` (ending screen: winners / board per process), `analyze_picker.py`, `analyze_chat.py` (private chat delivery / leaks), `analyze_rejoin.py` (what a rejoined player sees, before the drop vs after the rejoin), `analyze_fake_hint.py` (the anomalies know the same fake roles, nobody else), `analyze_duplicate_votes.py` (one click = one vote: no refused duplicate in the logs), `analyze_contact.py`
(Lack of Affection per target faction), `analyze_copies.py` (copied powers: no Marque copy used locked or the night of the theft, one per night, unlocked each new night, no spent husk, host = clients, every use resolved; `--expect-use` / `--expect-copy` = the forced situation happened), `sweep_copies.py` (every copy path forced on real clients: Ugës steals each chosen active power, Luma copies each factice chosen role, l'Incomplet into Ugës / Luma, Ugës on the host, a factice Ugës's layer length, Ugës's client rejoining → `coverage.md`), `sweep_table_sizes.py` (one whole host + bots game per seat count, 5..14, the designer's classic preset each → `table-sizes-<stamp>.md`), `sweep_card_visibility.py` (the card visibility probe at every table size 5..14, `--layouts` / `--layouts-by-size` to compare arrangements, default `cur` = regression → `card-visibility-<stamp>.md`), `sweep_seated_view.py` (seated view variants through `seated-view`, the probe at the first vote, `--clients N` = `play-net` so the cats sit at the table → `seated-view-<stamp>/` clean captures + `summary.md`), `analyze_card_visibility.py` (per layout × view: least visible face / vote button / vote count text, PASS = all ≥ 99.5 %; the button is judged hovered only, it is tucked under the card otherwise), `sweep_random_net.py` (whole network games cycling 5..14 seats, every other one over Relay, chat on → `random-net-<stamp>.md` + an issue harvest), `compare_runs.py`, `contact_sheet.py`. Shared run loading for analyzers:
`autoplay_runs.py`.

## Not covered yet → playtest, or extend

| Gap | Why autoplay misses it | Extension |
|---|---|---|
| Typing the characters of a chat sentence | `TMP_InputField` reads keystrokes from IMGUI events: virtual Input System keys do not reach it. Since the chat left the tablet (`ChatHud`), Enter, Tab and Escape are real keys (`tour.chat-*`), the sentence itself is set | IMGUI `Event` injection |
| Nested tooltip links | `TooltipWindow.cs:35` hit-tests `<link>` with legacy `Input.mousePosition` (the real OS cursor) | read the pointer from the Input System |
| Notes ribbon | `NoteRibbon` and its prefab are placed in no scene: nothing to click | place it, then add a tour step |
| Main menu panels (Host / Join, audio) | the login screen (`LoginCanvas`, order 1000) covers the menu while autoplay does not log in; UGS (Authentication, Lobby, Relay) and Steam are out of scope (`real-input-menu` warns) | a login-free dev path, or an authenticated run |
| F1-F4 dev keys, `DevIdentityController` | dev tools, not player paths | none planned |
| Pause by keyboard | Escape is never wired (`InputManager.OnEscapePressed`): only the HUD pause button exists (the tour clicks it) | design decision |

Add a row whenever a goal turns out not to be covered, with the extension that would cover it.

## Extending in this game

Generic method, rules and definition of done: the package's `EXTENDING.md` (generic changes go to the package
repository, see § The package lives in its own repository). Game specifics:

- Levers and process roles: `CdpAutoplayGame` (`AutoplayOptions` carries them to the driver). Bot actions and game
  events: `AutoplayDriver`. Target / card choices: `AutoplaySelectionAutopilot` (plugged into
  `SelectionFlowService.Autopilot`). Composition: `AutoplayComposition`.
- Simulated bots (id >= 100) live on the host: server-side calls on their behalf are legit; RPC targets go through
  `GetSafeRpcTarget`, ownership checks through `IsLocalOrSimulated` (CLAUDE.md critical patterns).
- Known trap: `TakeDownThePortalState.shouldActivate` is server-only; the client learns the Mage id by RPC (`playingCarrierId`: every peer, set only while the step plays).

### Worked examples (gaps closed on 2026-10-05)

How the four gaps reported after the network-hardening runs were covered; copy the pattern for the next one.

#### Deterministic targets (`target-focus`, `target-focus-power`)

- `AutoplaySelectionAutopilot.Focus` keeps the valid candidates matching `client`, `host`, `bot`, `fake` or a role
  text (`AutoplayFocus.Matches`), and falls back to every valid one when none matches. `target-focus-power` limits it
  to picks made while a power whose name contains the text is used (`CurrentPowerName`, set by the driver around
  `StartUse`). Works in visual-picker mode too.
- Journal: `select.character … focus=<spec>` when the focus decided the pick.
- Lack of Affection (`PLackOfAffection`): the server runs the decision with the target as viewer; a chosen target
  learns the Orpheline's role (Personal), any real target gets the line "… est venu(e) vous voir..." in the server
  channel. `analyze_contact.py` checks both per contact, by the target's faction from the host's final roster.

#### Private chat (`chat`)

- Server side (host seat + simulated bots), the driver reads the server's membership (`ChatManager.ServerChannelsOf`,
  read-only seam over `ChatMembership.ChannelsOf`) and writes through `SendChatMessageServerRpc` with the player as
  sender, which keeps the server's membership check. A real client writes like its chat panel
  (`ChangeActiveChat` + `TrySendChatMessage`).
- Every line carries a token `[ap:<sender>:<n>]`. Journal: `chat.sent` (sender process), `chat.recv` (every process,
  always on, with the text: power feedback lines arrive through the chat too), `chat.members` (host, on change).
- `analyze_chat.py`: delivery to every real client that was a member all day, no real non-member ever receives a
  line, at least one delivery proven (else NOT COVERED).

#### Join refused or kicked (`build-version`, `stall-load`, `expect-clients`)

- `build-version <v>` rewrites the connection payload after `ClientConnectionPayload.Apply`. Builds only: an Editor
  on either side is let through by `BuildVersionGate`.
- `stall-load <s>` parks an additive `LoadSceneAsync` with `allowSceneActivation = false` before connecting: Unity
  queues scene loads, so NGO's GameScene load waits behind it while the transport and the main thread keep running
  (a frozen or suspended process would be dropped by the transport timeout instead, another path). The hold is
  released `s` seconds after synchronization starts; past the 90 s cap the host's `KickExpiredLoaders` ends it.
- Client join wait: 10 s per attempt until the host synchronizes it, then no client deadline (so the kick tested is
  the host's). A refusal with a server reason (`RelayFallbackPolicy.HasServerReason`) records `connect.rejected`,
  reports the wording through `LobbyManager.ReportError` (what the join menu does, shown by the notification panel),
  captures `join-rejected` (`-autoplay-png` on that client) and ends the run completed with a `rejected=` fact.
  The notification panel sorts above the login screen (`ClientDisconnectHandler`, order 32000): with
  `-autoplay-real-input` on that client, `menu.notification-top` proves it is the first thing under the pointer and
  `menu.notification-dismiss` that a click closes it (`real-input-menu`).
- Host: `expect-clients N` waits for the N clients meant to join; before starting it waits for joiners still loading
  (`lobby.wait-loaders` / `lobby.loaders-done`), as a forced start is refused while one loads.

#### Real-input mode (2026-10-05, spec `spec-autoplay-real-input.md`)

- `AutoplayVirtualInput` (package) adds a virtual mouse + keyboard, installs a runtime clone of the input settings
  with `IgnoreFocus` (the project asset is untouched) and disables every real mouse / keyboard while installed (also
  ones added later). Trap: `InputSystem.onDeviceChange` fires inside `AddDevice`, before the returned device is
  stored: guard your own devices or the hook disables them.
- `AutoplayUiLocator` aims at a point where the real `EventSystem.RaycastAll` reaches the target (a button's
  RectTransform centre can lie on no graphic): uGUI graphics or collider bounds sampled on a 3x3 grid; any UI Toolkit
  element, on a screen-space panel or drawn into a RenderTexture (`TryLocateUitkElement`), by inverting the panel's own
  screen-to-panel function numerically (no assumption on scale or axes), validated by `panel.Pick`. A covered target
  is waited for 1.5 s (animations) before it counts as a miss.
- Driver building blocks: `ClickTarget` / `HoverTarget` (GameObject), `ClickUitk` / `HoverUitk` (UI Toolkit element
  found by a lambda, re-run before and after the glide: panels rebuild their trees), `PressKeyFor`, `ClickAt`. Each
  checks the effect, clicks once (never twice: a late effect must not be toggled back) and skips the click when the
  effect already holds (`input.skip`).
- Locked cursor = the GAME's intent (`AvatarCameraArbiter.WantsLockedCursor`), not `Cursor.lockState`: the window
  guard unlocks the OS cursor whenever the player window has the focus (the user's mouse stays free), so the seated
  first-person vote must still aim with the head and click at the screen centre (`AutoplayVirtualInput.WarpTo`, no
  motion: in first person any pointer move turns the head). A vote target out of the head's reach falls back to the
  arrow keys (first person ↔ board overviews); never during a picker (the arrows rebuild the role shelf).
- Bots possessed by the host act from the HOST's seat and the cards re-turn at every possession switch: their misses
  are possession artefacts (warnings in the real-input scenarios); real players are the clients (strict checks).
- Cursor locked (seated vote): `AimAt` turns the camera with mouse deltas, steered in angles (the camera's measured
  rotation per delta unit; a hovered card moves by itself and would fool a pixel ratio), one step then a wait for the
  damped camera; a screen-overlay element cannot be aimed (`reason=screen-fixed`).
- Host: the acting seat is possessed before every UI action, one action at a time (`inputBusy`; flows not started by
  the driver's Update wait for it). `End()` cancels every in-flight click and releases held keys / buttons.
- Without `real-input` / `lobby-ui` / `menu-ui` nothing is installed and no `input.*` event is journaled.
