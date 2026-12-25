#!/usr/bin/env bash
# play.sh : the last build, host + 1 real client (whose cat is copied on the bots' seats) + bots, held on the first night,
# waiting for ask.py. Ends with "quit".
R="$(cd "$(dirname "$0")/../../../.." && pwd -W)"; D="$(cygpath -m "$TEMP")/cdp-gfx"
mkdir -p "$D"; rm -f "$D"/ask.txt "$D"/done.txt "$D"/ready.txt
AUTOPLAY_TIMESCALE=1 AUTOPLAY_TIMEOUT=${T:-3000} AUTOPLAY_STALE_OK=1 \
AUTOPLAY_ARGS="-autoplay-force-roles Dryade -autoplay-role-holder host -autoplay-no-watchdog -autoplay-fast-phases Intro -autoplay-fast-timescale 12 -autoplay-fast-fakes -autoplay-cat-look varied -autoplay-seated-view botseats=1 -autoplay-gfx-live $D $*" \
  "$R/tools/autoplay/unityctl.sh" play-net 1 "${SEED:-777}" 7880
