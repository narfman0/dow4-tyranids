using System;
using System.Collections.Generic;
using Assets.Code.UI.com.kingart.dow.ui.Party;
using KingArt.BattleLib.Config;
using KingArt.GameLib;
using KingArt.Ui.Public.MVVM;

namespace DoW4Tyranids
{
    /// <summary>
    /// Choosing Tyranids: the Ork commander list in the skirmish lobby gets Tyranid commanders (Hive Tyrant, ...).
    /// A slot whose chosen commander is one of them plays Tyranids: when the battle is set up the commander is swapped
    /// for its Ork twin (the rules run as Orks) and the slot is remembered so its units are drawn as Tyranids.
    /// </summary>
    internal static class Lobby
    {
        /// <summary>Tyranid commander id -> (Ork commander it plays as, shown name).</summary>
        internal static readonly Dictionary<string, (string ork, string name, string blurb)> Heroes = new Dictionary<string, (string, string, string)>
        {
            ["unit_tyr_hivetyrant"] = ("unit_ork_warbossuniq_default", "Hive Tyrant (Tyranids)", "Plays the Tyranids. Synapse beast commanding the swarm; the swarm feeds on Biomass (Warboss rules)."),
            ["unit_tyr_broodlord"] = ("unit_ork_bbossuniq_default", "Broodlord (Tyranids)", "Plays the Tyranids. Genestealer patriarch (Beastboss rules)."),
            ["unit_tyr_swarmlord"] = ("unit_ork_bbosssquiguniq_default", "Swarmlord (Tyranids)", "Plays the Tyranids. The Hive Mind's general (Beastboss on Squig rules)."),
            ["unit_tyr_neurothrope"] = ("unit_ork_wurrboyuniq_default", "Neurothrope (Tyranids)", "Plays the Tyranids. Psychic synapse node of the swarm (Weirdboy rules)."),
        };

        static readonly HashSet<int> BattleSlots = new HashSet<int>();
        internal static Game CurrentGame;
        internal static readonly HashSet<int> ForceInLobby = new HashSet<int>();
        static readonly HashSet<int> SwitchedFaction = new HashSet<int>(); // test: pick a Tyranid commander for these slots
        static readonly HashSet<IntPtr> Forced = new HashSet<IntPtr>();

        internal static bool IsBattleSlot(int slot) => BattleSlots.Contains(slot);
        internal static int BattleSlotCount => BattleSlots.Count;

        internal static int LocalSlot
        {
            get
            {
                try
                {
                    return CurrentGame == null ? -1 : (int)CurrentGame.LocalPlayerBattleSlotId;
                }
                catch
                {
                    return -1;
                }
            }
        }

