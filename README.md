# dow4-tyranids (private, local only)

Tyranid faction for Dawn of War IV. Prototype art from Ultimate Apocalypse
(DoW1), final art target Space Marine 2 sculpts. Third-party game assets live in
`src/` and `out/` (git-ignored) and are never published.

- notes/   research briefs (slots, model injection, UA, SM2) and `roadmap.md`
- plugin/  BepInEx plugin `DoW4Tyranids` (overlay renderer, lobby commanders, names, cards)
- data/    our own tables: `mapping.json` (Ork model -> Tyranid model + clips), `names.json`
- tools/   pipeline and test scripts

## Playing (MVP)

1. `tools/build.sh` then `tools/install.sh` (copies plugin, models, cards to 9900x; `--remove` uninstalls).
2. Skirmish lobby: set a slot (yours or an AI's) to **Tyranids** in the faction list; commanders are Hive Tyrant
   or Broodlord.
3. Tyranid units are their own (`data/units.json`: bigger, frailer, faster swarms ...) but the rest is Ork rules
   (HQ, buildings, research, Waaagh!, AI); units look, move, fight and die as Tyranids, names/cards read Tyranid.
   Buildings stay Ork for now. Single-player only. See `notes/roadmap.md`.

## Art pipeline

`out/ua/*.glb` (UA conversion, notes/ua-tyranids.md) -> `tools/make_models.py` (glb2tyrm: clips listed in
mapping.json, unused joints pruned) -> `out/tyrm/*.tyrm`; portraits `tools/render_portraits.py` (Blender) +
`tools/make_cards.py` -> `out/cards/*.png`.

## Testing

`tools/testrun.sh <scenario> <seconds> <out dir> Key=Value...` installs, plays one AutoPlay run on 9900x
(dow4-mods AutoPlay), fetches `debug/` (log, photos) and uninstalls. `LobbyTyranidSlots=1,4,6` picks Tyranid
commanders through the real lobby; `PhotoEvery=20` takes close-ups. Test map: `tools/factiontest_pack.py`.
