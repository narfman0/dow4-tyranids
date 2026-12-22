#!/usr/bin/env bash
# Convert one UA / Tyranid-mod .whm to GLB headless (amorgun/blender_dow + Blender 5.3).
# usage: tools/convert_one.sh <MOD> <whm path relative to MOD/Data> <out name> [teamcolour] [extra ua_convert args...]
#   MOD = Tyranids_Art (Tyranid Mod 0.5b3 art) or UltimateApocalypse_THB (UA's own models)
# The loader root is a scratch "DoW folder" (symlinks to src/ua/install/* + .module files,
# see notes/ua-tyranids.md) so blender_dow resolves textures through the same module chain as the game.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
SCR=/home/narfman0/.hermes/cache/scratch/ua
DOWROOT="$SCR/dowroot"
BLENDER=${BLENDER:-/home/narfman0/.cache/campaign-shots/blender-5.3.1-linux-x64/blender}
MOD=$1; REL=$2; NAME=$3; TCN=${4:-Leviathan}; shift 3; [ $# -gt 0 ] && shift
case "$MOD" in
  Tyranids_Art) LOADER_ROOT="$DOWROOT/Tyranids"; DATA="$DOWROOT/Tyranids_Art/Data" ;;
  UltimateApocalypse_THB) LOADER_ROOT="$DOWROOT/UltimateApocalypse_THB"; DATA="$DOWROOT/UltimateApocalypse_THB/data" ;;
  *) echo "unknown MOD $MOD" >&2; exit 2 ;;
esac
WHM="$DATA/$REL"
OUT="$ROOT/out/ua/$NAME.glb"
TC="$DOWROOT/Tyranids/Data/art/team_colours/tyranids_race/$TCN.teamcolour"
mkdir -p "$ROOT/out/ua" "$SCR/run"
cd "$SCR/run"   # never run python from the scratch root (stray attrs.py etc. shadow packages)
exec systemd-run --user --scope -q -p MemoryMax=12G \
  env -i HOME="$HOME" PATH=/usr/bin:/bin BLENDER_USER_RESOURCES="$SCR/bres" \
  "$BLENDER" -b --python "$ROOT/tools/ua_convert.py" -- "$LOADER_ROOT" "$WHM" "$OUT" --teamcolour "$TC" "$@"
