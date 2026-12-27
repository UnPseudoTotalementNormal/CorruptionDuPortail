---
name: autoplay
description: Play Corruption du Portail automatically with bots (host + simulated players or up to 7 real network clients, real GameScene, real power / vote / picker / network code paths) to check a precise goal, with screenshots, recordings and exported state at the right moments, then answer with evidence; and extend the autoplay framework (new lever, event, check, scenario) when a goal is not covered yet. Use when the user asks to test / check / verify / playtest / reproduce something in-game automatically ("check que tous les pouvoirs…", "vérifie que le flou…", "lance une partie auto", "fais jouer des bots", "autoplay", "teste en jeu", "teste en réseau", "est-ce que ce feedback s'affiche quand…", "simule une partie"), or to add / improve an autoplay feature ("ajoute à l'autoplay", "l'autoplay ne couvre pas…", "nouveau scénario", "extend autoplay"). PREFER this over manual play mode, MCP play-mode driving or ad-hoc scripts for any in-game behaviour or visual check.
---

# Autoplay — goal → bots play → evidence → answer

Framework: package `com.unpseudo.autoplay` (own repository, pinned by tag in `Packages/manifest.json`, installed
read-only in `Library/PackageCache/`; generic: runner, journal, captures + state export, dev-build bootstrap, window
guard, `Tools~/`) + the game adapter `Assets/Scripts/Autoplay/` (`CdpAutoplayGame`,
`AutoplayDriver` bot brain, `AutoplaySelectionAutopilot`). R&D + findings:
`_bmad-output/implementation-artifacts/investigations/autoplay-automated-games-rnd.md`.

- **Every lever, event, capture, check and scenario that exists:** `tools/autoplay/REFERENCE.md`. Look there first.
- **Package:** docs and tools in `$(tools/autoplay/autoplay-tool.sh --dir)/..`; update it, or change it (clone into
  `Packages/com.unpseudo.autoplay/`, push + tag there, bump the manifest): `REFERENCE.md` § The package lives in its own
  repository. Never edit `Library/PackageCache`.
- **Adding to the framework:** the package's `EXTENDING.md` (generic method, rules, definition of done) + `tools/autoplay/REFERENCE.md` § Extending in this game (where it goes here, backlog recipes).
- Package README (layout, outputs, hard-won lessons): read once.

## 1. Turn the request into a goal you can check

Write down, before running anything: **what must be observed, when, on whose screen, and what counts as pass/fail**.
Map it to what the run produces:
- game logic / flow / errors → `report.json` (outcome, phase trace, counters, errors) + `events.ndjson`
- what the game itself did (every player action, refusal with its reason, server decision) → its **GameLog** lines,
  the same as in a playtest: the autoplay build (`unityctl.sh build`) compiles them in and each process writes its local
  log, marked autoplay. Read them like a playtest: `python tools/logs/logs.py games --local --since 2h`, then
  `timeline <game> --local --cat vote,power` / `--level W`. Online upload only on demand (`AUTOPLAY_LOGS=online`:
  same Firestore quota as the testers)
- exact values at a moment → the capture's state file (`NNN-label.json`, game state under `"game"`, probes)
- visuals → the capture PNGs at that moment (bursts give several timings of one moment)

Moments captured out of the box: every phase change, every power verdict (burst 0.15/0.5/1.2 s), and in
`visual-picker` mode every picker opening (burst 0/0.1/0.25/0.5/1 s + hover). Need another moment or value? Add a
`capture.Request(...)` / `RequestBurst(...)` call or an `AddProbe(...)` in the driver — small, then rebuild.

**Force the situation from the start.** A random game does not guarantee the case under test: before launching, ask
"what must happen for this run to prove something, and what guarantees it?" If nothing does, add the scenario lever
first (`-autoplay-vote-focus <role text>` = every bot votes that role, `-autoplay-clients/players/bots`, seed, or a
new forced-composition option), then run. Afterwards, check in the logs that the situation really happened (e.g.
`portal.click` logged by a client) — otherwise report "not covered", never "OK".

## 2. Environment (once per session)

- By default drive **your own headless editor on your checkout** (batchmode → modal dialogs auto-cancelled, nothing
  on screen). Use the user's open editor only when they ask for it; when unclear, ask. Recipe + traps:
  `tools/HEADLESS_UNITY.md`.
- Everything long runs **in the background** (`run_in_background` / Monitor), never in a foreground loop.
- **Stop your headless editor before playing.** Running, it connects to the dev builds and every player logs « The message
  header is corrupted » every ~15 s, which fails every `noErrors` check (`tools/HEADLESS_UNITY.md` § 3). Build, stop it,
  play, start it again.
- **Watch the watchdog.** Every run is under `AutoplayWatchdog` (per step / phase budgets, see `REFERENCE.md` § Watchdog):
  arm a Monitor on `AutoplayRuns/alerts.log` (`tail -f … | grep --line-buffered -E "WATCHDOG|RUN.FAIL|DIED|ABORT|TIMEOUT|BUSY"`)
  for any long run or campaign. On each alert: read the line (what it waits on) + the folder's `watchdog.json`, look at
  the capture if needed, then write `extend <s>` (legit) or `abort <reason>` (stuck) into `<folder>/watchdog-control.txt`.
  Never wait out a global timeout on a stuck run.
- Stopping a campaign on Windows: `TaskStop` leaves the child bash / python / powershell / game processes alive: kill
  them by command line too, and check nothing is left before launching again (launchers queue, but orphans keep going).
- Use `tools/autoplay/unityctl.sh` (wrapper of the package CLI): `compile`, `editmode`, `build`, `play-build`,
  `last-run`, `prune`, `park`, `unpark`. Never recompile while a PlayMode run is in flight.
- **Disk.** Screenshots are JPEG; `play-build` / `play-net` first drop the images of PASSED runs older than 2 days in
  every checkout (`unityctl.sh prune [days] [--dry-run]`; failed / unjudged runs keep everything). A worktree costs
  ~4 GB of `Library` on top: see § 6 when its work is merged.

