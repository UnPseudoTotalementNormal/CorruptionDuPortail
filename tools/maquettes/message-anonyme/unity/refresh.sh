#!/usr/bin/env bash
# Takes the changed files in, waits for the compilation, prints what is wrong (C#, shader, compute).
export UNITY_NO_BANNER=1
P="$(cd "$(dirname "$0")/../../../.." && pwd -W)"; L="$P/Logs/batch-editor.log"; from=$(wc -c < "$L")
unity command --project-path "$P" eval --code 'UnityEditor.AssetDatabase.Refresh(); return "ok";' --result-only >/dev/null 2>&1
sleep 1
for i in $(seq 1 70); do r=$(unity command --project-path "$P" editor_status --result-only 2>/dev/null | tr -d '\n'); case "$r" in *'"compiling": false'*) case "$r" in *'"ready"'*) break;; esac;; esac; sleep 1; done
tail -c +$((from + 1)) "$L" | grep -E "error CS|Shader error|error X|Compute shader|kernel .* (is|not)|warning X|: error" | sort -u | head -20
echo "done"
