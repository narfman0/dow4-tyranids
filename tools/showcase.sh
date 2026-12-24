#!/usr/bin/env bash
# ~5 min check of everything at once: one Tyranid slot, every Tyranid building + unit/hero spawned next to the base at
# 6 s, close-up photos every 1.5 s, quit after 75 s of play. Results in out/runs/<name>/ (tyranids/photo_*.png).
# usage: tools/showcase.sh <run name> [extra key=value config...]
set -euo pipefail
cd "$(dirname "$0")/.."
B=bdg_tyr_hq_s1,bdg_tyr_production1_s1,bdg_tyr_production2_s1,bdg_tyr_production3_s1,bdg_tyr_workshop_s1,bdg_tyr_squighut_s1,bdg_tyr_gorkanaut_s1,bdg_tyr_banner_s1,bdg_tyr_listeningpost_s1,bdg_tyr_powergenerator_s1,bdg_tyr_mekgun_megakannon_s1,bdg_tyr_cover_s1,bdg_tyr_healingpost_s1,bdg_tyr_gate_s1
U=unit_tyr_hivetyrant,unit_tyr_broodlord,unit_tyr_swarmlord,unit_tyr_neurothrope,unit_tyr_termagant,unit_tyr_hormagaunt,unit_tyr_rippers,unit_tyr_genestealer,unit_tyr_warrior,unit_tyr_gargoyle,unit_tyr_ravener,unit_tyr_carnifex,unit_tyr_biovore,unit_tyr_trygon,unit_tyr_mekboy_standard_default,unit_tyr_nob_standard_default,unit_tyr_meganob_kustomshoota_default,unit_tyr_bombsquig_standard_default,unit_tyr_deffkopta_rokkit_default
# enemies (slot 4, other team) walk into the Tyranids at 22 s: kills feed Biomass, voices/effects get exercised
E=unit_ork_shootaboy_shoota_default,unit_ork_shootaboy_shoota_default,unit_ork_choppaboy_choppa_default,unit_ork_choppaboy_choppa_default,unit_ork_gretchin_blasta_default,unit_ork_deffdread_bigshoota_default
# clear spots near slot 1's HQ (146,-351) on the Labyrinth battlefield (dow4-mods mapgeo, radius 12, 30 apart)
P='136;-312|108;-336|200;-352|200;-320|104;-304|80;-352|148;-284|76;-320|116;-276|228;-340|200;-288|228;-308|80;-284|240;-368|120;-244'
N=$1; shift
SHOT=${SHOT:-0} bash tools/testrun.sh HiveCity_Manufactorum_Custom_OrkTest_6P 75 "out/runs/$N" TyranidSlots=1 "SpawnStructures=$B" "StructPositions=$P" \
  "SpawnUnits=$U" "SpawnPos=268;-332" SpawnSlot=1 SpawnAt=6 PhotoEvery=1.5 PhotoFirst=10 PhotoMax=40 \
  "EnemyUnits=$E" EnemySlot=4 EnemyAt=22 "EnemyPos=236;-300" "$@" > "out/runs/$N.log" 2>&1
ls "out/runs/$N/tyranids" | grep photo | sed 's/photo_[0-9]*_//' | sort | uniq -c | tr '\n' ' '; echo