## 3. Pick the run mode

| Goal | Mode |
|---|---|
| Whole game / flow / errors / visuals | **windowed dev build**: `tools/autoplay/unityctl.sh build` (only if code changed since the last build) then `play-build <seed> <port>` |
| Picker visuals (blur veil, lifted cards, hover) | same, with `AUTOPLAY_VISUAL_PICKER=1` |
| Real network: replication / desync between host and clients | `tools/autoplay/unityctl.sh play-net <clients> <seed>` (host + N real clients, bots fill to 8) → `compare_runs.py` verdict |
| Quick logic check of the first night only | `tools/autoplay/unityctl.sh playmode AutoplaySoloHostTests` (batchmode editor cannot finish a game: end of frame never comes) |
| Does the UI really let a player do it? (hidden / covered button, screen never shown, element out of reach) | add `-autoplay-real-input` (every seat clicks through the real EventSystem with a virtual mouse; `input.miss` names what took the click) — slower, for thorough checks; `-autoplay-lobby-ui`, `-autoplay-real-input-tour`, `-autoplay-menu-ui` for the lobby tablet, in-game interfaces and main menu |

Coverage = several seeds (roles are drawn from the designer's classic preset). Report which powers/roles a run covered;
if the goal needs a specific power, loop seeds until it appears (events `power.start`), or add a forced-composition
option before claiming coverage.

**Changing the bot brain (new role, state, action)?** Validate it with `play-net` too, not only `play-build`: host +
simulated bots runs everything on the server, which hides client-side bot bugs. On a real client, never gate an
action on a field only the server writes (GameState objects are cloned per process; e.g. `TakeDownThePortalState.
shouldActivate` is server-only, the client only gets the Mage id by RPC) — react to what the server actually sends the
client, like the UI does. (Memory: `reference_autoplay_client_vs_server_state`.)

Players are launched **without focus**, muted, never cursor-locked (`launch-background.ps1` + `AutoplayWindowGuard`):
the user keeps working. Never minimize a player (black captures). Ports 7850–7899 only.

### Scenario levers (player args, `-autoplay-<key>`)

Complete list with every package option: `tools/autoplay/REFERENCE.md`. Most used:
`force-roles A,B` (role-name fragments guaranteed in the composition) · `role-holder host|client|bot` (who must hold
them; mismatch fails fast and the scenario runner retries the next seed) · `vote-focus <role text>` · `max-days N` ·
`netsim delay,jitter,loss` (Multiplayer Tools Network Simulator; put it in `clientArgs`) · `quit-at <phase text>`
(a client leaves mid-game; put it in `client1Args`) · `target-focus <client|host|bot|role>` (+ `target-focus-power`)
· `chat` · `build-version` / `stall-load` (+ host `expect-clients`) · `visual-picker` · `clients/players/bots` · `real-input`
(+ `lobby-ui`, `real-input-tour`, `menu-ui`, `real-input-mask <name>` breakage test) · `power-use-probability` /
`vote-probability`. Real input never touches the user's own mouse or keyboard: the player's real devices are disabled
and the user's cursor is never captured; never drive the real cursor from a script.

### Declarative scenarios — prefer them for anything worth re-running

Write `tools/autoplay/scenarios/<name>.json` (goal, mode, levers, expectations — format in the package's
`Tools~/run_scenario.py`; an analyzer command reaches package tools with `{tools}`) and run
`tools/autoplay/autoplay-tool.sh run_scenario.py tools/autoplay/scenarios/<name>.json`.
A passing scenario stays as a regression test; `tools/autoplay/campaign.sh` replays them all + random games.
**While a campaign runs, never edit a script under `Assets/`**: the build becomes older than the code, every run after
that refuses to start and the campaign reports it as `ERROR` with no reason (2026-12-06: 40 of 79 scenarios lost to one
fix). Note the fix, finish or stop the campaign, then edit, `build`, and replay the scenarios that did not run.
Coverage of targeted powers: `python -X utf8 tools/autoplay/sweep_powers.py` (one forced-role visual run per role →
`coverage.md`, OK / FAIL / NOT COVERED per power).

### Animations

To check that an animation plays right, record it: `-autoplay-record "power.start:1.8"` (trigger on an event BEFORE the
animation, not on its own start, or the first frames are lost) → `rec-NNN-*/` frames + `tracks.csv`. Look at ONE contact
sheet (`tools/autoplay/autoplay-tool.sh contact_sheet.py <rec-dir> --every 2 --track <name>`), and
assert on the numbers with an `animation` check (thresholds measured on a reference run, never invented). Reference:
`tools/autoplay/scenarios/picker-animation.json`. A late-started recording or a run stopped mid-burst is an artefact,
not a game bug — check before concluding.

### Speed
Measured costs: ~45-60 s of start-up per run (player boot + GameScene + clients joining), so prefer fewer, richer runs.
Levers that keep the test's value: `role-holder` SEATS the forced role (no re-roll of whole games); clients capped at
30 fps (`-ClientFps`); `-autoplay-fast-phases "Intro|Chaining"` on network / desync runs (nobody acts there; keep recaps
at normal speed when the goal samples them); 2 days for a power / role sweep. **Several sessions share
the PC: launch and let the launcher wait** (`BUSY`). It plays two games at once when they come from two worktrees and
the memory covers both plus 3 GB, else one, first come first served; never two recorded games (`-autoplay-record`,
`-autoplay-video`) together, each would film half as fast: record only when the goal needs a film. Never write your own loop that waits for "no game
running" before launching: it only loses your place (2026-12-26: 14 min lost by one session). No parallel lanes of your
own while another session works; `AUTOPLAY_MAX_PARALLEL=1` when the goal is a timing or a frame rate. Waiting to open an
editor: test the free memory only, never a count of `Unity.exe` (one editor shows as 2 to 4). Stop your headless editor
as soon as you no longer compile or build (relaunch costs ~1 min). Do not raise the global time scale for desync hunts (latency weighs more than in a real game) and never run
clients in batchmode (end of frame never comes).

`-autoplay-fast-fakes` (fake roles sleep after ~1 s: night time 77 s → 12 s on 3 days, seed 777) and
`-autoplay-fast-phases "Recap|Intro|Chaining" -autoplay-fast-timescale 12` cut a game ~3× (118 s → 39.5 s). Use them by
default for flow / coverage runs; leave them OFF when the goal is the real timing of fake roles or of those phases.

### Tests réalisés

Tenir ce tableau à jour : chaque exécution d'un scénario met à jour sa ligne (date + résultat), chaque nouveau
scénario ajoute la sienne. Ce qui est vérifié en détail : `tools/autoplay/REFERENCE.md` § Scenarios.

| Test | Ce qu'il prouve | Mode | Dernier résultat |
|---|---|---|---|
| `mage-portal-client` | un Mage tenu par un vrai client abat le portail | réseau, 7 clients | PASS 2026-10-04 |
| `mage-first-portal-waits` | Liste en vrac n°3 : Mage (vrai client) enchaîné le premier avec Abyss libre → portail refusé (`portal.decision reason=anomalies-free`) ; Abyss enchaîné ensuite → portail joué une seule fois (`all-anomalies-chained`, `portal.click` du client) ; compteur de corrompus mis à jour à chaque fin de nuit (`board.counter`) | réseau, 3 clients, Relay | PASS 2026-11-24 (graine 777) |
| `picker-visual` | chaque ouverture du sélecteur : voile sombre + cartes valides levées | build | PASS 2026-10-04 ; 2026-12-27, cartes éclairées par `PickerStage` : PASS |
| `picker-animation` | flou 0→1 en ~0,3 s, cartes +2 en y stabilisées à ~0,45 s | build (enregistrement) | PASS 2026-10-04 |
| `role-fan-portal` | éventail des rôles (maquettes eventail-roles v1, A1 + C2) : le Mage de l'hôte abat le portail à 9 places ; 8 à 11 rôles tiennent à l'écran au repos ; la souris virtuelle qui glisse le long de l'éventail survole chaque carte dans l'ordre (maquettes v2, Z1 : aucun `picker.hover.lost`) et la carte qui monte reste entière à l'écran (`picker-hover-tour` + `-dwell 0.25`, aucun `picker.hover.offscreen`), vrais clics sur les cartes (aucun `off-screen`), rôles trouvés retirés au portail (`portal.roles.hidden`), joueur visé épinglé | build, vrais clics | PASS 2026-11-21 (graine 4310 ; avant : Luma et Ugës hors écran à 9 rôles, rapport de Wouh du 20/11) ; 2026-12-25 : carte du joueur visé côté dos et éclairée, 6 fois sur 6 (`pinned=back`), FAIL sur 3 `picker.hover.lost` (L'Orpheline survolée à la place de sa voisine de droite) puis, corrigé le même jour (voir `role-fan-climb`), PASS complet ; 2026-12-27, caméra à 78° : PASS ; 2026-12-27, cartes éclairées par `PickerStage` : PASS |
| `role-fan-climb` | éventail des rôles, première nuit seulement (2 min) : la souris qui monte de la bande d'une carte jusqu'au milieu de la carte levée la garde (`picker-fan-climb` : aucun `kept=false`) et le jeu sait où la carte levée est dessinée (`off=` sous 10 px), à la taille votée (`grow=` vers 1,22) | build, vrais clics | PASS 2026-12-25 (graine 4310, 30 montées sur 30 ; avant le correctif 3 sur 15 : L'Orpheline choisie à la place de sa voisine) ; 2026-12-27, caméra de nuit à 78° : PASS, 29 montées sur 29, `off` 4 px au plus ; 2026-12-27, cartes éclairées par `PickerStage` : PASS |
| `letter-burns` | la lettre anonyme envoyée brûle (à la bougie allumée pendant son tour, toute seule tant que la bougie n'est pas posée, puis à la bougie éteinte qui se rallume pendant celui d'un autre) et n'est plus sur la petite table ; son dans `letter.burn.catch`, fluidité dans `letter.burn.end` (`fps`, `slowestMs`) | build | PASS 2026-12-25 (graine 777 ; 60 images/s, image la plus lente 32 ms) ; pas couvert : la lettre neuve du Robot le lendemain (test unitaire seulement) ; 2026-12-27, caméra à 78° : PASS |
| `image-quality` | Options, Affichage, « Qualité de l'image » : de vrais clics passent par Haute, Normale, Légère et Automatique ; le mot écrit et le niveau dessiné suivent aussitôt dans la partie en cours (`tour.image-quality-*`, captures du menu et du jeu à chaque niveau), aucune erreur | build, vrais clics | PASS 2026-12-25 (graine 777) |
| `picker-back-abyss` | le retour d'un choix joueur puis rôle (maquettes bouton-retour v1), et la carte du joueur visé, épinglée à droite : côté dos tant que son rôle est caché, côté face s'il est connu, éclairée comme l'éventail (`picker.open … pinned=back`) | build, vrais clics | PASS 2026-12-25 (graine 4311) ; 2026-12-27, cartes éclairées par `PickerStage` : PASS |
| `picker-look` | film de 15 s d'un choix de joueur puis de rôle, comme le voit le joueur (maquettes ecrans-choix v3, P0) : pièce assombrie, cartes éclairées, celles des joueurs qu'on peut choisir redressées face au joueur, liseré sur la carte visée, rôle choisi posé sur la carte du joueur (GameLog `picker.chosen laid=on-player`). Le verdict ne dit que « filmé » : regarder les images de `rec-001-*` | build, vrais clics | PASS 2026-12-27 (graine 4311) |
| `chained-card` | le compte qui enchaîne grandit entre les cartes, la carte quitte sa colonne, se retourne devant le chat, les chaînes l'entourent, plus rien ne traîne dessus ensuite | réseau, 2 clients, vidéo | PASS 2026-12-27 (graine 777) |
| `me-mark` | « Moi » reste sur ma carte (tête qui tourne, survol), part et revient avec elle ; la bulle des marques ne couvre ni « Moi » ni la carte, la nuit comme le jour | build | PASS 2026-12-27 (graine 777) |
| `night-falls` | la nuit tombe : l'image du jour fond vers le noir sans rupture (ni salle vide, ni coupure nette), sur l'hôte et un vrai client (film image par image, `analyze_night_falls.py`) | réseau, 1 client | PASS 2026-12-27 (graine 777) |
| `client-leaves-at-vote` | un client qui part au vote est enchaîné, la partie continue | réseau, 3 clients | PASS 2026-10-04 |
| `lag-150ms` | partie complète sous 150 ms de latence | réseau, 3 clients | PASS 2026-10-04 |
| `net-sync-3clients` | zéro désync sur chaque composant de l'état public | réseau, 3 clients | PASS 2026-10-05 |
| `client-owner-local-powers` | les révélations du Repenti / de l'Orpheline atteignent le client qui les tient | réseau, 7 clients | PASS 2026-10-05 |
| `orpheline-contact-chosen` | Manque d'affection sur un élu : ligne de contact + rôle ET état de corruption révélés | réseau, 7 clients | PASS 2026-10-07 (variante 3 clients, RAM) |
| `orpheline-contact-anomaly` | Manque d'affection sur une anomalie : ligne « Quelqu'un est venu vous voir » (aucun rôle nommé), pas de révélation | réseau, 7 clients | PASS 2026-10-07 (variante 3 clients, RAM) |
| `healed-mark-dryade` | la Dryade (hôte) bénit le Messager : marque « soigné » provisoire sur sa carte, visible par elle seule (`role-holder host,bot`) | build | PASS 2026-10-07 (pastille vue sur la capture du verdict) ; PASS 2026-11-19 (T9 : feuille de soin et liseré doré de la Bénédiction vus) |
| `placeholder-marks` | T9 (maquettes placeholders v1) : chez l'hôte (Dryade), téléphone du Messager sur son portrait et sur la carte, ours de l'Orpheline, œil, coche et croix, robot et lotus corrompu, empreinte de « Moi », planche « Fin de tour » qui sort de l'écran hors de son tour ; vu sur les captures | build | PASS 2026-11-19 (graine 4601) |
| `orpheline-eyes-replay` | rapport du 06/12 (Wouh 07/12 : les yeux de son passif, pas l'ours, qui reste toute la partie) : l'Orpheline (hôte), deux parties de suite dans les mêmes processus ; à chaque partie la purge des icônes se branche sur la nuit clonée (`game/icon.purge.bound states=1`), les yeux de la nuit d'avant partent (`game/icon.purge`), aucun `game/states.read.uncloned` (journal local de l'hôte) | réseau, 1 client, replay | à rejouer |
| `pause-over-tablet` | rapport du 06/12 + règle de Poyo du 07/12 : chez un vrai client, Échap tablette ouverte ouvre la pause par-dessus, la tablette reste dessous ; partout à l'écran la souris touche d'abord la pause (grille 9×7) ; Tab et une flèche ne font rien ; un clic sur « Essais » marche ; Échap ferme la pause, la tablette est toujours là (`tour.pause-over-tablet`, `tour.pause-mouse-on-top`, `tour.pause-keys-blocked`, `tour.pause-click-over-tablet`, `tour.pause-close-tablet-kept`) | réseau, 1 client | PASS 2026-12-23 (graine 777) |
| `role-page-tablet` | fil « Voir les rôles depuis la tablette en cliquant dessus » (Wouh) : chez un vrai client, vrai clic sur un personnage de la barre la nuit, puis sur le Mage Occulte en haut du tableur, la nuit et de jour (la phase est dans le détail) → le livre s'ouvre à la page du rôle ; dans le lobby aussi, par une carte (hôte) ; Échap ferme le livre seul, Tab range la tablette et le livre ; une flèche tourne sa page sans bouger la tablette, le temps restant est écrit au-dessus (`tour.bar-role`, `lobby.role-card`, `tour.role-page`, `tour.day-role-page`, `-escape`, `-tab`, `-book`, `-book-escape`) | réseau, 1 client, Relay, vrais clics | PASS 2026-12-25 (graine 777, filmé : attente 0,05 s puis 0,55 s de mouvement, aucune image sautée) ; PASS 2026-12-27 (le tableau des rôles en photos punaisées) |
| `pause-over-recap` | bug du 22/12 : la pause ouverte par Échap pendant que le récap de la nuit compte la corruption, son journal arrive dessous ; F8 ouvre le rapport de bug par-dessus et son Échap ne ferme que lui ; l'Échap d'après ferme la pause, le journal reste (`tour.pause-recap-open`, `-under`, `-report`, `-escape`) | build, vraies touches | PASS 2026-12-23 (graine 777 ; FAIL avant le correctif : `ui.pause.ignored reason=other-overlay`, la pause restait ouverte) |
| `free-camera` | la caméra libre de l'équipe (fil « mod caméra libre » de Wouh), par sa vraie combinaison de touches, au lobby, la 1re nuit, au 1er vote et pendant l'enchaînement du chat du client (`force-roles` + `role-holder seat:1`) : vol au clavier et à la souris, aucune interface dans l'image, le chat et la caméra du jeu ne bougent pas, Tab et Entrée sans effet, tout est rendu à la sortie (`tour.free-camera-*`). Regarder les captures : « Fin de tour », les contours et la tête de son propre chat passaient les vérifications et se voyaient à l'image | réseau, 1 client, vraies touches | PASS 2026-12-25 (graine 777) |
| `cat-necks` | les vrais joueurs lèvent, baissent et tournent la tête, l'hôte filme leur cou de près (« y'a un trou dans le corps des chats ») : cou de fourrure éclairé comme le chat, os de cou à la moitié de la tête, bras présents ; regarder `neck-*.jpg` | réseau, 3 clients | PASS 2026-12-26 (graine 777) |
| `marks-tooltip` | T9 (maquettes placeholders v3 H2) : nuit 2, survol réel de la carte la plus marquée et d'un portrait (`tour-day 2`) : une bulle de parchemin liste chaque marque avec son icône, à côté de la carte | build | PASS 2026-11-19 (graine 5150 : Balise + Vision maudite sur la carte, Corrompu sur le portrait) ; 2026-12-27, caméra à 78° : PASS |
| `stand-props-night` | guéridon de gauche (maquettes gueridon-objets v1 + gueridon-nuit v1 P3) : la 1re nuit, avec la caméra de nuit (champ 70°), la vraie souris atteint le livre, la tablette et la lettre posés sur le guéridon ; la bulle du jeu nomme les deux premiers (« Livre des règles », « Tablette ») et dit pour la lettre où en sont les messages ; un objet hors champ sort en `off-screen` | build, vrais clics | PASS 2026-12-16 (graine 777 ; FAIL avant le champ 70° : livre hors de l'écran depuis le guéridon écarté de la table) ; 2026-12-27, caméra à 78° : PASS |
| `heal-public-elu-marks` | fil « Joueur perdu » (PR #227) : Gloubi (bot) devine le rôle du Messager → à la fin de la nuit `power.heal.public eluLogo=true`, logo Élu dans le coin de faction de sa carte cachée chez l'hôte ; nuit 2, après le tour du Robot (hôte), survol de chaque carte marquée (`Card(Clone)*`, `tour-after-turn`, Luma forcée factice) : bulles « Élu », « Piratage » (chez le Robot) et « Enchaîné » | build, vrais clics | PASS 2026-11-26 (graines 6200 et 6300 ; avant : le clic de rôle tombait dans la place au repos du voisin, corrigé dans l'outil : clic dans la bande au repos de la carte) |
| `voice-two-ways` | deux builds qui se parlent : chacun regarde le menu Vocal, teste son micro 2 s, ferme la pause, puis les deux parlent dans le micro virtuel ; chacun entend l'autre (`voice.probe`, `voice.level roughness`) | réseau, 1 client, Relay, vrai micro | PASS 2026-12-21 (graine 777 ; rugosité 0,01 des deux côtés ; 3 `voice.cut` de 176 à 265 ms : à la distribution des rôles et 2,5 s après le début de l'enchaînement) |
| `voice-after-options` | playtest du 19/12 : le client regarde le menu Vocal de la pause, la ferme, puis parle dans le micro virtuel ; l'hôte doit l'entendre (`heard.py`, `voice.probe shown=True`) | réseau, 1 client, Relay, vrai micro | PASS 2026-12-21 (graine 777, voix entendue, rugosité 0,008 ; FAIL avant le correctif : 0,0 s de son chez l'hôte) |
| `analyze_fake_hint.py` (sur tout run avec anomalies) | chaque anomalie connaît les mêmes rôles factices (≤ nombre d'anomalies), personne d'autre | réseau | PASS 2026-10-07 (2 runs, 2 anomalies) |
| `chat-private` | les messages privés atteignent chaque membre réel, jamais un non-membre | réseau, 7 clients | PASS 2026-10-05 |
| `join-version-mismatch` | une autre version du jeu est refusée avec le message de version | réseau, 3 clients | PASS 2026-10-05 |
| `join-stuck-load-kick` | un chargement bloqué est éjecté à 90 s, le lobby démarre sans lui | réseau, 3 clients | PASS 2026-10-05 |
| `join-slow-load-honest` | un chargement lent (30 s) n'est pas éjecté, le client joue | réseau, 3 clients | PASS 2026-10-05 |
| `join-spawn-during-load` | un joueur assis pendant un chargement > 10 s est vu par tous (propriétaire + liste complète), 0 désync | réseau, 3 clients | PASS 2026-10-05 (FAIL 2/2 avant le correctif) |
| `net-sync-7clients-chat` | table pleine de vrais joueurs (hôte + 7 clients) qui discutent en privé : 0 désync sur 8 process, aucune fuite | réseau, 7 clients | PASS 2026-10-06 |
| `heavy-loss` | partie complète à 250 ms, gigue 80 ms, 5 % de pertes, avec chat | réseau, 3 clients | PASS 2026-10-06 |
| `rejoin-at-vote` | déconnexion en plein vote du jour 1 puis retour : le vote se résout, siège intact | réseau, 3 clients | PASS 2026-10-06 |
| `rejoin-at-night` | déconnexion la nuit (pouvoirs en cours) puis retour : siège intact, listes de pouvoirs complètes | réseau, 3 clients | PASS 2026-10-06 (FAIL 1/2 avant le correctif `CharacterManager`) |
| `rejoin-under-lag` | retour par le menu avec 150 ms, gigue 40 ms, 2 % de pertes | réseau, 3 clients | PASS 2026-10-06 |
| `mass-rejoin` | les 3 clients tombent en même temps et reviennent tous | réseau, 3 clients | PASS 2026-10-06 |
| `rejoin-after-expiry` | retour après la grâce : refus « La partie a déjà commencé. », session oubliée, la partie continue | réseau, 3 clients | PASS 2026-10-06 |
| `full-game-victory` | partie réseau jouée jusqu'à la victoire (sans limite de jours), 3 clients + chat | réseau, 3 clients | PASS 2026-10-06 |
| `full-game-ending` | puis 10 s sur l'écran de fin : mêmes vainqueurs partout, plateau = vainqueurs (`analyze_ending.py`) | réseau, 3 clients | PASS 2026-10-06 (seeds 302-304) |
| `last-anomaly-leaves` | la dernière anomalie quitte : grâce expirée → victoire des élus, la partie RESTE sur l'écran de fin | réseau, 3 clients | PASS 2026-10-06 (FAIL avant le correctif N2 : retour au lobby) |
| `last-anomaly-leaves-recap` | même chose, grâce expirée PENDANT le récap du vote (course N2 forcée) | réseau, 3 clients | PASS 2026-10-06 |
| `rejoin-while-chained` | un enchaîné qui se déconnecte reprend son siège (toujours enchaîné, revote) | réseau, 3 clients | PASS 2026-10-07 ×2 (après le correctif D1 ; refus avant) |
| `rejoin-at-chaining` | déconnexion au début de l'enchaînement puis retour | réseau, 3 clients | PASS 2026-10-06 (FAIL avant N4) |
| `idle-table` | personne n'agit 4 jours : chaque phase finit sur son minuteur | réseau, 2 clients | PASS 2026-10-06 |
| `full-table-lag-victory` | hôte + 7 clients, 100 ms / 1 % de pertes, partie complète + écran de fin | réseau, 7 clients | PASS 2026-10-06 |
| `replay-net` | « Terminer la partie » puis 2e partie dans les mêmes process | réseau, 3 clients | PASS 2026-10-06 (FAIL avant N5) |
| `real-input-full-game` | partie complète par vraies entrées, clic réel sur « Terminer la partie », 2e partie | réseau, 3 clients | PASS 2026-10-06 |
| `host-leaves-mid-game` | l'hôte quitte en plein vote : clients au menu sans avis d'erreur | réseau, 3 clients | PASS 2026-10-06 (FAIL avant N7) |
| `host-crash-mid-game` | l'hôte crashe : « Connexion à l'hôte perdue » sur chaque client | réseau, 3 clients | PASS 2026-10-06 |
| `late-join-refused` | un nouveau venu en pleine partie est refusé « La partie a déjà commencé. » | réseau, 3 clients | PASS 2026-10-06 |
| balayage d'enchaînement (`sweep_chain_roles.py`) | chaque rôle, tenu par un vrai client (ou l'hôte : `--holder host`), enchaîné au 1er vote | réseau, 3 clients | 14/14 client + 14/14 hôte 2026-10-07 |
| balayages par phase (`sweep_phases.py` + `scenarios/templates/`) | départ / rejoin / crash hôte / départ hôte à chacune des 7 phases | réseau, 3 clients | 4 × 7/7 2026-10-07 (après N8, N9) |
| `copies-uges-client` | Ugës (vrai client) vole Soin Baveux : rien la nuit du vol, une copie par nuit ensuite, copie dépensée disparue partout, pairs d'accord | réseau, 2 clients | PASS 2026-10-07 |
| `copies-uges-real-input` | même chose par vraies entrées : Ugës clique ses copies dans la barre de pouvoirs (nuits 2, 3, 4), aucun clic raté | réseau, 2 clients | PASS 2026-10-07 |
| balayage des copies (`sweep_copies.py`) | Ugës vole chacun des 11 pouvoirs actifs d'élu, Luma copie chaque élu factice, l'Incomplet en Ugës / Luma, Ugës hôte, faux Ugës (couche non instantanée), rejoin d'Ugës, 8 chaînes de copieurs dans les deux ordres | réseau, 2 clients | 33/33 cas 2026-10-07 (3 échecs d'outil corrigés puis rejoués, 1 non couvert : Ugës enchaîné par Abyss la nuit 1, rejoué avec une autre graine) |
| `relay-game` | partie Relay par les vrais menus (connexion UGS, Héberger, code tapé, Rejoindre) ; le lobby naît verrouillé et ne s'ouvre qu'à la fin du chargement de GameScene de l'hôte (GameLog `lobby.open trigger=scene-loaded` puis `lobby.locked locked=false` avant les `join.approved`) | réseau, 2 clients, Relay | PASS 2026-10-27 (graine 35 ; chargement de l'hôte 13 s, lobby fermé pendant) |
| `host-leaves-relay` | en Relay (vrai lobby UGS), l'hôte quitte au vote : il supprime le lobby pendant que chaque client le quitte ; aucune notification « Impossible de quitter le lobby », plus de polling | réseau, 2 clients, Relay | PASS ×2 2026-10-08 (FAIL 2/2 clients avant le correctif L2) ; PASS 2026-10-21 (jeton de retour des clients effacé après le départ de l'hôte, vu dans le registre) |
| `relay-crash-relaunch-late` | crash d'un client au jour 3 à vitesse réelle (462 s après sa connexion, au-delà de `RejoinSessionStore.FreshSeconds`) : le jeton entretenu pendant la connexion est encore là, bouton « Rejoindre la partie en cours », place reprise | réseau, 2 clients, Relay | PASS 2026-10-21 (graine 34 ; seule erreur : « message header is corrupted » du lien joueur ↔ éditeur, environnement ; graine 36 : faux échec d'`analyze_rejoin`, copie à usage unique d'Ugës dépensée la nuit d'après le retour) |
| balayage des tailles de table (`sweep_table_sizes.py`) | une partie complète par nombre de places (5 à 14, preset classique) | build | 9/9 2026-10-08 après R1 (13 places : 8 NRE avant) ; captures : cartes hors écran à 13-14 et barre qui déborde dès 12 avant V1/V2 ; + rejouer à 13, rejoin de nuit à 14, tournée UI à 14, fin de partie à 5 : 4/4 |
| balayage réseau aléatoire (`sweep_random_net.py`) | parties réseau complètes de 5 à 14 places, une sur deux en Relay, chat | réseau, 2 clients | 10/10 2026-10-08 (0 erreur, 0 désync) |
| `real-input-big-table` | `real-input-actions` à 14 places : grille réduite (V1) et rangées espacées pour les panneaux de vote (V3), chaque clic réel porte | réseau, 2 clients | PASS 2026-10-08 (graine 780 ; 777 finit la nuit 1) |
| balayage de visibilité des cartes (`sweep_card_visibility.py`) | chaque carte, bouton « Voter » et compteur de votes vus, cliquables et survolables, vue de dessus et première personne (survolée ou non, réticule joué), 5 à 14 places, par disposition | build (sonde `-autoplay-card-visibility`) | 10/10 tailles PASS 2026-10-08 (préréglages `Centred` + `RaisedLeft`, balise du Technomancien à part) ; disposition d'avant : 16,7 % du compteur visible à 12 places |
| table pleine (`sweep_card_visibility.py` + `pov-tour` à 14 places) | T38 : de 7 à 14 places, chaque carte et son texte de vote vus, survolables et cliquables (nuit sur la table, jour en rangée) ; à 14 la rangée du jour tient sur une ligne sans toucher le liège ni les compteurs ; la bougie du jour se voit tête baissée (`pov-*-down`), mieux à 14 qu'à 7 (cartes plus petites) ; a attrapé le texte de vote d'une carte survolée glissé derrière le liège (0 % vu de 7 à 12 places) | build | PASS 2026-11-19 après le correctif (graines 4100-4105 ; 13-14 : seule la balise du Technomancien couvre 1 % d'une carte, connu) |
| vues assises du jour (`sweep_seated_view.py`) | variantes de vue 1re personne (hauteur, inclinaison, chats, table ronde, cartes levées) : captures propres + sonde de visibilité, `--clients 3` pour voir les chats | réseau, 3 clients | 2026-10-09 (T16) : +4 m / 35° (choix de Poyo) 100 % à 5 et 11 places ; 8 places : son propre compteur « A voté » survolé lu à 47 % (lettres blanches sur la peinture, lisible sur la capture) ; 14 places : au repos les bords hors champ, survol/clic 100 % |
| `pov-cat-lights` | T11 : en vue assise du 1er vote, chaque chat d'un autre vrai joueur sous sa lampe (60°, cône large) chez chaque process, tête repos / gauche / droite / haut, comparé à `pov-black-nocatlights` | réseau, 3 clients, Relay | PASS 2026-10-16 (graine 777) |
| `nameplate-screen-size` | noms en vue assise (maquettes noms-chats v1 : N1 + P1) : même taille à l'écran, EB Garamond, pas de nom sur le chat enchaîné pendant la séquence (`avatar.nameplate.reveal`) | réseau, 3 clients, Relay, vidéo | PASS 2026-11-04 (graine 777) |
| `day-ring-4` | cercle du jour à 4 sièges (maquettes cercle-jour v1) : joueur 32 m, autres 12 m, chat enchaîné à 37 m, vue posée sous le noir (`camera.embodied.rest-pitch`) ; pas de preset classique à 4 : les bots remplissent sans chat assis | réseau, 3 clients, Relay, vidéo | PASS 2026-11-04 (graine 777 ; 1 échec avant : Relay répond après les 2 s du clic « Héberger », outil) |
| `chains-3d` | chaînes 3D (maquettes chaines v2 A1 + P1) : un vrai client tient Abyss, tous votent contre lui ; menottes patte droite puis gauche, puis le corps, construites sur chaque process (`[CHAINS] … links built`), gardées écrasé au sol, rien ne flotte devant l'enchaîné revenu à sa place | réseau, 3 clients, Relay, vidéo | PASS 2026-10-22 (graine 777 ; enchaînement du matin de l'hôte + vote du client3) |
| `turn-captures` | T21 : la nuit, chez un vrai client, « Vous vous éveillez » sur parchemin au réveil de son siège puis brûlé, « Vous vous rendormez » quand il se rendort, rien pendant le tour des autres | réseau, 3 clients, Relay | PASS 2026-10-16 (graine 777 ; 1er passage : erreur « message header is corrupted » de la connexion joueur ↔ éditeur sur les 4 process, environnement, absente au 2e) |
| `lobby-cat-tablet` | T3 : onglet « Mon chat » de la tablette par vrais clics chez l'hôte et un vrai client : « Petit sourire » et « Sans yeux » portés, look revenu du serveur sur son avatar, vu par l'autre process (`avatar.cosmetics.applied`) ; glisser le chat non joué | réseau, 1 client, Relay | PASS 2026-11-04 (graine 777) |
| balayage des pouvoirs (`sweep_powers.py`) | chaque pouvoir ciblé est utilisé et résolu | build | 15/15 OK 2026-10-04 |
| campagne (`campaign.sh`) | tous les scénarios + parties aléatoires | mixte | 55/57 2026-10-08 (2 échecs = outil : analyseur de rejoin T3 corrigé, `lobby-ready` instable N11) ; 45/48 2026-10-07 |
| `real-input-actions` | pouvoirs, cartes, vote (réticule), skip du vote et sommeil par le bouton du plateau : vrais clics avec leur effet, sur chaque écran | réseau, 3 clients | PASS 3/3 2026-10-07 après le correctif du clic doublé (réticule + module UI, curseur libre) ; `analyze_duplicate_votes.py` exige un vote par clic (FAIL sur le run d'avant le correctif) ; PASS 3/3 2026-10-08 avec les rangées espacées (V3 : a attrapé 2 premières versions fautives, votes hors de portée puis clics perdus sur la rangée du fond) ; FAIL 3/3 2026-10-09 (T16) sur des clics du sélecteur seulement : infobulle de pouvoir restée sur la carte en haut à gauche (O7, tirage de rôles avec Balises Personnelles chez un client), votes tous en vrais clics ; build Dev c1d9aaa5 PASS 1/1 avec un autre tirage ; 2026-11-19 (T9, planche « Fin de tour » qui glisse) : FAIL 1 sommeil `via=direct` (le bot cliquait la planche encore sous l'écran, 50 ms après son réveil) → le pilote attend `SkipButton.IsSettled`, puis PASS (sommeil et skip du vote par clic sur la planche) |
| `real-input-mask` | un bouton de sommeil masqué fait échouer le scénario (`input.miss hit=AutoplayMask`) | build | PASS 2026-10-05 |
| `chat-hud` | le chat écrit toujours à gauche (maquettes chat-ecrit v1 + v2), par vraies touches chez l'hôte et 3 vrais clients : Entrée ouvre la phrase, Tab fait le tour des onglets sans ouvrir la tablette, N et une flèche restent dans le texte, Échap annule sans ouvrir la pause, Entrée envoie dans « Général », un onglet se clique ; captures au repos, en écrivant et de jour | réseau, 3 clients | PASS 2026-12-24 (graine 777) |
| `real-input-tour` | infobulle, pause + curseur audio, chat à gauche (`tour.chat-*`), tablette, roue d'émotes par vraies entrées | réseau, 3 clients | PASS 2026-10-05 ; 2026-11-24 (Liste en vrac n°10) : `chat-arrows` ok sur les 4 process (2 refus `ui.tablet.swipe.refused reason=typing` chacun), FAIL seulement sur des votes visant le chat d'un bot (`target=cat:10x reason=not-found` : à 4 places les bots n'ont pas de chat assis, outil) et le « Prêt » du salon (N11) ; 2026-11-19 (T9, icônes de la roue) : tour complet ok sur les 4 process (`tour.emote ok`), FAIL seulement sur un clic « Prêt » du salon et une désync du salon (instabilité N11, hors jeu) ; PASS 2026-12-24 (chat sorti de la tablette) |
| `key-hints-tour` | signes de touches du coin : chaque touche montrée (Tab, flèche, Échap, T) fait ce que dit son dessin chez un vrai client, filmé sur chaque process (`tour-dwell 1.5`) | réseau, 1 client, Relay | PASS ×2 2026-10-21 (graine 777) |
| `real-input-lobby` | lobby à la souris : preset, molette + Imposé « + », « Prêt » partout, départ par `TryAutoStart` | réseau, 3 clients | INSTABLE 2026-10-07 (2/5 ; build Dev non modifié 1/2 : pas une régression, N11) ; PASS dans la campagne 2026-10-08 |
| `real-input-menu` | premier écran capturé ; la notification de refus passe au-dessus de l'écran de connexion et se ferme au clic | réseau, 3 clients | PASS 2026-10-05 |
| levier `role-book` (+ `lobby-ui`, `role-card-dwell`) | livre des personnages du menu par vraies entrées : ouverture, coins cornés, flèche du clavier, chaque signet ouvre le 1er rôle de sa faction, fermeture ; boutons du menu masqués pendant la lecture puis rendus ; overlay de rôle ouvert depuis la tablette du lobby | build | PASS 2026-10-08 (graine 4243 ; graine 4242 avant le correctif : boutons du menu dessinés par-dessus le livre) |

### Not covered? Extend, do not hand it back

When the goal needs something autoplay cannot do yet (bots never chat, nothing stalls a join, targets are random…),
the default is to **add the lever / event / check**, then prove the goal with a scenario: follow
the package's `EXTENDING.md` (definition of done: compile, scenario PASS on `play-net` if a client is
involved, shown able to fail, `REFERENCE.md` updated). Start from the backlog recipes in `tools/autoplay/REFERENCE.md`
when the gap is listed there. Hand a point to human playtest only when the extension is out of scope for the task,
and then say which extension would cover it (and add it to the backlog table).