        /// <summary>Game.SetupBattle prefix: find Tyranid slots, swap their commanders to the Ork twins.</summary>
        public static void SetupBattle(Game __instance, ScenarioConfig __1, BattleSetup __4, bool __5)
        {
            CurrentGame = __instance;
            BattleSlots.Clear();
            Ai.Reset();
            SpawnTest.Reset();
            Biomass.Reset();
            Voices.Reset();
            Tint.RestoreShared();
            Overlay.ReleaseAll();
            if (__5)
            {
                Plugin.Note("multiplayer battle: Tyranids off");
                return;
            }

            try
            {
                var slots = __4?.Slots;
                if (slots == null) return;
                if (!__5) Hive.Prepare();
                foreach (var s in slots)
                {
                    if (s == null) continue;
                    int id = (int)s.BattleSlotId;
                    bool tyr = false;
                    var heroes = s.ChosenHeroIdentifiers;
                    bool keepsOrkHero = s.ChosenFaction == Faction7.Tyranids || s.ChosenFaction == Faction.Ork;
                    if (heroes != null)
                    {
                        for (int i = heroes.Count - 1; i >= 0; i--)
                        {
                            if (!keepsOrkHero && heroes[i] != null && Heroes.ContainsKey(heroes[i]))
                            {
                                heroes.RemoveAt(i);
                                continue;
                            }

                            var h = heroes[i];
                            if (h != null && Heroes.TryGetValue(h, out var twin))
                            {
                                // a Tyranid commander left over after switching the slot back to another faction is just its Ork twin
                                heroes[i] = twin.ork;
                            }
                        }
                    }

                    if (s.ChosenFaction == Faction7.Tyranids)
                    {
                        tyr = true;
                        if (heroes != null && heroes.Count == 0) heroes.Add("unit_ork_warbossuniq_default");
                    }

                    if (!tyr && Plugin.IsConfigSlot(id) && s.ChosenFaction == Faction.Ork) tyr = true;
                    if (tyr && heroes != null && Hive.Ready)
                    {
                        // Tyranid commanders are units of their own
                        for (int i = 0; i < heroes.Count; i++)
                            if (heroes[i] != null && Hive.ToTyr.TryGetValue(heroes[i], out var th) && KingArt.Data.UnitData.TryGetData(th, out _))
                                heroes[i] = th;
                    }

                    if (tyr && s.ChosenFaction != Faction.Ork)
                    {
                        Plugin.Note($"slot {id} plays Tyranids ({s.ChosenFaction} in the lobby): Ork rules underneath");
                        s.ChosenFaction = Faction.Ork;
                    }

                    if (tyr) BattleSlots.Add(id);
                    Plugin.Note($"battle slot {id}: {s.ChosenFaction}, heroes [{(heroes == null ? "" : string.Join(",", ToList(heroes)))}], AI {s.AIType}{(tyr ? ", TYRANIDS" : "")}");
                }
            }
            catch (Exception e)
            {
                Plugin.Note("SetupBattle hook failed: " + e);
            }

            if (BattleSlots.Count > 0 && Hive.Ready)
            {
                // the Tyranid AI gets the Ork build order in Tyranid ids (Ai.cs); the scenario's per-slot whitelists
                // know stock ids only, so the Tyranid slots' twins are added (Whitelists.cs)
                Ai.Prepare(Packs.Tyr);
                Whitelists.Apply(__1);
            }

            Faction7.Disarm();
            DataDump.Run();
        }

        static List<string> ToList(Il2CppSystem.Collections.Generic.List<string> l)
        {
            var r = new List<string>();
            for (int i = 0; i < l.Count; i++) r.Add(l[i]);
            return r;
        }

        /// <summary>Game.UnloadBattle prefix: forget the battle (menus show Ork texts again).</summary>
        public static void UnloadBattle()
        {
            try
            {
                Tint.RestoreShared();
                Overlay.ReleaseAll();
            }
            catch
            {
            }

            BattleSlots.Clear();
            CurrentGame = null;
            Plugin.Note("battle unloaded");
        }

