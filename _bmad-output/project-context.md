---
project_name: 'Corruption Du Portail'
last_updated: '2026-11-16'
maintenance: 'hand-maintained — add a rule only if breaking it compiles clean and fails silently; delete rules the code makes obvious'
---

# Project Context for AI Agents

Project-specific rules whose violation **compiles clean and breaks silently** (multiplayer, player build, or scene wiring). Generic Unity/C# best practice is deliberately left out. `CLAUDE.md` carries commit conventions and tooling; this file carries the code rules.

Previous 300-rule version: `archive/generated-docs/project-context-2026-06-13.md`.

## Stack (versions = `Packages/manifest.json`, `ProjectSettings/ProjectVersion.txt`)

Unity **6000.5.0f1** · URP 17.5 · NGO 2.12 (+ Multiplayer Tools 2.2.8, bump together) · UTP + Unity Relay (dtls → wss fallback, `RelayConnector`) and vendored Facepunch/Steam transport (`Assets/Scripts/Facepunch/`, own asmdef, never via UPM, `[CdP patch]` edits) · UniTask · DOTween · FMOD · Input System · Cinemachine 3 · uGUI + UI Toolkit (RoleCard, InfoTable, lobby tablet) · NSubstitute for EditMode tests.

- **C# 9 only.** No `record struct`, file-scoped namespaces, global usings (CS8773). Use `struct` + `IEquatable<T>`.
- `ProjectVersion.txt` is the Editor-version source of truth; never edit or bump it without the team.

## The silent killers

1. **`GetSafeRpcTarget(clientId)` on every RPC target.** `clientId >= 100` = simulated bot; the Host intercepts. Relocate this code verbatim, never "simplify" it. Every new RPC ships with a `MultiClientGameFixture` case.
2. **`IsLocalOrSimulated(clientId)`, never `IsLocalClient`.**
3. **Server authority.** Game state mutated server-side only; clients propose via `ServerRpc`. `NetworkVariable` write perm stays `Server`. Sole sanctioned exception: cosmetic gaze `SeatedYaw/Pitch` (owner-write).
4. **UniTask only** (never `Task`, never new coroutines). Every `.Forget()` in a MonoBehaviour chains `this.GetCancellationTokenOnDestroy()`. Tweens: `AwaitForComplete(ct)`, never `AsyncWaitForCompletion()`.
   **A join/connect await can unload the menu scene under you** (NGO loads GameScene on success): after it, check
   `if (this == null) return;` before touching any serialized widget, in every join path (list, password, invite). The
   NRE otherwise reads as a failed join, or worse, aborts a good connection (password path, playtest 2026-11-01).
