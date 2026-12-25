#!/usr/bin/env bash
# film.sh "<words>" [seconds] : plays the last build (host + 7 bots, the player is the Dryade), one real message per word (candle, front,
# table, -asleep), 60 pictures a second in AutoplayRuns/<run>/rec-*-letter.film-<word>/. Close the headless editor first.
R="$(cd "$(dirname "$0")/../../../.." && pwd)"
AUTOPLAY_SCENARIO=lettre AUTOPLAY_TIMESCALE=1 AUTOPLAY_TIMEOUT=${T:-900} AUTOPLAY_STALE_OK=1 \
AUTOPLAY_ARGS="-autoplay-letter-burn $1 -autoplay-letter-only -autoplay-record letter.film:${2:-4.6} -autoplay-record-fps 60 -autoplay-record-width 1600 -autoplay-force-roles Dryade -autoplay-role-holder host -autoplay-no-watchdog -autoplay-fast-phases Intro -autoplay-fast-timescale 12" \
  "$R/tools/autoplay/unityctl.sh" play-build "${SEED:-777}" 7864
