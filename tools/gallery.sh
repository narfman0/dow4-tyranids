#!/usr/bin/env bash
# Gallery pictures: one 1920x1080 photo per Tyranid model (squads framed whole, standing still preferred, decal
# meshes hidden for the shot) plus in-game screenshots. No enemies, no stratagems (unless Probe=true is passed).
# usage: tools/gallery.sh <run name> units|buildings [extra key=value config...]   -> out/runs/<name>/tyranids/photo_*.png
set -euo pipefail
cd "$(dirname "$0")/.."
N=$1; WHAT=$2; shift 2
if [ "$WHAT" = buildings ]; then
  # 14 structures 44+ apart near slot 1's base (dow4-mods mapgeo: clearance >= 14)
  ARGS=("SpawnStructures=bdg_tyr_hq_s1,bdg_tyr_production1_s1,bdg_tyr_production2_s1,bdg_tyr_production3_s1,bdg_tyr_workshop_s1,bdg_tyr_squighut_s1,bdg_tyr_gorkanaut_s1,bdg_tyr_banner_s1,bdg_tyr_listeningpost_s1,bdg_tyr_powergenerator_s1,bdg_tyr_mekgun_megakannon_s1,bdg_tyr_cover_s1,bdg_tyr_healingpost_s1,bdg_tyr_gate_s1"
        "StructPositions=154;-300|198;-300|198;-344|120;-272|110;-316|174;-234|238;-320|218;-234|120;-228|238;-364|76;-288|266;-286|86;-354|194;-194")
else
  # 19 units 24 apart in the camera's view next to the base (clearance >= 9; off-screen models get pooled away)
  ARGS=("SpawnUnits=unit_tyr_broodlord,unit_tyr_mekboy_standard_default,unit_tyr_hivetyrant,unit_tyr_swarmlord,unit_tyr_neurothrope,unit_tyr_termagant,unit_tyr_hormagaunt,unit_tyr_rippers,unit_tyr_genestealer,unit_tyr_warrior,unit_tyr_gargoyle,unit_tyr_ravener,unit_tyr_carnifex,unit_tyr_biovore,unit_tyr_trygon,unit_tyr_nob_standard_default,unit_tyr_meganob_kustomshoota_default,unit_tyr_bombsquig_standard_default,unit_tyr_deffkopta_rokkit_default"
        "UnitPositions=194;-300|188;-324|194;-276|158;-300|212;-316|216;-290|148;-278|206;-340|140;-316|210;-258|234;-306|230;-332|130;-294|234;-274|184;-238|194;-362|126;-268|252;-290|224;-356"
        "SpawnPos=268;-332")
fi
SHOT=${SHOT:-20} bash tools/testrun.sh HiveCity_Manufactorum_Custom_OrkTest_6P 110 "out/runs/$N" TyranidSlots=1 "${ARGS[@]}" \
  SpawnSlot=1 SpawnAt=6 PhotoGallery=true PhotoEvery=2 PhotoFirst=16 PhotoMax=40 "$@" > "out/runs/$N.log" 2>&1
ls "out/runs/$N/tyranids" | grep photo | sed 's/photo_[0-9]*_//' | sort | uniq -c | tr '\n' ' '; echo
