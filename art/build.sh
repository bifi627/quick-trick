#!/usr/bin/env bash
# Builds all props into art/out (ignored by git): FBX files, textures, preview pictures, props.blend.
# Then copies what Unity needs into Unity/Assets/_Game/Models, which is committed: CI has no Blender.
set -euo pipefail
cd "$(dirname "$0")"
# A fixed hash seed, because the FBX exporter makes its ids from Python's hashes: an unchanged model stays an unchanged file.
PYTHONHASHSEED=0 "${BLENDER:-/c/Program Files/Blender Foundation/Blender 5.3/blender.exe}" --background --factory-startup --python-use-system-env \
  --python-exit-code 1 --python props.py -- "$(pwd -W 2>/dev/null || pwd)/out"
mkdir -p ../Unity/Assets/_Game/Models
cp out/*.fbx out/palette.png out/ground.png ../Unity/Assets/_Game/Models/
