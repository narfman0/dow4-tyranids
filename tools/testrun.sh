#!/usr/bin/env bash
# Test run: install the Tyranid plugin + models on the game host, play a scenario with dow4-mods' AutoPlay,
# fetch logs/photos, then remove the plugin again. A copy installed for play is replaced and removed too: run this
# through tools/aside.sh to keep it.
#
#   tools/testrun.sh <scenario id> <seconds> <out dir> [key=value config lines for [Test]...]
# env: DOW4_HOST (default 9900x), KEEP=1 leaves the plugin installed, EXTRA (AutoPlay request fields, JSON object),
#      OVERRIDE=<dir with models/ and/or cards/> installs local stand-in models (tools/make_override.py),
#      ART=<dir> the converted art to install (default: this checkout's out/; a git worktree has none of its own,
#      so point it at the main checkout's out/)
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
SCEN=$1; SECS=$2; OUT=$(realpath -m "$3"); shift 3
export DOW4_HOST=${DOW4_HOST:-9900x}
ART=${ART:-$ROOT/out}
[ -d "$ART/tyrm" ] || { echo "no converted models in $ART/tyrm (set ART=<dir>, see the header)" >&2; exit 2; }
G=.local/share/Steam/steamapps/common/DawnOfWar4/DawnOfWar4/BepInEx
SSH="ssh -o BatchMode=yes $DOW4_HOST"
P=$G/plugins/DoW4Tyranids
$SSH "rm -rf ~/$P; mkdir -p ~/$P/models ~/$P/debug"
scp -q "$ROOT/build/DoW4Tyranids/DoW4Tyranids.dll" "$ROOT/build/DoW4Tyranids/NVorbis.dll" "$DOW4_HOST:$P/"
scp -q "$ROOT/data/mapping.json" "$DOW4_HOST:$P/"; scp -q "$ROOT/data/names.json" "$ROOT/data/units.json" "$DOW4_HOST:$P/"
rsync -a "$ART/tyrm/" "$DOW4_HOST:$P/models/"
[ -d "$ART/cards" ] && rsync -a "$ART/cards/" "$DOW4_HOST:$P/cards/"
if [ -n "${OVERRIDE:-}" ]; then for k in models cards; do [ -d "$OVERRIDE/$k" ] && rsync -a "$OVERRIDE/$k/" "$DOW4_HOST:$P/$k/override/"; done; fi
[ -d "$ART/hud/tyr" ] && rsync -a "$ART/hud/tyr/" "$DOW4_HOST:$P/hud/"
[ -d "$ART/audio" ] && rsync -a --delete "$ART/audio/" "$DOW4_HOST:$P/audio/"
CFG=$(mktemp)
{ echo "[General]"; echo "Enabled = true"; echo "[Test]"; echo "Census = true"; for kv in "$@"; do echo "${kv%%=*} = ${kv#*=}"; done; } > "$CFG"
$SSH "rm -f ~/$G/config/local.dow4.tyranids.cfg"
scp -q "$CFG" "$DOW4_HOST:$G/config/narfman0.dow4.tyranids.cfg"; rm -f "$CFG"
# wake the screen and keep it awake (Steam waits at ShowInterstitials while the monitor is off)
$SSH "P=\$(pgrep -u \$USER -x steam | head -1); [ -n \"\$P\" ] && eval \$(tr '\\0' '\\n' < /proc/\$P/environ | grep -E '^(DISPLAY|WAYLAND_DISPLAY|XDG_RUNTIME_DIR|DBUS_SESSION_BUS_ADDRESS)=' | sed 's/^/export /') && (setsid nohup kde-inhibit --power --screenSaver sleep $((SECS + 900)) >/dev/null 2>&1 &) && kscreen-doctor --dpms on >/dev/null 2>&1" 2>/dev/null || true
set +e
( cd "$ROOT/../dow4-mods" && SYNC_PACKS=${SYNC_PACKS:-1} timeout $((SECS + 700)) tools/autorun.sh "$SCEN" "$SECS" "$OUT" ${SHOT:-30} )
rc=$?
set -e
mkdir -p "$OUT/tyranids"
rsync -a "$DOW4_HOST:$P/debug/" "$OUT/tyranids/" || true
if [ "${KEEP:-0}" != 1 ]; then $SSH "rm -rf ~/$P ~/$G/config/narfman0.dow4.tyranids.cfg"; fi
echo "--- tyranids.log (head)"; head -60 "$OUT/tyranids/tyranids.log" 2>/dev/null | cut -c1-260
exit $rc