        /// <summary>PlayerSlotViewModel.RefreshFactionHeroes postfix: add the Tyranid commanders after the Ork ones.</summary>
        public static void RefreshFactionHeroes(PlayerSlotViewModel __instance)
        {
            try
            {
                var entries = __instance?.FactionHeroSetting?.AvailableEntries;
                if (entries == null) return;
                try
                {
                    // never in multiplayer: the other clients would get a commander id they do not know
                    var setup = KingArt.GameCore.ServiceLocator.GetService<Assets.Code.GameSetupService>()?.CurrentSetup;
                    if (setup != null && setup.IsMultiplayer) return;
                }
                catch
                {
                }
                var bsetup = __instance.AssignedSetupSlot?.BattleSetup;
                bool tyrFaction = bsetup != null && bsetup.ChosenFaction == Faction7.Tyranids;
                int fsid = bsetup == null ? -1 : (int)bsetup.BattleSlotId;
                if (!tyrFaction && fsid >= 0 && ForceInLobby.Contains(fsid) && SwitchedFaction.Add(fsid))
                {
                    // test: pick "Tyranids" in the faction list the way a player would
                    __instance.AssignedSetupSlot.SwitchFaction(Faction7.Tyranids);
                    Plugin.Note($"lobby: slot {fsid} switched to faction Tyranids");
                    return;
                }

                bool ork = tyrFaction;
                string icon = null;
                for (int i = 0; i < entries.Count; i++)
                {
                    var t = entries[i]?.Text;
                    if (t == null) continue;
                    if (Heroes.ContainsKey(t)) return; // already there
                    if (tyrFaction) continue;
                    if (t.StartsWith("unit_ork_", StringComparison.OrdinalIgnoreCase))
                    {
                        ork = true;
                        icon ??= entries[i].Icon;
                    }
                }

                // Tyranid commanders belong to the Tyranid faction entry only (Ork slots keep their own list)
                if (!tyrFaction) return;
                foreach (var kv in Heroes)
                {
                    string ic = icon;
                    for (int i = 0; i < entries.Count; i++)
                    {
                        if (entries[i]?.Text == kv.Value.ork)
                        {
                            ic = entries[i].Icon;
                            break;
                        }
                    }

                    var model = kv.Key == "unit_tyr_broodlord" ? "broodlord" : "hive_tyrant";
                    var e = new DropDownImageEntry(kv.Key, System.IO.File.Exists(System.IO.Path.Combine(Plugin.Dir, "cards", model + ".png")) ? Cards.Prefix + model : ic);
                    try
                    {
                        e.TooltipTitle = kv.Value.name;
                        e.TooltipContent = kv.Value.blurb;
                    }
                    catch
                    {
                    }

                    entries.Add(e);
                }

                var slot = __instance.AssignedSetupSlot;
                int sid = slot?.BattleSetup == null ? -1 : (int)slot.BattleSetup.BattleSlotId;
                ShowChosen(__instance);
                Plugin.Note($"lobby: Tyranid commanders added to slot {sid} (dropdown pictures so far {Cards.DropLoads}, image loads {Cards.SyncLoads}/{Cards.AsyncLoads})");
                if (tyrFaction)
                {
                    // Tyranids have no Ork commanders: the Tyranid ones are the whole list
                    for (int i = entries.Count - 1; i >= 0; i--)
                    {
                        var t = entries[i]?.Text;
                        if (t == null || !Heroes.ContainsKey(t)) entries.RemoveAt(i);
                    }

                    var chosen = bsetup.ChosenHeroIdentifiers;
                    if (chosen == null || chosen.Count == 0 || chosen[0] == null || !Heroes.ContainsKey(chosen[0])) Select(__instance, "unit_tyr_hivetyrant");
                }
                else if (sid >= 0 && ForceInLobby.Contains(sid) && Forced.Add(__instance.Pointer))
                {
                    Select(__instance, "unit_tyr_hivetyrant");
                }
            }
            catch (Exception e)
            {
                Plugin.Note("RefreshFactionHeroes hook failed: " + e);
            }
        }

        /// <summary>PlayerSlotViewModel.OnFactionHeroChanged prefix: take over when a Tyranid commander is picked.</summary>
        public static bool OnFactionHeroChanged(PlayerSlotViewModel __instance, DropDownImageEntry __0)
        {
            if (__0 == null || __0.Text == null || !Heroes.ContainsKey(__0.Text)) return true;
            Select(__instance, __0.Text);
            return false;
        }

        /// <summary>The game picks the shown commander icon before our entries exist: set it for a Tyranid choice.</summary>
        static void ShowChosen(PlayerSlotViewModel vm)
        {
            try
            {
                var heroes = vm.AssignedSetupSlot?.BattleSetup?.ChosenHeroIdentifiers;
                var setting = vm.FactionHeroSetting;
                if (heroes == null || setting == null || heroes.Count == 0) return;
                var id = heroes[0];
                if (id == null || !Heroes.ContainsKey(id)) return;
                var entries = setting.AvailableEntries;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (entries[i]?.Text == id)
                    {
                        setting.Icon = entries[i].Icon;
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Note("ShowChosen: " + e.Message);
            }
        }

        static void Select(PlayerSlotViewModel vm, string id)
        {
            try
            {
                var setupSlot = vm.AssignedSetupSlot;
                if (setupSlot == null) return;
                setupSlot.ChangeFactionHero(id);
                var bs = setupSlot.BattleSetup;
                if (bs != null)
                {
                    if (bs.ChosenHeroIdentifiers == null) bs.ChosenHeroIdentifiers = new Il2CppSystem.Collections.Generic.List<string>();
                    if (!bs.ChosenHeroIdentifiers.Contains(id))
                    {
                        bs.ChosenHeroIdentifiers.Clear();
                        bs.ChosenHeroIdentifiers.Add(id);
                    }
                }

                ShowChosen(vm);
                Plugin.Note($"lobby: slot {(bs == null ? -1 : (int)bs.BattleSlotId)} chose {id}");
            }
            catch (Exception e)
            {
                Plugin.Note("selecting " + id + " failed: " + e);
            }
        }
    }
}
