#!/usr/bin/env bash
# Builds the models in Blender and copies what Unity needs into Unity/Assets/_Game/Models, which is committed: CI has no Blender.
#   art/build.sh                      everything: props, snow, riders and what is far away
#   art/build.sh riders               only the riders, their clothes and the boards
#   art/build.sh draft PIECE...       only these pieces or boards ("body": both bodies), into art/out/draft. Never goes into Unity
#   art/build.sh preview [SKIN...]    pictures in art/out/preview of up to four skins of art/skins.json, with the drafts there are
# art/out is ignored by git: FBX files, textures, pictures, props.blend.
set -euo pipefail
cd "$(dirname "$0")"
out="$(pwd -W 2>/dev/null || pwd)/out"
models=../Unity/Assets/_Game/Models
# A fixed hash seed, because the FBX exporter makes its ids from Python's hashes: an unchanged model stays an unchanged file.
build() {
  PYTHONHASHSEED=0 "${BLENDER:-/c/Program Files/Blender Foundation/Blender 5.3/blender.exe}" --background --factory-startup --python-use-system-env \
    --python-exit-code 1 --python "$1" -- "${@:2}"
}
riders() {
  rm -rf out/riders out/snowboard*.fbx # or a piece that has a new name would come back under the old one
  build outfits.py "$out"
  mkdir -p $models/Riders
  cp out/snowboard*.fbx $models/
  cp out/riders/*.fbx out/riders/*.png $models/Riders/
  rm -rf out/draft # or the preview would show a draft instead of the real one
}
case "${1:-all}" in
  all)
    build props.py "$out"
    build snow.py "$out"
    build far.py "$out"
    riders
    cp out/*.fbx out/palette.png out/snow_*.png $models/ ;;
  riders) riders ;;
  draft)
    shift
    [ $# -gt 0 ] || { echo "Which pieces?"; exit 1; }
    mkdir -p out/draft
    declare -A jobs
    for piece; do # each with a folder and a picture of its own, so a new draft of one leaves the others alone
      rm -rf "out/draft/${piece:?}" # or the preview would show the last draft after one that failed
      build outfits.py "$out/draft/$piece" "$piece" > "out/draft/$piece.log" 2>&1 & jobs[$piece]=$!
    done
    failed=0
    for piece; do
      wait "${jobs[$piece]}" || { failed=1; echo "== $piece failed"; grep -E "Error|line [0-9]" "out/draft/$piece.log" || tail -8 "out/draft/$piece.log"; }
    done
    exit $failed ;;
  preview)
    shift
    mkdir -p out/preview
    build preview_riders.py "$out/preview" "$@" ;;
  *) sed -n '3,6p' "$(basename "$0")"; exit 1 ;;
esac
