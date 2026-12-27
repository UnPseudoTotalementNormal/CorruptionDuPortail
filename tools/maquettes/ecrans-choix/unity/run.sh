#!/usr/bin/env bash
# run.sh <Type.Method> ['[json args]'] : runs one entry of Choix.cs in this checkout's own headless editor.
export UNITY_NO_BANNER=1
H="$(cd "$(dirname "$0")" && pwd -W)"; W="$(cd "$H/../../../.." && pwd -W)"
ARGS=(); [ -n "$2" ] && ARGS=(--args "$2")
unity command --project-path "$W" run_script --file "$H/Choix.cs" --entry "$1" "${ARGS[@]}" --timeout_ms "${T:-110000}" --timeout $(( ${T:-110000} / 1000 + 10 )) --result-only 2>&1 | python "$H/../../jolie-lumiere/unity/merge.py" --show
