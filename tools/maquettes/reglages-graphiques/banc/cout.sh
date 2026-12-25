#!/usr/bin/env bash
# cout.sh <seconds> <look>... : milliseconds of each look, the built game again at the end (the drift of the machine).
B="$(cd "$(dirname "$0")" && pwd -W)"; s=$1; shift
{ for l in built "$@" built; do echo "use $l"; echo "wait 0.4"; echo "cost $l $s"; done; } | python "$B/ask.py" - | sed -E 's/ frames=.*//'
