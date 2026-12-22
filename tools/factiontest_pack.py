"""Make faction test packs from the LabyrinthSwap 6P pack (local testing only, game data: never publish).

  factiontest_pack.py <out packs dir> <new id suffix> <slot> <faction int> [--heroes ID,...] [--avail FLAGS]

Copies dow4-mods/packs/HiveCity_Manufactorum_Custom_LabyrinthSwap_6P to
<out>/HiveCity_Manufactorum_Custom_<suffix>_6P, renames every id occurrence, and sets the slot's
DefaultFaction/ChosenFaction (and AvailableFactions) to the given faction.
"""
import argparse, json, os, shutil

SRC_ID = "HiveCity_Manufactorum_Custom_LabyrinthSwap_6P"
SRC = os.path.expanduser(f"~/workspace/dow4-mods/packs/{SRC_ID}")
ENUM_NAME = {1: "SpaceMarine", 2: "Ork", 3: "Necron", 4: "AdeptusMechanicus", 5: "ImperialGuard"}

ap = argparse.ArgumentParser()
ap.add_argument("out")
ap.add_argument("suffix")
ap.add_argument("slot", type=int)
ap.add_argument("faction", type=int)
ap.add_argument("--heroes", default="unit_imp_commander_default")
ap.add_argument("--avail", type=int, default=None)
a = ap.parse_args()

new_id = f"HiveCity_Manufactorum_Custom_{a.suffix}_6P"
dst = os.path.join(a.out, new_id)
shutil.rmtree(dst, ignore_errors=True)
shutil.copytree(SRC, dst)
for dp, dn, fn in os.walk(dst):
    for f in fn:
        p = os.path.join(dp, f)
        txt = open(p).read().replace(SRC_ID, new_id)
        np_ = os.path.join(dp, f.replace(SRC_ID, new_id))
        open(np_, "w").write(txt)
        if np_ != p:
            os.remove(p)

sp = os.path.join(dst, "scenario.json")
d = json.load(open(sp))
for x in d["BattleSlotsConfig"]["BattleSlotConfigs"]["items"]:
    if x["BattleSlotId"] == a.slot:
        x["DefaultFaction"] = a.faction
        x["ChosenFaction"] = a.faction
        bit = 1 << a.faction
        x["AvailableFactions"] = a.avail if a.avail is not None else (30 | bit)
key = ENUM_NAME.get(a.faction, str(a.faction))
if a.heroes:
    d["FactionsAvailableHeroes"][key] = a.heroes.split(",")
json.dump(d, open(sp, "w"), indent=1)

mp = os.path.join(dst, "meta.json")
m = json.load(open(mp))
m["title"] = f"Faction test {a.suffix}"
m["description"] = f"Slot {a.slot} plays faction {a.faction} ({key})."
json.dump(m, open(mp, "w"), indent=1)
print(dst)
