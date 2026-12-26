#!/usr/bin/env bash
# Corruption du Portail wrapper around the autoplay package CLI (Tools~/unityctl.sh of com.unpseudo.autoplay, found by
# autoplay-tool.sh: a local clone in Packages/ or the read-only Library/PackageCache copy).
# Adds the project's guarded settings (FMOD settings included) and keeps `tools/autoplay/unityctl.sh <cmd>` working.
# `build` is the project's own (CdpBuild.BuildAutoplay): the playtest logs (GameLog) are compiled in, every autoplay
# process writes them to its local log (read with `python tools/logs/logs.py --local …`), marked autoplay.
#   AUTOPLAY_VISUAL_PICKER=1  -> real card picker on screen + capture bursts (game option -autoplay-visual-picker)
#   AUTOPLAY_LOGS=online      -> also upload the GameLog lines to Firestore (same quota as the testers: on demand only)
ROOT="$(cd "$(dirname "$0")/../.." && (pwd -W 2>/dev/null || pwd))"
export AUTOPLAY_PROJECT="$ROOT"
export AUTOPLAY_GUARDED_FILES="Assets/Plugins/FMOD/Resources/FMODStudioSettings.asset ProjectSettings/ProjectSettings.asset ProjectSettings/GraphicsSettings.asset Assets/Settings/PC_RPAsset.asset"
export AUTOPLAY_ARGS="${AUTOPLAY_ARGS:-} ${AUTOPLAY_VISUAL_PICKER:+-autoplay-visual-picker}"
[ "${AUTOPLAY_LOGS:-}" = online ] && AUTOPLAY_ARGS="$AUTOPLAY_ARGS -playtest-logs-upload"

if [ "${1:-}" = "build" ]; then
  # Same guard as the package's build: an editor that ran with a broken script mapping can re-save gutted settings.
  # shellcheck disable=SC2086
  if ! git -C "$ROOT" diff --ignore-cr-at-eol --quiet -- $AUTOPLAY_GUARDED_FILES; then
    echo "guarded settings differ from git — restore them (git checkout) before building:" >&2
    # shellcheck disable=SC2086
    git -C "$ROOT" diff --ignore-cr-at-eol --stat -- $AUTOPLAY_GUARDED_FILES >&2
    exit 4
  fi
  # AUTOPLAY_STEAM=1 -> Steam flavor (CDP_STEAM) in Builds/AutoplaySteam/, for the steam-list scenarios.
  if [ "${AUTOPLAY_STEAM:-}" = 1 ]; then method=BuildAutoplaySteam; out=AutoplaySteam; else method=BuildAutoplay; out=Autoplay; fi
  result="$ROOT/Builds/$out/build-result.json"
  rm -f "$result"
  # The code this build is made of, copied into every run as build.txt: a capture always says what it shows.
  mkdir -p "$ROOT/Builds/$out"
  { echo "commit $(git -C "$ROOT" rev-parse --short HEAD) $(git -C "$ROOT" log -1 --format=%s)"
    echo "branch $(git -C "$ROOT" rev-parse --abbrev-ref HEAD)"
    echo "uncommitted $(git -C "$ROOT" status --porcelain -- Assets Packages ProjectSettings | wc -l | tr -d ' ') files"
    echo "built $(date '+%Y-%m-%d %H:%M')"; } > "$ROOT/Builds/$out/build-commit.txt"
  # A busy editor (heavy CPU elsewhere, a scene loading) answers "Main thread operation timed out after 5000ms", and the
  # delayCall is then queued or lost (lost twice on 2026-12-25: the script waited 30 min for a build nobody had started).
  # Asked again until it says "queued"; the token makes a second ask harmless. Any other failure is fatal and said.
  token="build-$(date +%s)"
  ask='if (UnityEditor.SessionState.GetString("autoplay.build", "") != "'"$token"'") { UnityEditor.SessionState.SetString("autoplay.build", "'"$token"'"); UnityEditor.EditorApplication.delayCall += CdpBuild.'"$method"'; } return "queued";'
  # An editor already building answers nothing: its log says so (2026-12-26: a loaded PC, the script gave up on a build in progress).
  log="$ROOT/Logs/batch-editor.log"; from=$(( $(wc -c < "$log" 2>/dev/null || echo 0) + 1 ))
  for try in $(seq 1 12); do
    queued=$(UNITY_NO_BANNER=1 unity command --project-path "$ROOT" eval --result-only --code "$ask" 2>&1) && break
    if ! echo "$queued" | grep -q "timed out"; then
      echo "build: could not queue the build in the editor:" >&2; echo "$queued" >&2
      exit 3
    fi
    [ "$try" = 1 ] && echo "build: the editor is busy; asking again until it takes the build" >&2
    sleep 5
    [ -f "$result" ] && break
    if tail -c +"$from" "$log" 2>/dev/null | grep -q "CdpBuild:$method"; then
      echo "build: the editor is building (it stopped answering meanwhile)" >&2; queued='"queued"'; break
    fi
  done
  if [ ! -f "$result" ] && ! echo "$queued" | grep -q '"queued"'; then
    echo "build: the editor never took the build (busy for over a minute)" >&2; exit 3
  fi
  for _ in $(seq 1 360); do  # 30 min
    [ -f "$result" ] && break
    sleep 5
  done
  [ -f "$result" ] || { echo "build: no result after 30 min (see the editor log)" >&2; exit 5; }
  cat "$result"; echo
  grep -q '"result":"Succeeded"' "$result"
  exit $?
