#!/usr/bin/env bash
# Builds RNNoise (xiph, BSD-3, v0.2 + its model) as the game's native plugins, from Windows, with zig as a cross C compiler
# (winget install zig.zig): Windows x64 rnnoise.dll, macOS x86_64 rnnoise.dylib (the Mac build is Intel only, Rosetta).
# Plain C, no runtime CPU detection: SSE2 on x86_64 is fast enough (one voice costs well under 1 % of a core).
# Usage: tools/rnnoise/build.sh   (writes Assets/Plugins/RNNoise/)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
TAG=v0.2
MODEL=0b50c45
WORK="${TMPDIR:-/tmp}/rnnoise-build-$TAG"
if [ ! -d "$WORK/src" ]; then
  git clone -q --depth 1 --branch "$TAG" https://github.com/xiph/rnnoise.git "$WORK"
  (cd "$WORK" && curl -sSLO "https://media.xiph.org/rnnoise/models/rnnoise_data-$MODEL.tar.gz" && tar xzf "rnnoise_data-$MODEL.tar.gz")
fi
SRC="denoise.c rnn.c pitch.c kiss_fft.c celt_lpc.c nnet.c nnet_default.c parse_lpcnet_weights.c rnnoise_data.c rnnoise_tables.c"
FILES=""; for f in $SRC; do FILES="$FILES $WORK/src/$f"; done
OUT="$ROOT/Assets/Plugins/RNNoise"
BUILT="$WORK/out"
mkdir -p "$OUT/Windows" "$OUT/macOS" "$BUILT"
FLAGS="-O2 -shared -DRNNOISE_BUILD -DDLL_EXPORT -I$WORK/include -I$WORK/src -fvisibility=hidden"
# shellcheck disable=SC2086
zig cc -target x86_64-windows-gnu $FLAGS -o "$BUILT/rnnoise.dll" $FILES
# shellcheck disable=SC2086
zig cc -target x86_64-macos $FLAGS -o "$BUILT/rnnoise.dylib" $FILES
# An open Unity editor holds the dll: close it (or its headless twin) if this copy is refused.
cp "$BUILT/rnnoise.dll" "$OUT/Windows/rnnoise.dll"
cp "$BUILT/rnnoise.dylib" "$OUT/macOS/rnnoise.dylib"
cp "$WORK/COPYING" "$OUT/COPYING.txt"
ls -la "$OUT"/Windows "$OUT"/macOS
