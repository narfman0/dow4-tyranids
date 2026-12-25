#!/usr/bin/env bash
# Install the Tyranid plugin for real play on the game host (no test settings): DLL, mapping, names, models, cards.
#   tools/install.sh            install / update
#   tools/install.sh --remove   uninstall
# Private build with third-party art (UA): never publish the installed folder.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
HOST=${DOW4_HOST:-9900x}
G=.local/share/Steam/steamapps/common/DawnOfWar4/DawnOfWar4/BepInEx
P=$G/plugins/DoW4Tyranids
SSH="ssh -o BatchMode=yes $HOST"
if $SSH "ps -eo args | grep -qE '[D]awnOfWar4\.exe'"; then echo "the game is running; close it first"; exit 1; fi
if [ "${1:-}" = "--remove" ]; then
  $SSH "rm -rf ~/$P ~/$G/config/narfman0.dow4.tyranids.cfg ~/$G/config/local.dow4.tyranids.cfg"; echo "removed"; exit 0
fi
$SSH "rm -rf ~/$P; mkdir -p ~/$P/models ~/$P/cards ~/$P/debug"
# private build with the same files the release zip has (tools/package.sh)
scp -q "$ROOT/build/DoW4Tyranids/DoW4Tyranids.dll" "$ROOT/build/DoW4Tyranids/NVorbis.dll" "$ROOT/data/mapping.json" "$ROOT/data/names.json" "$ROOT/data/units.json" "$HOST:$P/"
rsync -a "$ROOT/out/tyrm/" "$HOST:$P/models/"
rsync -a "$ROOT/out/cards/" "$HOST:$P/cards/"
rsync -a "$ROOT/out/hud/tyr/" "$HOST:$P/hud/"
# own stand-in models (tools/make_override.py), if any
for k in models cards; do [ -d "$ROOT/out/override/$k" ] && rsync -a "$ROOT/out/override/$k/" "$HOST:$P/$k/override/"; done
rsync -a --delete "$ROOT/out/audio/" "$HOST:$P/audio/"
printf '[General]\nEnabled = true\n[Test]\nTyranidSlots = \nLobbyTyranidSlots = \nCensus = false\nPhotoEvery = 0\n' > /tmp/tyr.cfg
$SSH "rm -f ~/$G/config/local.dow4.tyranids.cfg"
scp -q /tmp/tyr.cfg "$HOST:$G/config/narfman0.dow4.tyranids.cfg"; rm -f /tmp/tyr.cfg
echo "installed on $HOST: $($SSH "du -sh ~/$P | cut -f1")"
