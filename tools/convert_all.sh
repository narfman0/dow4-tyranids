#!/usr/bin/env bash
# Convert the UA Tyranid roster to out/ua/*.glb (+ .json sidecars). Paths are the ones UA 1.89.53
# actually uses (attrib ebps in UltimateApocalypse_THB), falling back to Tyranid Mod 0.5b3 art.
# usage: tools/convert_all.sh [core|extra|alt|buildings|all|only NAME...]
# 4th field = default loadout: comma list of vis_* animations whose meshes are shown in <name>.glb
# (<name>_allparts.glb always has every mesh; <name>.json has per-animation visibility).
set -uo pipefail
cd "$(dirname "$0")/.."
T=art/ebps/races/tyranids/troops
CORE=(
  "Tyranids_Art $T/termagaunt.whm termagant"
  "Tyranids_Art $T/hormagaunt.whm hormagaunt"
  "UltimateApocalypse_THB art/ebps/races/ua_tyranids/troops/genestealer.whm genestealer vis_base,vis_w_claws"
  "Tyranids_Art $T/warrior.whm tyranid_warrior vis_scythingtalons,vis_devourer"
  "Tyranids_Art $T/carnifex.whm carnifex vis_stfr,vis_vc"
  "Tyranids_Art $T/hivetyrant.whm hive_tyrant vis_bw,vis_stl"
)
EXTRA=(
  "Tyranids_Art $T/genestealer.whm genestealer_tm05"
  "Tyranids_Art $T/warriorlead.whm tyranid_warrior_heavy"
  "Tyranids_Art $T/spinegaunt.whm spinegaunt"
  "Tyranids_Art $T/rangedgaunt.whm rangedgaunt"
  "Tyranids_Art $T/lictor.whm lictor"
  "Tyranids_Art $T/zoanthrope.whm zoanthrope"
  "Tyranids_Art $T/ravener.whm ravener"
  "Tyranids_Art $T/biovore.whm biovore"
  "Tyranids_Art $T/trygon.whm trygon"
  "Tyranids_Art $T/ripper.whm ripper_swarm"
  "Tyranids_Art $T/sporemines.whm spore_mines"
  "Tyranids_Art $T/carnifex_khazi.whm carnifex_khazi"
  "Tyranids_Art $T/carnifex_skiller.whm carnifex_skiller"
  "Tyranids_Art $T/OldOneEye.whm old_one_eye"
  "UltimateApocalypse_THB art/ebps/races/ua_tyranids/troops/broodlord.whm broodlord vis_base,vis_head1,vis_w_claws"   # the look UA itself starts with (.whe: vis_body, vis_head, vis_claws)
  "UltimateApocalypse_THB $T/gargoyle.whm gargoyle"   # fails in blender_dow (mesh chunk), see notes
  "Tyranids_Art $T/gargoyle.whm gargoyle_tm05"
  "UltimateApocalypse_THB $T/carnifex_uber.whm carnifex_uber_tervigon"
  "UltimateApocalypse_THB $T/tyrant_guard.whm tyrant_guard"
  "UltimateApocalypse_THB $T/swarmlord.whm swarmlord"
  "UltimateApocalypse_THB $T/lictor_alpha.whm lictor_alpha"
  "UltimateApocalypse_THB $T/tyranids_hierophant.whm hierophant"
)
# Buildings (Tyranid Mod Structures + UA THB's own nests / DoW2-style base). bld_hq: vis_vis_1 = tier-1 look
# (vis_vis_2/3 = tier 2/3 after upgrade1/2; all tiers in bld_hq_allparts.glb).
S=art/ebps/races/tyranids/Structures
BUILDINGS=(
  "Tyranids_Art $S/hq.whm bld_hq"
  "Tyranids_Art $S/troophive.whm bld_troophive"
  "Tyranids_Art $S/capillarytower.whm bld_capillarytower"
  "Tyranids_Art $S/elitehive.whm bld_elitehive"
  "Tyranids_Art $S/heavyhive.whm bld_heavyhive"
  "Tyranids_Art $S/magmavent.whm bld_magmavent"
  "Tyranids_Art $S/reclamationpool.whm bld_reclamationpool"
  "Tyranids_Art $S/relichive.whm bld_relichive"
  "Tyranids_Art $S/sporechimney.whm bld_sporechimney vis_stage_3"   # fully grown (vis_stage_1/2 = growth stages)
  "Tyranids_Art $S/stealerhive.whm bld_stealerhive"
  "Tyranids_Art $S/warriorhive.whm bld_warriorhive"
  "Tyranids_Art $S/drop_building.whm bld_drop"
  "UltimateApocalypse_THB art/ebps/races/race_tyranid/structures/tyranid_base.whm bld_tyranid_base"
  "UltimateApocalypse_THB art/ebps/races/race_tyranid/structures/capillary_tower.whm bld_capillary_vein vis_normal"   # healthy look (vis_light_dam/heavy_dam/wreck_dam = damage states)
  "UltimateApocalypse_THB art/ebps/races/tyranids/structures/Hive_nest.whm bld_hive_nest"
  "UltimateApocalypse_THB art/ebps/races/tyranids/structures/Hive_nest_big.whm bld_hive_nest_big"
  "UltimateApocalypse_THB art/ebps/races/tyranids/structures/Improved_Nest.whm bld_improved_nest"
)
# UA also ships a second, DoW2-styled Tyranid set in THB races/race_tyranid (not referenced by UA's
# tyranid ebps except two buildings). Converted as alternates for the core units.
R=art/ebps/races/race_tyranid/troops
ALT=(
  "UltimateApocalypse_THB $R/termagaunt.whm alt_termagant"
  "UltimateApocalypse_THB $R/Hormagaunt.whm alt_hormagaunt"
  "UltimateApocalypse_THB $R/genestealer.whm alt_genestealer"
  "UltimateApocalypse_THB $R/warrior_brood.whm alt_tyranid_warrior"
  "UltimateApocalypse_THB $R/Carnifex.whm alt_carnifex"
  "UltimateApocalypse_THB $R/hive_tyrant_alpha.whm alt_hive_tyrant"
)
case "${1:-core}" in
  core) LIST=("${CORE[@]}") ;;
  only) shift; LIST=(); for n in "$@"; do for e in "${CORE[@]}" "${EXTRA[@]}" "${ALT[@]}" "${BUILDINGS[@]}"; do [ "$(echo $e | cut -d' ' -f3)" = "$n" ] && LIST+=("$e"); done; done ;;
  extra) LIST=("${EXTRA[@]}") ;;
  alt) LIST=("${ALT[@]}") ;;
  buildings) LIST=("${BUILDINGS[@]}") ;;
  all) LIST=("${CORE[@]}" "${EXTRA[@]}" "${ALT[@]}" "${BUILDINGS[@]}") ;;
esac
mkdir -p out/ua/logs
for entry in "${LIST[@]}"; do
  read -r mod rel name vis <<<"$entry"
  start=$(date +%s)
  extra=(); [ -n "${vis:-}" ] && extra=(Leviathan --vis "$vis")
  if tools/convert_one.sh "$mod" "$rel" "$name" "${extra[@]}" > "out/ua/logs/$name.log" 2>&1 && grep -q UA_CONVERT_OK "out/ua/logs/$name.log"; then
    echo "OK   $name $(( $(date +%s) - start ))s $(grep UA_CONVERT_OK out/ua/logs/$name.log | cut -d' ' -f3-)"
  else
    echo "FAIL $name (see out/ua/logs/$name.log)"
  fi
done
