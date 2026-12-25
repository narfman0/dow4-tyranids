#!/usr/bin/env bash
# One real skirmish, played by the AI, with Tyranids on slot 1: the test that shows what the Tyranid AI does over a
# whole match (what it builds, upgrades and produces next to the stock slots, errors). Adapted from dow4-factions
# tools/matchrun.sh.
#
#   tools/matchrun.sh <out dir> [key=value config lines for [Test]...]
#   tools/aside.sh tools/matchrun.sh <out dir> ...      (keeps a copy of the plugin that is installed for play)
#
# The match is started from the lobby on HiveCity_Manufactorum_Custom_OrkTest_6P (lobby starts of the stock Labyrinth
# map crash with this plugin installed, notes/roadmap.md). Slot 1 (the local player's slot; on this map the lobby gives
# it a skirmish AI like the others, and that AI plays it) is switched to the Tyranids faction in the lobby
# (LobbyTyranidSlots=1). The map's own factions: 1 Ork (here Tyranids), 2 AdeptusMechanicus, 3 SpaceMarine on team 1;
# 4 Ork, 5 Necron, 6 Ork on team 2, so slots 4 and 6 are stock Ork AIs to compare with. Team 1 plays VeryHard, team 2
# VeryEasy, so the match is decided in about ten minutes; AutoPlay quits 25 s after the result ("untilFinished"), or
# after SECS seconds of play. Afterwards tools/match_summary.py prints a summary and writes <out dir>/match.md.
#
# env: SECS     seconds of play at most (default 900)
#      SHOT     seconds between AutoPlay's screenshots (default 60)
#      ALLIES   AI level of slots 1-3, 0 VeryEasy .. 4 VeryHard (default 4);  ENEMIES  level of slots 4-6 (default 0)
#      CONTROL  AI level of slot 4 alone, the stock Ork slot (default: ENEMIES). CONTROL=4 gives a stock Ork AI of the
#               Tyranid slot's level in the same match (the match may then take longer)
#      DRY=1    print the AutoPlay request, the plugin config and the commands, run nothing
#      SUMMARY_ONLY=1  only read <out dir> again and rewrite match.md
#      and everything tools/testrun.sh reads (ART, OVERRIDE, DOW4_HOST, KEEP); EXTRA adds AutoPlay request fields to the
#      ones above (a JSON object, e.g. EXTRA='{"tickStats": true}')
# A key=value given here replaces the tool's own value of that key (LobbyTyranidSlots). testrun.sh always sets
# Census=true. Comparison runs: AiPhases=false Whitelists=false is the plugin as it was before the AI fixes.
# The run replaces and then removes the plugin on the game host, like tools/testrun.sh.
set -euo pipefail
ROOT=$(cd "$(dirname "$0")/.." && pwd)
[ $# -ge 1 ] || { sed -n '2,28p' "$0"; exit 2; }
OUT=$1; shift
MAP=HiveCity_Manufactorum_Custom_OrkTest_6P
SECS=${SECS:-900}; SHOT=${SHOT:-60}; ALLIES=${ALLIES:-4}; ENEMIES=${ENEMIES:-0}; CONTROL=${CONTROL:-$ENEMIES}
for n in "$SECS" "$SHOT" "$ALLIES" "$ENEMIES" "$CONTROL"; do
  case "$n" in *[!0-9]*|'') echo "SECS, SHOT, ALLIES, ENEMIES and CONTROL must be whole numbers" >&2; exit 2 ;; esac
done
PY=/usr/bin/python3; [ -x "$PY" ] || PY=python3

if [ "${SUMMARY_ONLY:-0}" = 1 ]; then exec "$PY" "$ROOT/tools/match_summary.py" "$OUT"; fi

# the tool's own config keys, unless the caller gives the key himself
ARGS=()
have() { local k=$1 a; shift; for a in "$@"; do [ "${a%%=*}" = "$k" ] && return 0; done; return 1; }
for kv in LobbyTyranidSlots=1; do
  have "${kv%%=*}" "$@" || ARGS+=("$kv")
done
for kv in "$@"; do
  case "$kv" in *=*) ARGS+=("$kv") ;; *) echo "not a key=value: '$kv'" >&2; exit 2 ;; esac
done

REQ=$("$PY" - "$ALLIES" "$ENEMIES" "$CONTROL" "${EXTRA:-}" <<'PYEOF'
import json, sys
allies, enemies, control = int(sys.argv[1]), int(sys.argv[2]), int(sys.argv[3])
if not all(0 <= n <= 4 for n in (allies, enemies, control)):
    sys.exit("ALLIES, ENEMIES and CONTROL are AI levels 0 (VeryEasy) .. 4 (VeryHard)")
req = {"mode": "lobby", "untilFinished": True,
       "difficulty": {"1": allies, "2": allies, "3": allies, "4": control, "5": enemies, "6": enemies}}
extra = json.loads(sys.argv[4] or "{}")
if not isinstance(extra, dict):
    sys.exit("EXTRA must be a JSON object")
req.update(extra)
print(json.dumps(req))
PYEOF
)

if [ "${DRY:-0}" = 1 ]; then
  echo "scenario: $MAP, at most $SECS s of play, a screenshot every $SHOT s"
  echo "AutoPlay request (as dow4-mods/tools/autorun.sh builds it):"
  "$PY" - "$MAP" "$SECS" "$SHOT" "$REQ" <<'PYEOF'
import json, sys
r = {"scenario": sys.argv[1], "seconds": float(sys.argv[2]), "maxSeconds": float(sys.argv[2]) + 600, "shotEvery": float(sys.argv[3])}
r.update(json.loads(sys.argv[4]))
print("  " + json.dumps(r))
PYEOF
  echo "plugin config [Test]:"; echo "  Census = true"; for kv in "${ARGS[@]}"; do echo "  ${kv%%=*} = ${kv#*=}"; done
  echo "command: EXTRA='$REQ' SHOT=$SHOT bash $ROOT/tools/testrun.sh $MAP $SECS $OUT ${ARGS[*]}"
  echo "then:    $PY $ROOT/tools/match_summary.py $OUT"
  exit 0
fi

mkdir -p "$OUT"
set +e
EXTRA="$REQ" SHOT=$SHOT bash "$ROOT/tools/testrun.sh" "$MAP" "$SECS" "$OUT" "${ARGS[@]}" > "$OUT/matchrun.log" 2>&1
rc=$?
set -e
echo "run exit $rc (log $OUT/matchrun.log)"
"$PY" "$ROOT/tools/match_summary.py" "$OUT" || echo "summary failed"
echo "screenshots: $(ls "$OUT/shots" 2>/dev/null | wc -l) in $OUT/shots; summary in $OUT/match.md"
exit $rc
