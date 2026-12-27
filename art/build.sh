#!/usr/bin/env bash
# Builds the props and the riders into art/out (ignored by git): FBX files, textures, preview pictures, props.blend.
# Then copies what Unity needs into Unity/Assets/_Game/Models, which is committed: CI has no Blender.
set -euo pipefail
cd "$(dirname "$0")"
out="$(pwd -W 2>/dev/null || pwd)/out"
# A fixed hash seed, because the FBX exporter makes its ids from Python's hashes: an unchanged model stays an unchanged file.
build() {
  PYTHONHASHSEED=0 "${BLENDER:-/c/Program Files/Blender Foundation/Blender 5.3/blender.exe}" --background --factory-startup --python-use-system-env \
    --python-exit-code 1 --python "$1" -- "$out"
}
rm -f out/riders/* # or a piece that has a new name would come back under the old one
build props.py
build snow.py
build outfits.py
build far.py
mkdir -p ../Unity/Assets/_Game/Models/Riders
cp out/*.fbx out/palette.png out/snow_*.png ../Unity/Assets/_Game/Models/
cp out/riders/*.fbx out/riders/*.png ../Unity/Assets/_Game/Models/Riders/
