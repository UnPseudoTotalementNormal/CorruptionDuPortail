#!/usr/bin/env bash
# all.sh : everything the page shows, in one go (about 12 minutes on an RTX 4060): loops, panoramas, no-decor stills, movement.
cd "$(dirname "$0")/.." || exit 1
PY="${PY:-python}" # with numpy, Pillow (and OpenCV for the films)
film() { "$PY" -I work/film.py "$@" | tail -1; [ "${PIPESTATUS[0]}" = 0 ] || { echo "FAILED $*"; exit 1; }; }
for id in L1 L2 L3 L4 L5 L6 X0; do film loop img/$id.mp4 $id 1 2 1600 900 21; done
for id in L1 L2 L3 L4 L5 L6 X0; do film pano img/${id}_pano.jpg $id 2; done
for id in L1 L2 L3 L4 L5 L6; do film still img/D1_$id.jpg $id 1 0 0 0 0; film still img/D2_$id.jpg $id 1 1 0 0 0; done
for id in L1 L2 L3 L4 L5 L6; do film loop img/V2_$id.mp4 $id 2 2 1280 720 22; film loop img/V0_$id.mp4 $id 0 2 1280 720 24; done
echo ALL DONE; du -sh img