## 4. Read the evidence — cheaply

1. `tools/autoplay/unityctl.sh last-run` (outcome, trace, counters, deduplicated errors).
2. Goal-specific analysis over the state files (e.g. `python -X utf8 tools/autoplay/analyze_picker.py <run>`); write a
   small analyzer for a new kind of goal rather than reading hundreds of files.
3. Look at **a few targeted captures** (`NNN-label.jpg`, `.png` in older runs) only (the ones an analysis flags, plus one passing example) — never all of them.

## 5. Answer

- Say which code the captures show: the run's `build.txt` (commit of its build). A run with `BUILD-STALE.txt` replayed an
  old build: never present its captures as the branch or Dev, nor as a bug of a fix merged after that commit.
- Verdict per goal (pass / fail / not covered), with the run folder, the key capture paths and numbers. A "not
  covered" names the extension that would cover it.
- Separate: **game bugs** (with root cause if proven — instrument with a tagged log before theorising),
  **tool problems** (fix them), and **design observations** (overlaps, layout — report only, design is owned by the
  game designer).
- **A finished visible feature proven by the run: send the proof to Poyo unasked, before writing the answer.** A short
  clip (ffmpeg `-ss/-t`, h264 crf 24, < 10 MB) to his Discord DM through the Robot bot (it also lands in the Clawd
  « Médias » tab), and the key capture with the Médias tab's `send.py`; one sentence each (task, what to look at).
  Never work / tuning / network runs. Recipes: memories `reference_discord_dm_poyo_videos`, `reference_medias_tab_send`.
  The `media_reminder` hook reminds it after every filmed PASS (forgotten on the tooltip rework, 2026-11-09).
- Never commit `AutoplayRuns/` or editor import noise; stage explicit files only, and only when the user says so.

## 6. Work merged → park the worktree (reversible)

Once the PR is merged and nothing needs the editor any more:

1. Stop this worktree's headless editor (and kill leftover game / launcher processes by command line).
2. `tools/autoplay/unityctl.sh park`: deletes `Library` + `Temp` (~4 GB). Code, branch, `Builds/` and `AutoplayRuns/`
   stay; it refuses on the main checkout or while an editor holds the checkout. Say it in the answer.

Resuming in the same conversation (the user wants more after the merge):

1. Git: a squash-merged PR is finished, restart the branch from Dev (`git fetch origin Dev && git checkout -B
   <branch> origin/Dev`; rebase any unmerged commits onto it instead of discarding them).
2. `tools/autoplay/unityctl.sh unpark`: re-seeds `Library` from the main checkout (~20 s, no full reimport), then
   relaunch the headless editor (`tools/HEADLESS_UNITY.md` § 1) and `unityctl.sh compile`. `play-build` on the existing
   build works even before that.

Never delete a worktree folder that contains an NTFS junction: `git worktree remove --force` deletes **through** it
(verified: the junction's target was emptied).
