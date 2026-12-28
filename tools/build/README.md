# Local CI (no GitHub Actions)

`local_ci.py` does on this PC what the GitHub Actions workflows did (Actions was blocked by a GitHub billing lock,
2026-11-07), with the same Discord messages, field for field. One loop (`watch`, every 2 min) for all of them:

| Workflow (now `workflow_dispatch` only) | Local job |
|---|---|
| `Build.yml` | each new `origin/Main` head: Relay + Steam Windows builds and a Steam Mac build, below |
| `DevPush.yml` | each new `origin/Dev` head: « ⚠️ Push direct sur Dev » (webhook Dev), the pushed commits, compare link. Their messages (squashed PRs included) follow the same rule as a Dev → Main PR title: only the game, never « autonomy » or how the work was done (Poyo, 2026-12-10) |
| `DevPROpened.yml` | each new PR into Dev (GitHub API through `gh`): « 📥 Nouvelle PR », its commits |
| `DevMergeNotif.yml` | each PR into Dev merged: « ✅ PR mergée », author and merger |
| `fmod-sync.yml` | a Dev push or PR head touching `FMODProject/`, `Assets/FMODBanks/`, `tools/fmod/banks.py`: `banks.py diff` on that commit (`git archive`, no checkout), result as a commit status |
| `unity-tests.yml` | was already off (`if: false`): nothing |

The build runs in its own process, so notifications keep flowing during a build.

## Builds

| Step | How |
|---|---|
| Trigger | `watch` polls `origin/Main` every 2 min (started at logon by `CdP Local CI.cmd` in the Startup folder) |
| « 🔨 Builds démarrées » | webhook **Dev** (#dev), author = commit author, full commit message (for a Dev → Main PR merged with `--merge`: « Merge pull request #n » + the PR title, shown as is). The title of a Dev → Main PR talks only about the game: never how the work was done (autonomy run, sessions, AI, votes, branches, items left out). Poyo, 2026-12-09: « c'est interne ça » |
| Builds | Unity in batchmode, `CdpBuild.BuildFromCommandLine -cdpFlavor relay\|steam -cdpLogs on -buildVersion 0.0.<commits>` (the version game-ci used), in its own checkout `<repo>-ci` (detached worktree, its Library kept between builds), below normal priority |
| Broken shaders | `BuildShaderGuard` (called by `CdpBuild.Build`, so autoplay builds too): before the player, every shader that did not import is imported again, and the build stops if one is still broken; after it, any shader error stops it. Unity itself says « Succeeded »: in b41 (2026-12-27) the PC ran out of memory (« Le fichier de pagination est insuffisant »), the shader compiler crashed on `CardChain.shader` and both Windows zips went out with magenta chains. A flavor stopped this way is a failed flavor (exit 1, nothing uploaded): look for `[BUILD]` in its log, free some memory, then `local_ci.py build` |
| Files | zips `CorruptionDuPortail_b<n>.zip` / `CorruptionDuPortail_Steam_b<n>.zip` (inside: `StandaloneWindows64/`, like the old artifact) / `CorruptionDuPortail_Steam_Mac_b<n>.zip` (inside: `StandaloneOSX/<name>.app`, Unix exec bits set by the zip writer, unsigned: testers run `xattr -cr` once; needs Unity's Mac Build Support (Mono) module) on Google Drive, `Corruption du Portail - Builds/b<n>/`, shared by link; Unity logs in `b<n>/logs/` |
| Public check | each zip is then downloaded without an account: Google Drive hides a zip it flags as malware from everyone but its owner, silently (b37 and b38, 2026-12-18: `Booleans.dll`, a 58-line assembly, caught by Bitdefender's generic `MSILHeracles`; its code now lives in `Game`). A blocked zip counts as a failed flavor (« bloquée par Google Drive ») and keeps the old minimum version. Google also warns the account after such uploads: find the detected file (Jotti, `virusscan.jotti.org`, 12 engines) before the next build, then « Demander un examen » from the Drive mail |
| Changelog | `claude -p` (Opus), then `codex exec`, then `gemini -p`, with `.github/changelog-prompt.md`, commits since the last successful build |
| « ✅ Builds réussies » / « ⚠️ n builds sur 3 » | webhook **Builder** (#builds), download links = Drive |
| « ❌ Builds échouées » | webhook **Dev**, link = the build's Drive folder (logs) |
| Sounds waiting for Wouh | `tools/sound/drive.py push` each time the FMOD project changes on Dev, tried again after 30 min if it fails (`sounds drive` in `local_ci.log`) |
| Cleanup | the 3 newest builds stay on Drive, older ones deleted (not trashed) |
| Anti-crack | once all 3 builds are out, Firestore `config/version` (`minVersion`) is raised to this build's version: every older build stops at its next launch (`MinimumVersionCheck.cs`, blocked too when the minimum cannot be read). A failed flavor keeps the old minimum. Admin write with `gcloud auth print-access-token` |

Commands: `python tools/build/local_ci.py watch | build [sha] | status | install | min-version [version]` (show, or set by
hand, e.g. to undo a raise).
State and logs: `%LOCALAPPDATA%\CdpLocalCI\` (`state.json`: last build number, last successful sha; `local_ci.log`;
`logs/b<n>-<flavor>.log`).

Setup (done once on Poyo's PC, 2026-11-09):
- `.env` (gitignored): `DISCORD_DEV_WEBHOOK`, `DISCORD_BUILD_WEBHOOK` (the webhooks « Dev » and « Builder » of the
  workflow, read through the bot: `GET /guilds/{id}/webhooks`).
- rclone remote `gdrive-sons` (account azertizeryt@gmail.com, scope `drive.file`), the game's own Google client since
  2026-12-26, shared with the sounds: how to set it up again is in `tools/sound/README.md`. It writes in the same
  « Corruption du Portail - Builds » folder as before, reached by its id. The old remote `gdrive` (rclone's shared
  client, overloaded and retired during 2026) only prunes b40 and older, which no other client can see; if it dies
  before, delete them by hand on the Drive (`NOT pruned` / `not listed` in `local_ci.log`).
- `python tools/build/local_ci.py install`: starts the watcher with the PC's own Python (`pythonw`, not a venv)
  and puts `CdP Local CI.cmd` in the Startup folder (an ONLOGON scheduled task needs admin rights).

The PC must be on (and logged in) for a build to happen; a push while it is off is built at the next start.
`Build.yml` only runs by hand now (`workflow_dispatch`), so the two never post twice.