fi

# A run plays the last build: a script changed since then would silently not be in it (2026-11-21, a new lever ignored
# by a filmed run). Refuse, unless AUTOPLAY_STALE_OK=1 (a run meant to replay the old build).
case "${1:-}" in play-build|play-net)
  if [ "${AUTOPLAY_STEAM:-}" = 1 ]; then out=AutoplaySteam; else out=Autoplay; fi
  stamp="$ROOT/Builds/$out/build-result.json"
  stale=""
  if [ -f "$stamp" ]; then
    # A rebase or a pull rewrites the files it brings, so they count as newer too (2026-12-16: a capture of a build made
    # before a merged fix was shown as « Dev » and taken for a bug of that fix).
    stale=$(find "$ROOT/Assets" -type f -newer "$stamp" -regex '.*\.\(cs\|unity\|prefab\|shader\|uss\|uxml\)' -print 2>/dev/null | head -5)
  fi
  if [ -n "$stale" ] && [ "${AUTOPLAY_STALE_OK:-}" != 1 ]; then
    echo "stale build: files changed since Builds/$out was built — run 'tools/autoplay/unityctl.sh build' first" >&2
    echo "(AUTOPLAY_STALE_OK=1 to play the old build anyway: the run is then marked BUILD-STALE.txt). Newer:" >&2
    echo "$stale" >&2
    exit 6
  fi
  mark="$ROOT/Builds/$out/.run-start"; touch "$mark"
  bash "$ROOT/tools/autoplay/autoplay-tool.sh" unityctl.sh "$@"; code=$?
  # Every run says which code it plays (build.txt), and BUILD-STALE.txt when an old build was replayed on purpose.
  for run in $(find "$ROOT/AutoplayRuns" -mindepth 1 -maxdepth 2 -type d -newer "$mark" 2>/dev/null); do
    [ -f "$ROOT/Builds/$out/build-commit.txt" ] && cp "$ROOT/Builds/$out/build-commit.txt" "$run/build.txt"
    if [ -n "$stale" ]; then
      { echo "OLD BUILD: this run plays a build older than the checkout (AUTOPLAY_STALE_OK=1)."
        echo "Its captures do NOT show the current code: never present them as the current branch or Dev."
        echo "Checkout at run: $(git -C "$ROOT" rev-parse --short HEAD) $(git -C "$ROOT" log -1 --format=%s)"
        echo "Files newer than the build (first ones):"; echo "$stale"; } > "$run/BUILD-STALE.txt"
    fi
  done
  [ -n "$stale" ] && echo "run marked BUILD-STALE.txt: its captures show the old build, not the checkout" >&2
  exit $code
;; esac

exec bash "$ROOT/tools/autoplay/autoplay-tool.sh" unityctl.sh "$@"
