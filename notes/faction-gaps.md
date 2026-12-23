# What is still Ork under the Tyranids (investigated 2026-12-23)

Evidence: `out/runs/p01`..`p04` (showcase runs with `Probe=true`: `tyranids/probe_data.txt`,
`probe_scene.txt`), decompiled code, `~/workspace/dow4-assets/index.jsonl`.

## Waaagh! (faction resource)
- `ResourceType.Waaagh` (3). Per-slot logic is compiled: `OrkResourceBroker` (made by
  `ResourceSystem.CreateFactionBroker(Faction, slot)`); numbers are global data in
  `ResourceConfiguration.MainResourceConfig` (shared with real Orks):
  - start 10; 7 levels (`WaaaghThresholds` 0-5-10-18-28-40-55-70)
  - gained from damage dealt (`WaaaghDamageThresholds` 500/800/1100/1400/1700/200 -> +1 each,
    then +0.3 per 600 recurring), reinforced models +0.05, veterancy, capturing points
  - spent/granted by abilities (`GrantResourceActionConfigData` Type Waaagh, e.g. Big Boss
    "generate waaagh" +2) and upgrades (`res_ork_boost_waaagh_1`).
- A Tyranid mechanic can be done per slot by prefixing the broker's handlers
  (`OnEntitySpawned`, `OnVeterancyLevelGained`, `FinalizeTick`; it has the slot) and granting
  through `ResourceSystem` for Tyranid slots only. Global config must stay Ork.
- Done: HUD shows SYNAPSE instead of WAAAGH! (same 7-letter meter), texts reworded.

## HUD
- Whole prefab `InGameHud_ORK` + `ORK_UnitBar_Atlas`: 45 `ORK_HUD_*` sprites and 41 `WAAAGH*`
  letter sprites (IngameHUDAtlas in bundle `1ec1cc236b80cf1fa9a7d2bb7d82bb4c`).
- Done: `tools/make_hud.py` (purple frames, badge for the Ork glyphs, SYNAPSE letters) +
  `plugin/Hud.cs` (swaps sprites under `InGameHud_ORK` for a Tyranid local player).
- Left: hero selection ring decal `DecalMaterial_HeroCircle_ORK` / `Spatial_HeroDecal_ORK`;
  objective banner icon.

## Stratagems
- Ork skirmish set (`strat_col_ork`, faction-keyed, filtered by the scenario whitelist):
  rok drop, bomb squig, banner overcharge (+ more dakka, reinforce beastboy/beastrider exist).
- Rok drop = rock + random Ork units (`SpawnUnits` groups by UnitData asset: gretchin x4,
  boyz, flash gitz, squighog, deff dread, mekboy ...). With the spawn translation they arrive
  as Tyranid twins (verified p03: 4x `unit_tyr_rippers`).
- Banner overcharge = `buff_ork_banner_overcharge` + `vfx_statuseffect_waaagh` (the green fire).
- Twins `strat_tyr_*` are cloned in Hive.cs (6); slot registration goes through
  `StratagemSystem.RegisterStratagem` (private, after the whitelist check).
- VFX choices in data: `Assets/Configs/VisualEffects/*` (14; none purple).

## Voices and sounds
- Unit voice = `ModelData.Shouts` (`ShoutAssignment`: ShoutId -> `AudioCollection`) +
  `UnitData.ShoutIdentifier`; abilities `ShoutIdentifiers`, `AbilitySFXAssignment`; weapons
  `ImpactSFXAssignment`. `AudioCollectionEntry.Clip` is an Addressables `AssetReferenceT<AudioClip>`
  (no direct clip): injecting own clips needs a hook where the clip is loaded/played.
- UA has 673 Tyranid speech lines per unit and event (selection, move, attack, charge, die,
  ability, unit_complete, under_fire ...) + ~200 SFX. `.fda` decodes with vgmstream
  (built in scratch `vgmstream/build/cli/vgmstream-cli`, verified: 44.1 kHz stereo WAV).

## Effects
- Per model `CombatDirectorConfig` VfxInfo (addressable GUIDs), weapon muzzle/impact
  (`ImpactEffectAssignmentsDowOrkMedium`), vehicle VFX graphs (exhaust, tyre skid marks:
  now disabled under overlays), stratagem effects.

## White rectangles in photos
- Only in the plugin's photo camera (screen-space ground effects), not in the game's own
  view (p03 full screenshots). Not a game bug.

## Neurothrope "oversized"
- Wrong call from a photo: the large purple shape was a Tyranid building behind it; the
  zoanthrope model is 2.6 m like the data says.
