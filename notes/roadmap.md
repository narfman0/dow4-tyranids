# Roadmap: from reskin MVP to a real Tyranid faction

## MVP (now): "Tyranids on Ork rules"

How it works (plugin `plugin/`, data `data/`, art `out/tyrm`, `out/cards`):

- Lobby: set a slot to Orks, open its commander list, pick **Hive Tyrant / Broodlord / Swarmlord (Tyranids)**
  (`Lobby.RefreshFactionHeroes` adds them; hidden in multiplayer lobbies). `Game.SetupBattle` prefix swaps the
  commander back to its Ork twin and remembers the slot as Tyranid.
- Battle: every unit model of a Tyranid slot (GameObject with `VisualPuppetController` + `EntityInfoComponent`) gets
  its renderers switched off and a Tyranid model (own skeleton, UA clips) drawn in its place (`Overlay.cs`).
  Animation state comes from the donor: `WalkCycle.Current` (move) and `CombatLayer` weights (melee / ranged).
  Deaths leave a dying "ghost" that plays a death clip and sinks; the Ork corpse is hidden.
- Text: `LocalizeString` answers Ork unit/building keys with Tyranid names while the local player is Tyranid
  (`data/names.json`); unit cards likewise (`ImageBinding.OnPropertyChanged`, `out/cards`).
- Units: Termagants (Shoota Boyz), Hormagaunts (Slugga Boyz), Genestealers (Beast Snagga), Tyranid Warriors
  (Nobz/Meganobz/Flash Gitz), Rippers (Gretchin), Gargoyles (Stormboyz/Deffkoptas), Zoanthropes (Weirdboyz),
  Lictor (Mek), Spore Mines (Bomb Squigs), Raveners (Squighogs), Carnifex (Deff Dread), Trygon (Gorkanaut),
  Biovore (Gunwagon), Hive Tyrant / Broodlord (Warboss / Beastboss). Buildings stay Ork (renamed only).

Limits: same stats, weapons, abilities, research and Waaagh! as Orks; Ork buildings; no team colours on Tyranid
models (UA Leviathan paint); VFX/sounds are Ork; single-player only.

## Toward a real faction (user wants this)

Order chosen so each step is playable on its own:

1. **Own units, still on the Ork slot.** Clone donor `UnitData` + `VehicleData` to `unit_tyr_*` in a
   `Game.SetupBattle` prefix (`Object.Instantiate`, deep-copy checks, `Register()`), with own stats, squad sizes,
   weapons (`WeaponSharedData` clones), abilities; production lists per slot through a
   `ProductionSystem.RegisterProducer` postfix (Lion Commander, MIT) so Tyranid HQs build `unit_tyr_*` and Ork HQs
   stay vanilla. AI: clone `SkirmishAI/Compositions/comp_ork_*` to Tyranid ones. Then Orks and Tyranids can differ
   in rules, and names/cards no longer need the "local player" trick (own keys).
2. **Own buildings.** Same clone for `StructureData` (`bdg_tyr_*`) + `ConstructionOptions`; base templates'
   `StartingStructures` need a Tyranid HQ per plot (CustomMaps already edits templates). Models: UA `bld_hq`,
   `bld_troophive` are converted; the rest from SM2/hand-made, upscaled per the user's plan.
3. **Own faction slot (value 7).** Lobby lists factions from `Enum.GetValues(Faction)` filtered by
   `AvailableFactions` flags (`1 << value`; 6 is taken by Destructibles' flag). Needs: postfix
   `BattleSlotConfig.GetAvailableFactionsAsList`, name/icon keys, `FactionExtensions` prefixes
   (`AsFlag`, colours, HUD atlas prefix, default subfaction), `StatsSystem.ResolveFactionTagType` (gives > 5 the
   Neutral tag: map 7 to an existing tag), skirmish AI whitelist ("Faction {0} is not supported for skirmish AI"),
   and every `Dictionary<Faction, ...>` lookup that throws for 7 (found by test runs). Spike packs:
   `dow4-mods/packs/HiveCity_Manufactorum_Custom_FactionTest7_6P`. Several such factions can exist at once
   (8, 9, ...), each with its own data; this is the route for Guard + Tyranids + more side by side.
4. **Own resource mechanic** (synapse / biomass) via a custom `AbstractFactionResourceBroker` chosen in a
   `ResourceSystem.CreateFactionBroker` prefix. Hardest: broker classes are compiled IL2CPP types, so it must be
   built from existing ones or emulated with buffs.
5. **Art upgrade:** SM2 sculpts (`notes/sm2-extraction.md`), team colour via Army Painter baking, own VFX/sounds.
