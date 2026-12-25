#!/usr/bin/env bash
# Make the release zip dist/DoW4Tyranids-<version>.zip. It unpacks into the game folder (next to DawnOfWar4.exe) and
# holds BepInEx/plugins/DoW4Tyranids/: the plugin, NVorbis.dll, our data tables, and the converted art (models,
# cards, HUD sprites, voices) from out/. NOBUILD=1 packs the DLL already in build/ (a rebuild gives a different file,
# so a release is packed around the DLL that was tested); DLL=<path> packs that exact file.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
VERSION=$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' "$ROOT/plugin/DoW4Tyranids.csproj")
if ! grep -q "BepInPlugin(.*\"$VERSION\")" "$ROOT/plugin/Plugin.cs"; then
  echo "DoW4Tyranids.csproj says $VERSION but the BepInPlugin attribute in Plugin.cs does not: bump both." >&2
  exit 1
fi
if [ "${NOBUILD:-0}" != 1 ] && [ -z "${DLL:-}" ]; then "$ROOT/tools/build.sh"; fi
DLL=${DLL:-$ROOT/build/DoW4Tyranids/DoW4Tyranids.dll}
for d in out/tyrm out/cards out/hud/tyr out/audio; do
  [ -d "$ROOT/$d" ] || { echo "missing $d: run the art pipeline first (README)" >&2; exit 1; }
done
# local stand-in models are made from games whose assets may not be redistributed: never in a release
if [ -e "$ROOT/out/tyrm/override" ] || [ -e "$ROOT/out/cards/override" ]; then
  echo "out/tyrm/override or out/cards/override exists: overrides belong in out/override/, not in a release" >&2; exit 1
fi
STAGE=$(mktemp -d)
T="$STAGE/BepInEx/plugins/DoW4Tyranids"
mkdir -p "$T/models" "$T/cards" "$T/hud" "$T/audio" "$ROOT/dist"
cp "$DLL" "$T/DoW4Tyranids.dll"; cp "$ROOT/build/DoW4Tyranids/NVorbis.dll" "$T/"
cp "$ROOT"/data/{mapping,names,units}.json "$ROOT/README.md" "$ROOT/LICENSE" "$ROOT/CREDITS.md" "$T/"
cp -r "$ROOT/out/tyrm/." "$T/models/"
cp -r "$ROOT/out/cards/." "$T/cards/"
cp -r "$ROOT/out/hud/tyr/." "$T/hud/"
cp -r "$ROOT/out/audio/." "$T/audio/"
OUT="$ROOT/dist/DoW4Tyranids-$VERSION.zip"
rm -f "$OUT"
(cd "$STAGE" && zip -qr -9 "$OUT" BepInEx)
rm -rf "$STAGE"
echo "$OUT: $(du -h "$OUT" | cut -f1), $(unzip -l "$OUT" | tail -1 | awk '{print $2}') files"
echo "DLL sha256 $(sha256sum "$DLL" | cut -c1-16)"
