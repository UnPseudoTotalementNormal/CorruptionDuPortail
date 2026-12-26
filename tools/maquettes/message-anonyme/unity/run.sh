#!/usr/bin/env bash
# run.sh <Type.Method> ['[json args]'] : compiles every .cs of this folder in memory, runs one entry in this checkout's own headless editor.
export UNITY_NO_BANNER=1
H="$(cd "$(dirname "$0")" && pwd -W)"; W="$(cd "$H/../../../.." && pwd -W)"
PY="${PY:-python}" # with numpy, Pillow (and OpenCV for the films)
"$PY" "$H/../../jolie-lumiere/unity/merge.py" "$H" "$W/Temp/LetterStudio.cs" || exit 1
ARGS=(); [ -n "$2" ] && ARGS=(--args "$2")
unity command --project-path "$W" run_script --file "$W/Temp/LetterStudio.cs" --entry "$1" "${ARGS[@]}" --timeout_ms "${T:-110000}" --timeout $(( ${T:-110000} / 1000 + 10 )) --result-only 2>&1 | "$PY" "$H/../../jolie-lumiere/unity/merge.py" --show