5. **FMOD via `AudioSystem/GameAudioManager`**, never `AudioSource`. `GameAudioManager` must stay no-op-safe without FMOD (EditMode tests). Event refs must exist in `Assets/FMODBanks/` (else runtime `EVENT_NOTFOUND`).
6. **Depend on injected slices, never locators** (see DI below).
7. **A `PanelComponent` (pause menu…) only fades out (CanvasGroup): everything inside stays enabled, `OnDisable` never runs.** Something that holds a resource while it is "shown" (microphone, key, sound) checks it is really on screen, like `VoicePanelSettings.IsOnScreen` (playtest 2026-12-19: the pause menu's Vocal menu kept the microphone for the whole game, nobody heard anyone).

## Architecture & DI (post-refactor, PR #53)

Read `refactor-architecture-despaghetti.md` before touching a manager, DI, or adding a singleton.

### Layering

- **Domain core** `Assets/Scripts/Domain/`, asmdef `CorruptionDuPortail.Domain` (`noEngineReferences`, no refs): pure decision logic. Not even `Vector3`/`Mathf`. `Game → Domain`, never the reverse; never add a Domain reference to fix a compile error.
- Moving a type into Domain → the **test asmdefs need an explicit Domain reference** (`autoReferenced` doesn't reach them → CS0012).
- **A POCO returns a decision, never applies it.** A POCO that writes network state or triggers a transition freezes clients with no exception.
- Powers: one `XDecision` POCO (Domain) + a thin `Power : NetworkBehaviour` adapter. See `implementation-artifacts/spec-powers-poco-v2-architecture.md` ("shipped reality" section). Owner-local effects (reveal/card) run via `RunClientDecisionEffects`, not on the server.

### Three injection lanes (lane = how the object is created; one lane per type)

| Lane | When | Field type | Mechanism |
|---|---|---|---|
| **A** | Scene/prefab-placed MonoBehaviour | concrete | `[SerializeField]`, wired in the asset |
| **B** | Plain class / object our code creates | interface | `Initialize(deps)` by the creator |
| **C** | NGO-spawned replica (`Character`, powers…) | interface slice | resolve once in `OnNetworkSpawn` from `CompositionRoot.For(NetworkManager)` |

None of these fits → stop and ask a human.

- Depend on the **narrow slice** (`IGameLoop`, `IGameStateQuery`, `ICharacterQuery`, `ICharacterCommand`, `IRevealService`), never the manager.
- `CompositionRoot.For(nm)` is the **only** sanctioned static. Call it only in `OnNetworkSpawn`, against `base.NetworkManager`, **never `NetworkManager.Singleton`** (wrong graph in the 2-NM test fixture).
- **No NGO spawn order.** Resolving a *peer manager* via `For(nm)` inside `OnNetworkSpawn` races → scene-wire it as a lane-A `[SerializeField]` instead. Never read another replica's resolved fields during your own spawn.
- **Per-character data cloned from an authored asset must be deep-cloned.** `[SerializeReference]` lists on a `RoleDataObject` (winning conditions) were shared by every character and every game when the element type was not `ICloneable` (`Role.Clone` fell back to a shallow copy): the Robot's victory read seat 0 on the server and a stale owner hung the next game (W1, 2026-10-08). New condition / effect types stay value-only or implement a real clone.
- A grandfathered singleton served by `CompositionRoot` must be **published in `Awake`**, not in its own `OnNetworkSpawn`: in-scene objects spawn in no guaranteed order, so a consumer resolving it in its `OnNetworkSpawn` caches null for the whole game (`RobotBoardInfo` ← `RoleTargetSystem`, 2026-10-08). A spawned instance still takes over one that only ran `Awake` (test templates).
- **`GetGameStates(...)` events: subscribe at `onGameStarted` or through `GameManager.WhenGameStatesCreated`, never in `OnNetworkSpawn`/`Start`.** `GameManager` replaces its state assets by clones in its own `OnNetworkSpawn`; subscribing earlier hooks the uncloned asset, whose events never fire (corruption/robot counters frozen at "0/N" all game, 2026-11-22; the Orpheline's eyes never purged after a scene reload, 2026-12-06). Unsubscribe before re-binding. A read before the clones exist logs `game/states.read.uncloned` and a console warning.
- Fail loud: `Assert.IsNotNull(dep, "<dep> not wired")` after each resolution. **No `?? X.instance` fallback.**
- Never add a new `static instance`. Grandfathered façades (`GameManager.instance`, `CharacterManager.instance` for static win-rule machinery; `GameAudioManager`, `LobbyManager`, `InputManager`) are not an invitation.
- `GameManager` owns `currentGameStateIndex` + `OnEnd → write NV → OnStart` sequencing by design. Don't "finish removing" it.

### CI guards (run by category before pushing)

`DiSeamGuard` (locator in a migrated type) · `SceneWiringGuard` (null injected `[SerializeField]` in GameScene/prefabs) · `StaticAbsenceGuard` (new static instance). A type joins `DiSeamMigratedConsumers` **last**, after zero locators + every instance wired. Never whitelist your own type in the census.

### Serialized fields (lane A)

Unity serializes by **name**. Append new fields; never rename/reorder/retype (rename unavoidable → `[FormerlySerializedAs]`). A new field is null in every existing instance: wire each one (`find_gameobjects` → `set_serialized_field`), **read it back**, run `SceneWiringGuard`. Tests green ≠ wired.

### Subscriptions

Every subscribe has a mirrored unsubscribe on the **cached** target: spawned replicas in `OnNetworkDespawn`; instantiated-not-spawned objects (`StateUI` subclasses) in `OnDestroy`.

## NGO gotchas found the hard way

- **Async client flows that await an animation re-check they are still current** before wiring anything (vote panels, portal selection, recaps): a leave victory or the host ending the game moves the loop meanwhile. Key the check on the peer's own `OnEndStateClient` (epoch) or the state type, never on `IsStateActive()` (two `ChainingState` instances) — N2, N3, N12.
- **UGS Lobby calls fail transiently** (the SDK even throws a `NullReferenceException` from `TryCatchRequest` on an error without body): loops (polling, heartbeat) retry inside the loop and report only a lasting failure; leaving / deleting treats `LobbyNotFound` as done (the host deletes the lobby while clients leave it).

- **`ConnectionApproval` must be set identically on host and client**, else NGO rejects every join. Host-only playtests hide it (BootScene serialized `true` + guard test).
- **Join handshake:** after `WaitForConnectedOrTimeout`, NGO has already loaded GameScene and unloaded the menu. Never raw `LoadScene` (destroys NetworkObjects), no UI in the continuation, no `Shutdown` in a generic `catch`.
- **`NetworkList` late-joiner duplicate:** a same-tick entry can arrive twice, permanently. `CharacterManager` dedups by reference (`[CHARLIST]`). Never dedup by `ownerClientId`.
- **A long GameScene sync loses NetworkVariable deltas** unless `NetworkConfig.SpawnTimeout` covers it: NGO defers a
  synchronizing client's object creations (no limit) but purges the deltas / parent syncs for those objects after
  SpawnTimeout (10 s in BootScene) → ghost Character (`ownerClientId = FAKE_CLIENT_ID`), missing player, for the whole
  game. `ClientConnectionPayload.Apply` (every client start path) raises it to `JoinHandshake.DeferredMessageWindowSeconds`;
  a new client start path must call it. Repro: autoplay `join-spawn-during-load`.
- **`DisconnectReason` non-empty ≠ server reason:** every client transport drop yields a `"[Disconnect Event]…"` placeholder. Use `HasServerReason`.
- **`CharacterManager.GetCharacters()` defaults `triggerUpdate: true`** and re-raises `onCharactersListUpdated` at end of frame. Calling it from that event's handler = per-frame loop. Passive readers: `GetCharacters(false)`.
- `Character.isEliminated` is quasi-deprecated: build "player out" on chaining.
- Quit mid-game = seat RESERVED for `GameValues.REJOIN_GRACE_SECONDS` (shown left, skipped at night, no vote; never wait on them), then chained instantly when the delay expires; last anomaly chained → élus win. An already chained player's seat is reserved too (they may rejoin, still chained; the expiry chains nothing).
- **Rejoin = seat alias.** A rejoined player keeps his ORIGINAL clientId (the seat) everywhere in game state; only the
  transport id is new. Server: `CharacterManager.SeatOfTransport(id)` for every inbound sender id and every
  `NetworkManager.ConnectedClientsIds` entry,
  `TransportOfSeat(seat)` / `GetSafeRpcTarget` for every outbound target (a raw `RpcTarget.Single(seat)` misses him).
  Client: `GetLocalClientId()` (the seat), never `NetworkManager.LocalClientId`. Per-player data pushed once
  (chat channels, icon slices, knowledge) must also be re-sent on `GameManager.onPlayerRejoinedServer`.
- **A mid-game joiner's sync spawns objects before `CharacterManager` resolves them.** Until its own
  `OnNetworkSpawn`, its character list is empty, so a Power / any object that looks its owner up through it in
  `OnNetworkSpawn` finds nobody, while the owner may already have run its own scan. A spawn-time link between two
  NetworkObjects must be made from both sides AND re-run when the manager spawns (`CharacterManager.OnNetworkSpawn`
  re-scans every power list). Repro: autoplay `rejoin-at-night` (`[DESYNC] component=Powers` before the fix).
- **A new knowledge field (`CharacterInfoReveal`) touches six places** that compile without it: `KnowledgeField` +
  `FieldCount`, `GameInfoRevealer.FieldOf` (throws on an unknown name), `ApplySlice` (raised / changed / copy),
  `KnowledgeEntry` (`From` + `NetworkSerialize`), and the autoplay replication dump (`AutoplayDriverReplication`, a
  hard-coded level array: a missing entry reports a false desync on every row). Ex: `isFakeRevealed`.
- **`TargetUtils` is viewer-relative** (local identity via `GetLocalClientId()`, local knowledge via `GameInfoRevealer`):
  never call it in a server RPC to re-validate a client's pick, it judges the HOST's view (a client's click on the host's
  own card was refused, the power hung). Re-validate server-side with the owner as "self", and answer a refusal (never a
  silent `return`). Ex: `PCardsShuffling.ServerRoleTargetValid`.
- **A power copy (Ugës steal, Luma copy) is despawned when spent**: every server hook it subscribed (game-state events)
  must be removed in `OnNetworkDespawn`, else it runs on a dead object (NetworkVariables read as defaults: chat id 0 =
  General revoked from players). Public chat channels are never revocable (`RevokeChannelServer` guard).
- **A Marque d'Hurluberluges copy obeys its Marque's budget** (none the night of the theft, then one per night):
  `Power.marqueSourceId` points to the granting Marque, whose replicated `copiesLocked` gates `CanUse` and the
  server-side authorization. A new path that grants powers FROM a Marque copy (like a stolen Réincarnation's grants)
  must copy `marqueSourceId` onto them, else they escape the one-per-night rule. Repro: autoplay `copies-uges-client`.
- `role.powers` is a projection of the power registry by `ownerClientId` (NET-08): a test that also adds a power to it
  by hand lists it twice (Ugës then steals it twice).
- **Avatars are keyed by SEAT**, NGO-owned by the seat's current connection: after a rejoin the transport id changes,
  the seat does not (`AvatarManager.SpawnAvatar(seat, connection)`, ring order = the game's seats, not spawn order).
- **Unity Transport is embedded and patched** (`Packages/com.unity.transport`, `[CdP patch]` in `UDPNetworkInterface`):
  on Windows each ICMP "port unreachable" (a peer whose game died) failed a UDP receive request whose buffer was never
  released, so the host went deaf within seconds and every client dropped. Proof: PlayMode `UdpDeadPeerTests`. Re-apply
  the patch when upgrading the package (or drop it once Unity fixes it upstream).
- **A `GameState` field written in `OnStartStateServer` (or any server callback) exists on the host only.** A screen that
  reads it in `OnStartStateClient` is right on the host and silently wrong on every client, which keeps the prefab's sample
  text (« Va'ahl doit abattre le portail. » shown for Abyss, playtest 2026-12-19). Send it in a state RPC before the start
  (`TakeDownThePortalState.SetPlayingCarrierRpc`) and empty the label before filling it.
- **An async state flow must re-check the current state before `NextGameState()`.** The loop can jump out of band
  (leave victory → `GameEndingState`) while a recap / chaining animation awaits; advancing from the last state wraps
  to `LobbyState` (game stuck in the lobby). Check by TYPE on `GetGameState(currentGameStateIndex.Value)`, never
  `IsStateActive()`: `DoStateMethodRpc` dispatches by type name to the FIRST instance, and the loop holds two
  `ChainingState`s. Repro: autoplay `last-anomaly-leaves`.
- `GameSnapshotBuilder.FromLiveState` runs synchronously before any `await` (NV tearing moves goldens). A moved `[Category("GoldenMaster")]` = real behaviour change: find the cause, never re-bless.

## Two online builds (Relay / Steam)

- One code, two player builds (`GameFlavor`, spec `spec-steam-build.md`). The Steam build = `CDP_STEAM`, added **only**
  by `CdpBuild` (`extraScriptingDefines`). Never put it in ProjectSettings: the Editor, tests and autoplay would turn
  Steam (no UGS, Facepunch transport) without anything failing to compile.
- Network/lobby code goes through `LobbyManager` / `GameLobby` (never `Unity.Services.Lobbies` types outside
  `UgsLobbyBackend`), and checks the transport via `NetworkTransportDetector`: the Steam build has no UGS sign-in.
- Steam lobbies run on Spacewar (480), shared by every game testing on it: every `SteamMatchmaking.LobbyList` query
  must filter on the `cdp_game` tag (`SteamLobbyBackend`), or the browser lists strangers' lobbies.
- A Steam client start path passes the typed lobby password to `ClientConnectionPayload.Apply` (Steam lobbies have no
  password; the host checks it at approval).
- **Magenta in a build, fine in the Editor = a shader import cut short in that checkout's `Library/`** (compiler crashed, PC out of
  memory; b41's chains). Unity still says « Succeeded » and never imports it again by itself. `BuildShaderGuard` (in `CdpBuild.Build`)
  repairs it or stops the build: any player build goes through `CdpBuild`.
- **In-game voice (T22) = Steam Voice**, idle without a Steam client (Relay build). The server routes every packet
  (`VoiceChatManager` → `VoiceRouting`): by day to everyone, at night only to the co-members of the speaker's
  **private chat channels** (server `ChatMembership`). A new private chat channel therefore also opens a night voice
  channel between its members: give it a voice exception if the GD does not want that.

## Playtest logs (`Diagnostics/Logs`, spec `spec-online-playtest-logs.md`)

- A new gameplay action / decision / refusal gets a `GameLog.Info|Warn("cat", "event.name", "key", value…)` where it
  happens (server side for game state). Never per frame, never in Domain (pure).
- Every feature ships with its logs: each player action (click, key) with its target, each **silent refusal** (early
  `return` on a player input: "I clicked, nothing happened") with its reason, each step of a sequence (start / end /
  cut short). A captured `Debug.Log("[TAG] …")` reaches the logs too (category `unity`) but is not searchable by key.
- Enforced by `.claude/tools/log_guard.py` (template Journal; settings `log_guard.json`, method in `.claude/rules/logs.md`; reminder after an edit, and at commit): a commit adding ≥ 5 lines of game code (outside Editor, Tests,
  Autoplay, Rendering, Facepunch, Domain, Diagnostics) with no `GameLog.` call is blocked. Escape hatch for code with
  truly nothing to log: a `Logs: none (<why>)` line in the commit body.
- `CDP_PLAYTEST_LOGS` is added **only** by `CdpBuild` (CI playtest builds). Never in ProjectSettings: the Editor would
  compile the calls in. Code that needs the runtime (Firebase, file) stays inside `#if CDP_PLAYTEST_LOGS`; the facade's
  `[Conditional]` entry points strip the call sites elsewhere.
- `GameManager.logGameId` is declared in every build (same NetworkVariable layout Editor ↔ playtest build).

## Languages (T36: `Domain/Localization/Loc`, `Scripts/Localization`, table `Resources/Localization/texts.json`)

French is the source: a text is written in French where it is used, and that French is the key of the English table.
A text written the old way compiles, reads fine in French and stays French for an English player.

- **Text shown on the machine that builds it**: `Loc.Tr("…")`, `Loc.Tr("… {0} …", arg)`, `Loc.Plural(n, "{0} joueur",
  "{0} joueurs")`; into a label: `label.SetLoc("…", args)` (uGUI and UI Toolkit), which also rewrites it when the
  player changes the language. One whole sentence = one source: never glue translated fragments (word order differs).
- **Text the server sends** (chat line, channel name): `Loc.Token("… {0} …", pseudo, Loc.Token(roleName))`, never a
  sentence: each client reads it in ITS language where it is displayed (`Loc.Resolve`; `ChatHud` does). The host's
  language is not the players'. A refused connection's reason is the exception: it travels as plain French (a player
  on another build still reads it) and the client shows it with `Loc.ShowForeign`.
- **Text authored in an asset** (role / power name and description, picker step, faction, preset, cosmetic, tooltip):
  stays French in the asset, translated where it is displayed (`Loc.Tr(role.roleName.ToString())`, `SetLoc`). Never
  translate where it is compared: `roleName` / `powerName` are identities (`IsTheSameRole`, autoplay scenarios).
- **Label written in a prefab / scene**: needs a `LocalizedLabel` next to its text component (`Tools > Localization >
  Add LocalizedLabel to translated labels` once its entry exists). **UXML text**: the screen calls
  `LocalizedUitk.Localize(root)` after building and on `Loc.LanguageChanged`.
- A French literal outside a `Loc.*(` / `SetLoc(` call on the same line (a `const`, a serialized default, the second
  line of a call) takes a trailing `// loc` comment, or the scan does not see it.
- A screen that writes its texts once and cannot use `SetLoc` re-runs its refresh on `Loc.LanguageChanged` (mirrored
  unsubscribe): the language is changed live, in the main menu and the pause menu.
- EditMode `LocalizationCoverageTests` (category `Localization`) fails on any French text without English, any
  translated label without its component, any broken `{0}` / `{var:x}` / tag, any leftover entry. Run it after touching
  a text; a sample text of a label that code replaces goes in `Scripts/Editor/LocalizationPlaceholders.json`.
- Tests and autoplay run in French (`LocalizationTestSetup`, `-autoplay*` on the command line); `-lang en` forces a run.
- **Logs never depend on the player's language.** The log sink writes a token as its French sentence, and
  `GameLog.Guarded(() => …)` computes its arguments in French (`Loc.InSource`). Never pass a translated text to a
  log (`Loc.Tr(…)`, a label's `.text`, a tooltip `Title`): pass the French source or the token. An error text that
  is both shown and logged (`OnLobbyError`, `ReportError`, `DisplayError`) is a French source or a `Loc.Token`,
  translated by its display (`Loc.ShowForeign`); a backend / SDK reason inside it is a `Loc.QuietToken`.
  Autoplay journals record French the same way (`Loc.ResolveSource`).
- Enforced by `.claude/tools/loc_guard.py` (hook: at each edit of a game `.cs`, and blocking at `git commit`): a French
  literal, or a worded literal handed to `.text =` / `new Label(` / a chat or error message, on a line without `Loc.` /
  `SetLoc`. Marks on the line: `// loc` (a game text translated where it is displayed), `// loc-ok` (no player reads it).
  `python .claude/tools/loc_guard.py --scan` audits the tree, `--test` checks the guard.
- **Spelling** (French and English): `.claude/tools/spell_guard.py` (hook, blocking at `git commit`) has Claude proofread
  every `texts.json` value the commit adds or changes (spelling, agreement, conjugation, accents, space before
  `: ; ! ?`). A fix changes the French key: change it where it is written (.cs, prefab FixedString, asset, scene) and
  in the table together. False positive: the exact text in `.claude/tools/spell_guard_ok.txt`. `--scan` audits the
  whole table (2026-11-26: 37 mistakes, e.g. "X à été soigné(e)", "Choissisez", "tout les").

## UI Toolkit gotchas

- Tablet = screen-space UITK → RenderTexture → uGUI `RawImage`. RT panels need `PanelInputConfiguration` on the EventSystem; presenters **clone** `PanelSettings`, never mutate the shared asset.
- Screen-space overlay over an RT tablet loses input at equal `sortingOrder` → raise the overlay's sorting order.
- The pause menu is above everything (own canvas, order 950) and freezes the game: a new key or mouse reader of the game
  returns early on `PauseMenuInput.GamePaused` (logged). Never close or toggle what is under the pause (Poyo, 2026-12-07).
  The open role book keeps the arrows too (`InputManager.ArrowRefusal`): they turned its pages and slid the tablet behind it.
  Escape always closes the open menu, whatever the game opens under it meanwhile (the night recap, 2026-12-22): only a
  window drawn over the menu keeps the key, by passing `_abovePause: true` to `AvatarCameraArbiter.SetOverlayOpen`.
- **The team's free camera** (`Avatars.FreeCamera`, Ctrl + Shift + F10, to film the cinematic; compiled in the Editor and playtest builds
  only) is a camera of its own: never move `Camera.main` for a shot, the day's cards hang under it and the chained cat floats where
  it looks from. It raises `PauseMenuInput.GamePaused` like the menu (a key reader that checks it is covered) and sends every overlay
  canvas to a display nobody has: a fade the world changes under (`DayTransitionBlack`) is let through in `ScreenInterfaceHider`.
- **Layering, back to front** (Poyo, 2026-12-16: a passive sheet « est devant rien »): 3D world → `ScreenUI` layer (screen-glued
  UI the scene camera draws after the world: night role sheet, day rows) → dark veil (FrostCamera) → `AboveBlur` (cards to
  pick) → tablet (PhoneCamera) → overlay canvases / screen UITK panels → pause (950) → tooltips (1000). The night parchment (« Vous vous éveillez / rendormez ») passes in front of all the
  gameplay (blur, cards to pick, tablet) but under the pause menu (Poyo, 2026-12-16: « Devant tout le gameplay… Pas le
  menu pause »). A screen-space UITK
  panel draws over every camera (blur, cards to pick, tablet): a passive panel goes to ScreenUI through a RenderTexture
  (`NightRoleSheetBackdrop`). A camera-glued world-space canvas at a low order is painted over by any transparent behind it
  (the vote candle's flame over the day cork): `ScreenUiLayer.Apply` it. `ScreenUiLayerTests` checks the passes.
- **The cards of a choice have their own light** (`PickerStage`, maquettes ecrans-choix v3): while `AboveBlurCamera` draws, every
  lamp of the room is off and one directional light is on. A lamp added near them does nothing; tune `PickerStage` instead.
- **The FrostCanvas veil is shared**: a choice darkens the game (`Background`), the anonymous letter blurs it (`LetterBackground`), and the
  chat and the night sheet read its alpha. The blurred picture (`_BackgroundBlurSource`) is only made while a `BackgroundBlurUser` is
  active: an image that shows it without one shows an old picture, or black.
- **A panel that asks what is drawn over it** (`NightRoleSheetBackdrop`) must skip itself: while a button is held Unity's `PanelRaycaster`
  answers with the panel that took the press, wherever the pointer is. The sheet hid itself from the release: hover fine, every click
  dropped, for ten days (2026-12-26). What the scene camera draws with the world is under it too. A click is proven by a virtual mouse
  held for several frames (`NightRoleSheetClickTests`), never by a call to the handler.
- **The written chat is always on screen, bottom left** (`ChatHud`, maquettes chat-ecrit v1 + v2, 2026-12-24): x 14 to 348,
  y 768 to 892 at 1600 × 900 is its corner, the only one no cat crosses by day (head up aside) and free at night and in the
  lobby. Nothing else goes there; `ChatHudWiringTests` holds its size. It is on ScreenUI like the night role sheet.
  Enter belongs to it: `ChatHud` takes the UI module's `submit` away, or Enter would also click the last button used.
  A private channel that closes while its sentence is open drops the sentence: it must never slip into « Général ».
- **A key or an object that opens the tablet calls `SmartphoneController.OpenOnTable`** (Wouh, 2026-12-19: always the table of
  suspicions). `TryOpenPanel` brings back the page it was put away on: the lobby's own page only.
- **A text field drops the keyboard on Enter and Escape before every `Update`** (the event system runs first): a key reader
  that asks « is he typing? » the same frame hears no. Keep last frame's answer (`PauseMenuInput._typingLastFrame`).
- State-screen roots: `pickingMode = Ignore`; block the world with a scrim child (mapping uGUI `blocksRaycasts` to root `Position` blocks the whole screen).
- USS transitions don't fire on elements recreated each rebuild → `experimental.animation.Start`.
- A `Label` used as a cell keeps `.unity-label` margin (~3px "box in a box") → `margin: 0`. Diagnose via resolved styles, not USS theory.
- A USS state class only works under a sheet that defines it: `cdp-is-collapsed` on a child of the old role card did
  nothing (no rule in its sheet), so a line meant for a few showed on every card. Scope the rule (`.role-book
  .cdp-is-collapsed`) in the screen's own sheet.
- In the player build, the main menu's screen-space overlay uGUI canvas drew OVER the UI Toolkit role book (book
  PanelSettings sort order 10 > canvas 0) and its buttons took the clicks: hide the menu's content while a full-screen
  UITK screen is open there (`MainMenu` + `RoleBookController.Opened/Closed`). Check it in a build, not the editor.
- A `*/` inside a USS comment (e.g. a path `Fonts/*/OFL.txt`) ends it early: the whole sheet is then ignored with
  no console error (the lobby tablet rendered unstyled). Never write `*/` in a comment.
- Faction colours come from `FactionDatabase` SO, never new USS tokens. UI visuals are placeholder and design-owned: don't invent palettes.

## 3D interaction

- **Everything on a card takes the room's light** (Poyo, 2026-12-18): an `Image` of a world-space card uses a lit material, never the default UI one (it stays bright in a dark room). `UI_LitImageShader_Transparent` and `UI_LitImageShader_Fade` both blend their edges since 2026-12-25 (the first one cut alpha at 0.5: jagged icons). An `Image` created by code gets the material too. Text in the room too: a TMP text uses its font's lit preset (`Assets/Art/Materials/TextLit/`, shader `Corruption/TMP_SDF-CardLit` = TMP's URP Lit + the card's day-row light), and its canvas sends TexCoord1, Normal and Tangent (without the normal it renders black or wrong). Exceptions on purpose: the tablet screen (it lights itself), smoke and fog, and the corruption/robot counters and the « Fin de tour » plank (outside every lamp, unreadable once lit; Poyo kept them unlit on maquettes icones-factions v5, X0, 2026-12-18).
- Board objects are driven entirely through `IPointer*` (no `OnMouse*`): cursor mode = `InputSystemUIInputModule` + `PhysicsRaycaster` on CameraBrain; embodied mode = `ReticleInteractor`. Mutually exclusive: the reticle clicks only while `Cursor.lockState` is really Locked (the UI module ignores a locked pointer); with a free cursor (unfocused window, autoplay) both clicked the same button, every click arrived twice.
- **A 3D clickable goes on layer `3DPhysical` (7).** The reticle's world ray (`_worldMask`) and CameraBrain's
  `PhysicsRaycaster` look at that layer only: a collider left on Default is never hovered nor clicked (the T23 cat vote
  read `reticle.refused no-target` for a whole playtest, 2026-10-29; guard: `SceneWiringGuardTests`). Any change to
  how a player clicks something (new clickable, layer, mask, reticle): run autoplay `real-input-actions`, the only
  check that clicks for real. Default autoplay votes and powers call the game directly and pass anyway.
- With a `PhysicsRaycaster` present, `IsPointerOverGameObject()` is true over 3D objects → useless as an "over UI" test.
- **A letter or digit key read from `Keyboard.current` fires while the player types** (chat, bug report): gate it on
  `DayScreenRows.IsTyping()` (an `InputAction` too: the lobby walk), and on `AvatarCameraArbiter.IsOverlayOpenBesides` when a window holding the cursor must
  stop it. Missed twice: push-to-talk V opened the mic, E played an emote per letter typed (report 2026-11-13).
- **By day the right side of the screen belongs to the cards** (`ScreenRowLayout`, maquettes infos-jour v1 P3 + C0, 2026-12-27): columns 366 px wide
  at most at 1600 x 900, on the whole height, the roles alone at the bottom between them and the chat. Nothing else goes there. The player's own
  card is always the first (top left): « Moi » has room above that one only. A card is brought out sideways, never upward: the line under
  the card above (« A voté ») would be covered.
- **What the day shows on the screen is lit where it was meant to stand** (`CardUiLitByDistance`, the same function in `UI_LitImageShader`,
  `UI_LitImageFogShader` and `TMP_SDF-CardLit`): two pools, the roles low in the middle and the cards on the right. Moved anywhere else, a card
  or a word loses up to half its light, with no error (2026-12-27): change the pools in the three graphs, and compare the brightness before / after.
- **The end of the day changes everything in one frame** (`AvatarCameraArbiter`: the cats, the black surroundings, the view): the live view can not
  fade to black, it showed the grey empty room (2026-12-27). `DayTableTransition.TakePicture` renders the day once into a texture, on
  `CameraModeChannel.OnSeatedFirstPersonEnding` (before anything changes), and that picture fades. A rendering effect that skips the cameras
  filming into a texture goes out at the first picture of the fade (`_LampAirInPicture`). Scenario `night-falls`.
- **A card at the edge of the screen is seen from the side**: what stands out of it (`CardEffectTechnoBeacon`) leans over the next card; turn it
  toward the camera while `inScreenRow`. Its bubble opens on its left (`CardMarksTooltip`): there is no room above the first line.
- **The day's rows of cards hang under the rendering camera** (`DayScreenRows`, Default layer). A cast or a check around
  the camera hits them wherever it moves: skip colliders under `Camera.main` (the emote orbit walked into the cat's
  head, 2026-11-13). Turning the head moves those cards through the room while they stay put on screen, and a card
  lifts where it lies under the pointer: « has this card left its place? » is `CardOwnMotion`, never a speed read in the
  world (« Moi » faded at each look around and each hover, 2026-12-26).
- **Cat materials are on `Corruption/Cat Toon`**, set by `CatToonLook` (`Tools > Cat Cosmetics > Apply toon look`). A new
  cat material made by hand or by an import stays on another shader: old look, no glow, and no emote dither fade. Add
  it to `CatToonLook`'s table (`CatToonLookTests` fails otherwise). Its flat half is lit by the game only: an unlit cat
  shows only its glowing parts.
- **A mesh asset made by a tool is written as a file, then imported (`CatSkinCloser.Save`), never copied into the existing one
  (`EditorUtility.CopySerialized`)**: a player built by that same editor lost the bone weights (invisible arms, fur left in the air), and
  the editor showed nothing wrong. A new part of the cat is judged in a build: scenario `cat-necks` (2026-12-26).
- **A card's 3D chains** (`CardChains`, 2026-12-27) wait for the moment the cat holds the card (`HoldChains` → `WindChains` →
  `FinishChains`): `Character.isChained` comes seconds before it. A new way of showing a chaining calls the three. They light
  themselves a little (`Corruption/Card Chain`, `_CardUiLit`): the game has no reflections, a metal on a card is black at night
  and in the day's row under URP's Lit. Their shape is an asset (`Tools > Chains > Rebuild the card's chains`).
- **What the chained cat holds must have room to turn over**: half a card's width swings back into its head
  (`ChainRevealTimeline.CardForward`). Nearer to the eye, it is made smaller by as much, or it grows on screen.
- **Something long to build for a moment everyone watches is built before it** (`CatChains.Prepare`, on the replicated chaining
  list): done as the cat rose, it froze the picture and cut the voices. Logs: `chain.prepared`, `chain.built-at-once` (too late).
- **A new renderer on the cat needs the day lamp's layer** on `PlayerAvatar` (`DayLampTests` fails otherwise) and its name in
  `CatCosmeticsAssetBuilder.FurRenderers` when it wears the fur.
- **The day's floor and the lamp have their own rendering layer** (`DayLamp.CircleLayer`, « Light Layer 1 »): the seated floor
  carries that layer only, the cats and their chairs both. A new light that must reach the floor by day (a candle, a
  flash) needs « Light Layer 1 » in its Rendering Layers, or it lights everything but the floor, with no error.
- **`MainLight.intensity` has one writer, `LightManager`** (`CandleShare`, `LampShare`): the vote candle and the lamp of the
  player's turn both lower it. A script that writes it directly is undone, or undoes them, with no error.
- **`Prop_Table.png` is a sheet of unwrapped pieces** (frames, holes, a light border): on any other mesh it draws squares. A
  round or generated top uses `DaySkipTable_Wood.png`, clean boards that tile (`tools/maquettes/jolie-lumiere/work/bois.py`).
- **`SystemInfo.graphicsMemorySize` does not tell a weak card**: an integrated one announces the PC's memory (a tester's Intel UHD
  says 3.9 GB and plays at 7 images a second). A costly effect follows the speed the game really runs at (`LampAir.Watch`);
  the testers' cards and speeds are in the logs (`python tools/logs/logs.py grep gpuMb`, `grep perf.sample`).
- **Three picture levels, three URP assets, three renderers** (`ImageQuality`: `PC`, `PC Normal`, `PC Light` in Quality Settings, chosen
  from the card's name then the real speed, or by the player in Options, Affichage). A renderer feature added or tuned on `PC_Renderer`
  only disappears or changes at the two others: do it on the three (`ImageQualityTests` compares them, ambient occlusion aside).
- **URP's antialiasing does nothing useful under our camera stack**: FXAA never runs, TAA is refused, SMAA and the MSAA average come
  before the tonemapping (the lit fur stayed cut in stairs). `LateAntialiasingFeature` smooths the finished picture instead.
- **A picture shown in the room needs mipmaps** (cards, portraits, marks: 1024 at most, trilinear, bias −0.6). A sprite imports without
  them: drawn ten times smaller than its file, it sparkles, with no error.
- **A card lying flat right under a lamp casts no shadow to its side.** The thin one it shows is `CardTableShadow`: a body never drawn,
  only cast, a little to the right and below (Poyo, maquettes reglages-graphiques v1, R1 + O1: same light, cards flat).
- Animating the scale of a non-convex `MeshCollider` re-cooks it every frame → raycast dropouts. Put the collider on an unscaled parent or use a primitive.
- **A power object that plays its power on a card (`PowerObjectActor`) holds what the player learns until it gets there**: call
  `Power.PlayAct` BEFORE the ServerRpc (on the host the answer comes back inside the call, the card would turn at once). It holds
  the local knowledge slices, the card marks, the verdict and the server's chat line; a new way of showing a power's result must
  wait too (`verdictHeldUntil`, `GameInfoRevealer.HoldKnowledge`), or it spoils the animation with no error.
  All of it on that player's screen only (Poyo, 2026-12-25): the server is told nothing and waits for nothing. What shows « my
  turn » (lamp, candle, parchment, fog, plank) reads `Character.LooksAwake`; a rule reads `isAwakened`, never the other.
  Its sounds are `PowerActTimeline.Cues`, one FMOD event per moment. An object that only waits on the table makes **no** noise
  (Poyo, 2026-12-25: a sound in the background while nobody does anything is a nuisance): idle sounds need `State.InUse`.
- **A bubble beside a 3D object that moves by itself goes up and down with it** (the corruptors, Poyo, 2026-12-26): give its
  `HoverTooltipComponent` a `StillBox`. A power object takes the box of its click copy (`PowerBarObject3D.KeepTooltipStill`), so the
  prefab's `BoxCollider` must cover everywhere the object goes while it waits (`PowerObjectActorTests`).
- **A power object is not always a child of the bar**: the Messager's stands on the shelf of the small table (`InkCallPhone.Dock`).
  Look one up with `PowersBar.GetPowerBarObject`, never through the bar's children: the phone is missed with no error.
- **The anonymous letter is written on a sheet, not in a panel** (`FX/Letter/LetterWriting`, maquettes message-anonyme v1, 2026-12-26): the
  envelope and the sheet are meshes on `AboveBlur`, laid out in the mockup's pixels (`LetterStageView`: depth is squeezed, or the night's
  70 degree camera swells whatever comes towards it), lit by their own shader. The field on the canvas only takes the keyboard: its text is
  hidden by a CanvasGroup and drawn into the paper (`LetterInk`), so a change of its font, size or place shows on the sheet, never on screen.
- **A `FixedString512Bytes` holds 509 bytes of text**, not 512 (`UTF8MaxLengthInBytes`): a longer string throws at the conversion, in the RPC
  call. Limit what the player types (`AnonymousLetter.Cut`), in bytes: an accent is two.
- **Anything added under a power object's prefab is outlined, coated in slime, hovered and cloned as a collider.** Particles and
  ghosts live outside it (`ActParticles.Create`); a part that must stay dry has `NotCoated`, one that flies off `OutlineIgnore`.
- **The UI raycast ranks canvases by sorting order before distance.** A world-space canvas BEHIND a card with a higher order takes the cursor's and the seated reticle's hover / click (the characters bar's portraits at order 0 over cards at −1: looking at the top of a far card hovered a portrait, 2026-10-08). Keep world-space interactables that can sit behind cards at an order ≤ the cards' (−1); equal orders fall back to distance.
- **A card's vote line ("N'a pas voté", `Card.prefab` VoteCanvas) draws at sorting order −100**, before the card faces (−1 / 0), so it slides out from behind them. Anything drawn *under* the day rows (`DayRowShadows` at −110) must sort below −100, or it blacks the vote lines out with no error (2026-12-16).
- **A shadow or a backdrop under see-through UI follows its shape, never its box**: under an icon and a number on nothing
  (the day's counters), a dark rectangle passes unseen on black, then reads as an opaque black box once the room is lit
  (2026-12-23). `ShapeShadow` bakes the shape's own shadow; `SoftShadowGraphic` is for opaque boxes (a card's body, the cork).
  Both draw the one shadow of the day rows, `DayRowShadows.Layers` + `Grow` (Poyo: never a different one per element).
  Same trap on the cards (2026-12-26): their box took in "Moi" and the vote line, so the shadow follows the body alone and those words have
  their own veil. A strength chosen on the black room is checked again looking down at the lit floor.
- **`CanvasRenderer.GetMesh()` gives a mesh with no vertex buffer**: `DrawMesh` with it draws nothing and says nothing.
  Copy its vertices, colours, UVs and triangles into a mesh of your own first (`ShapeShadow.Drawable`).
- **The characters bar's portraits are nested canvases** (`CharacterBarObject`: `overrideSorting`, order −1). A graphic
  added to the bar's own canvas ties with them and may draw OVER them (the day cork backdrop hid every portrait,
  2026-10-28): give anything drawn behind the portraits its own nested canvas at a lower order (`DayScreenRows`: −2).
- **The roles' board is drawn by `RoleBoard`** (`Board/UI/CharacterBar`, maquettes barre-roles v1, F1 + P2 + T0): prints placed by `RoleBoardLayout` (no
  layout group: `RoleBoardTests` checks the bar lies exactly on the cork), badges and threads on their own canvas at order 0, the light of the awake
  role at −2. A hovered print goes to order 1, or its own thread crosses it. Its pictures come from `tools/maquettes/barre-roles/pieces.py`.
- **A hover that moves something toward the camera is a share of the way, never metres**: the board is 14 m away at night and 2 m by day, a lift of
  9 m sent the portrait behind the camera all day long, with no error (`CharactersBarObject.LiftedPose`, 2026-12-27). What is drawn on the board but
  must stay on a lifted print is placed where the eye sees it (`RoleBoard.SeenOnBoard`).
- **A portrait put in a box of another shape is squashed, with no error** (`Image` without `preserveAspect`): a square comes from
  `PortraitTable.GetSquare`, cut around the face (`faces`: one line per new portrait, else it is cut at its top).
- **A card's root is driven by its `TransformCompositorComponent`**: every frame it composes the layers (Transform, Hover,
  Flip, Punch) into the root's local transform, and folds any outside change of the root back into the Transform layer.
  A tween on the root fights it (the T23 screen row stacked every card at the centre, back side out). Move a card through
  its Transform layer only; after a `SetParent` call `ApplyComposedTransform()` before tweening; put a size on the PARENT
  (the flip lifts a card 4 parent units, so it must keep the table's proportions).
- **A dealt card's Transform layer is at its place before the card is**: they wait stacked in the middle of the table
  until the deal, and the first night starts as they leave. To measure the table, wait for `BoardManager.CardsAtRest()`
  (reads the card itself): the vote candle measured a free table and stood on a card at 14 seats, T33.
- **Board card layout values are measured, never guessed** (`CardLayout.GridFor`). Free band of the top view at 1600 × 900: z ≈ +9.8 (characters bar) to −13.6 (bottom HUD / skip button); a hovered card grows ~1.1× and its vote count text slides to 6.89 × scale under the card's centre. Each guess so far hid something (V3 spacing 10.3: near-line panels under the bottom HUD at 12 seats). Measured straight down: the camera leans since 2026-12-27 (next rule). Any change: `CardLayoutTests` constraints, then `tools/autoplay/sweep_card_visibility.py` (every size, PASS with `--effects-see-through`); it measures the first vote, the day's rows: for the night, look at each size's `verdict` captures of the same runs.
- **The night camera (`TopBoardCamera`) is leaned to 78° and still; its angle never changes alone.** Placed with it in GameScene:
  `CorruptionInfo` / `RobotInfo` / `SkipButton` (face the camera, over the table or its near edge hides them), `RolePickerCenter`
  and `PinnedPicker` (the fan is laid out flat by `RoleFanLayout`, turned by `RoleFanFrame`), `PinnedCardLight`, `CharactersBar`
  + `DetectiveWall` (same move, same factor), `AnonymousMessageStation` (`_nightSize`). `NightCameraTests` breaks if one is left behind.

## Code organization

| Adding… | Where |
|---|---|
| Game phase | `GameLogic/GameStates/<Name>State.cs` |
| Power | `Characters/Powers/P<Name>.cs` (prefix `P`) + `XDecision` in Domain |
| Role | `RoleID` entry + `RoleDataObject` SO under `Assets/ScriptableObjects/` |
| Victory condition | `Characters/WinningConditions/` |
| Tunable constant | `GameValues.cs` |
| URP feature | `Rendering/` (`Game.Rendering` asmdef, never `Game`) |
| Spike / harness scene | `Assets/Scenes/Spikes/` |

- `Game` never references `Game.Editor` / `Game.Rendering` (breaks player build only in CI). Editor-only packages never referenced from runtime asmdefs.
- `UNITY_INCLUDE_TESTS` ≠ `UNITY_EDITOR`; expose internals via `InternalsVisibleTo`, never by widening to `public`.
- ScriptableObjects are read-only at runtime (Editor persists mutations to disk) → `Instantiate(so)` for mutable copies.
- Domain reload may be disabled: mutable statics reset via `[RuntimeInitializeOnLoadMethod(SubsystemRegistration)]`.
- Legacy scenes `(old)MenuScene`, `GameScene_backup`: not loaded, don't extend.

## Testing

- Start in EditMode (Domain POCO + NSubstitute). PlayMode only for NGO/frame loop. Bug with a subtle root cause → red-first regression test.
- **New `.cs` files (tests especially): create via Unity** (`unity command create_script`). A file written from disk can sit in the AssetDatabase yet be excluded from compilation: 0 errors, tests in no suite.
- 2-NM fixture (`MultiClientGameFixture`): network tests always run on **UTP loopback**, never Steam. `IsOwner` is false on client replicas, so drive owner assertions from the host. `ClientCm.GetCharacter` returns the **host** object; the real client replica is `ClientNm.SpawnManager.SpawnedObjects[netId].GetComponent<Character>()`. The real prod `NetworkBehaviour` can be spawned in both NMs via `BuildExtraNetworkPrefabs`.
- `TestStaticReset.ResetAll` is opt-in, not automatic (auto-reset broke leak-dependent tests; resetting only at Desingleton teardown gives a false green).
- **A sound is checked by listening to what the game plays, not by its numbers on the way.** The voice « saturated »
  for a month and five fixes (2026-11-14 → 2026-12-15) while every log said it was clean: it was measured before
  `VoicePlayback`, which wrote it one byte off (PCM16 → white noise). Scenario `voice-sound` records the mixer
  (`-autoplay-voice-record`) and `tools/voice/heard.py` judges the file; replay it after any change to the voice.
- **A proof shown to Poyo (a sound, a video) is judged by a program first, against what went in.** The page of the
  noise fix cut every 2 s: the probe let go of the key 1 s out of 3 and nothing compared the sentence heard with the
  sentence sent (« ça coupe », 2026-12-15). `heard.py --source` now follows it on the waveform and fails on one cut
  of 12 ms; a bench that adds its own defect hides the game's real ones (a hole of 96 ms was under it).
- **A voice chain is judged on every situation, against what was said** (`tools/voice/lab.py`, README there): one
  clean game on one microphone hid a gate that swallowed the soft consonants, a microphone reopened at each press
  (0.2 s of frozen game on a Realtek card) and a click at each end of sentence (2026-12-17). Run the lab after any
  change to the voice; a new kind of microphone, line or setting is a new line in its `CASES`.
- A voice lives on three clocks (the microphone, the frames of two PCs, the mixer): anything measured in frames
  (`Update`) freezes with a frame. Keep a lead on the mixer that follows the cuts (`VoiceRingCursor`), never throw
  away voice that is only late, and log each cut (`voice.cut`).
- **A byte count of PCM is counted in samples, never worked out from seconds in `float`**: `(int)(96000 * 0.08f)` is
  7679 here, an odd offset in a PCM16 buffer. Count samples (`(int)Math.Round(rate * seconds)`) then multiply by the
  sample size (`VoiceRingCursor.ForSeconds`).
- A fake of a third-party SDK (Steam, FMOD, Relay) must enforce the real API's contract, not just record: the voice
  fake read nothing and decoded anything, so tests stayed green while every Steam packet failed to decode (several
  `GetVoice` reads glued into one packet, playtest 2026-10-31). Write down the contract on the interface
  (`IVoiceCodec.ReadCaptured`: one read = one packet) and make the fake fail when it is broken.
- A test `Role` (or a Character's default role) without `factionType` is an **Anomaly** (enum 0): it is always
  corrupted, cannot be healed and does not count for the Anomalies' win (`CorruptionRules`). A test that corrupts,
  heals or checks `WAnomalyCorruption` gives its players `factionType = FactionType.chosen`.
- After tests in a headless editor, commit by path, never `git add -A Assets`: the editor rewrites dynamic font
  atlases (`*SDF.asset`) and deletes `AddressableAssetsData/link.xml` on its own.
- Never `WaitForSeconds` / real-time waits in tests. PlayMode flake: port 7777 bind.
- CI test runner is off (`unity-tests.yml` `if: false`) → run tests locally before a PR.
- Claude never enters Play mode or builds a player: verify via tests + console; playtests are Poyo's.

## Gameplay truths (design-owned, don't "fix")

- Wake-up is sequential (`awakeningOrder`), so heal/corrupt never race; there is no victory tie-break.
- Mage auto-skip after its 2 powers is by design.
- « Lié par l'encre » is a phone call at night (Wouh, 2026-12-25): it rings 20 s, the player called picks up or not, and is not told who
  calls before. The link (channel, voice, marks) is made at the pick up, never at the click of the Messager (`InkCall`, `PBoundByInk`).
  Its FMOD event `PhoneRing` is ONE ring, started again by the code at each `PhoneBell.Period` (1.9 s): a new take must last just that.
- A stolen copy leaves the board the frame it is spent, and everything it holds with it. A copied power with something still going on
  (that call) overrides `Power.KeepsSpentCopy` and despawns itself when it is over.
- Every player or role choice has a back, except a step whose mere opening reveals hidden state (Luma's « who holds it? »): each `Start*Selection` call sets `backAllowed` (`.claude/rules/selection-back.md`, `SelectionBackGuardTests`).
- By day the vote is skipped on the button in the middle of the circle (`DaySkipTable`, T27); at night the board's button is sleep only.
