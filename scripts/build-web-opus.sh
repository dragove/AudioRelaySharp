#!/usr/bin/env bash
# Rebuild the vendored browser codec with Emscripten. For offline builds the
# first argument can point to the official, unmodified release tarball.
set -euo pipefail
cd "$(dirname "$0")/.."
root="$PWD"
work=$(mktemp -d)
trap 'python3 -c "import shutil,sys; shutil.rmtree(sys.argv[1])" "$work"' EXIT
tarball=${1:-"$work/opus-1.6.1.tar.gz"}
if [[ -z "${1:-}" ]]; then
  curl -fsSL https://downloads.xiph.org/releases/opus/opus-1.6.1.tar.gz -o "$tarball"
fi
echo "6ffcb593207be92584df15b32466ed64bbec99109f007c82205f0194572411a1  $tarball" | sha256sum -c -
tar -xzf "$tarball" -C "$work"
cd "$work/opus-1.6.1"
CFLAGS="-O3 -fno-math-errno" emconfigure ./configure --host=wasm32-unknown-emscripten \
  --disable-shared --enable-static --disable-extra-programs --disable-asm --disable-rtcd \
  --disable-intrinsics --disable-doc --disable-stack-protector
emmake make -j"${JOBS:-4}" libopus.la
emcc -O3 -Iinclude "$root/src/Browser/opus.c" .libs/libopus.a --no-entry \
  -sSTANDALONE_WASM=1 -sINITIAL_MEMORY=2097152 -sSTACK_SIZE=262144 -sALLOW_MEMORY_GROWTH=0 \
  -sFILESYSTEM=0 -sASSERTIONS=0 \
  -sEXPORTED_FUNCTIONS=_setup,_samples,_payload,_compress_frame,_decompress_frame -o "$work/opus.wasm"
install -m 644 "$work/opus.wasm" "$root/src/Browser/wwwroot/opus.wasm"
install -m 644 COPYING "$root/licenses/Opus.txt"
