#!/usr/bin/env bash
# shots.sh <page> <out folder> <name>=<query>[@WxH] … : captures of the mockup page in a headless Chrome, several at a time.
E="/c/Program Files/Google/Chrome/Application/chrome.exe"
PAGE="$1"; OUT="$(cygpath -m "$2")"; shift 2; mkdir -p "$OUT"
one() {
  local name="${1%%=*}" rest="${1#*=}" size="1600,900"
  case "$rest" in *@*) size="${rest##*@}"; size="${size/x/,}"; rest="${rest%@*}";; esac
  "$E" --headless=new --user-data-dir="$OUT/.edge_$name" --hide-scrollbars --mute-audio --force-device-scale-factor=1 --window-size="$size" \
    --timeout="${WAIT:-9000}" --screenshot="$OUT/$name.png" "http://127.0.0.1:5198/jolie-lumiere/$PAGE$rest" >/dev/null 2>&1
  rm -rf "$OUT/.edge_$name"
}
for item in "$@"; do one "$item" & done
wait
ls -la "$OUT"/*.png | awk '{print $5, $9}'
