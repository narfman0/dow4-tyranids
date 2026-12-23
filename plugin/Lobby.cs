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
            ["unit_tyr_hivetyrant"] = ("unit_ork_warbossuniq_default", "Hive Tyrant (Tyranids)", "Plays the Tyranids. Synapse beast commanding the swarm (Warboss rules)."),
            ["unit_tyr_broodlord"] = ("unit_ork_bbossuniq_default", "Broodlord (Tyranids)", "Plays the Tyranids. Genestealer patriarch (Beastboss rules)."),
            ["unit_tyr_swarmlord"] = ("unit_ork_bbosssquiguniq_default", "Swarmlord (Tyranids)", "Plays the Tyranids. The Hive Mind's general (Beastboss on Squig rules)."),
        };

        static readonly HashSet<int> BattleSlots = new HashSet<int>();
        internal static Game CurrentGame;
        internal static readonly HashSet<int> ForceInLobby = new HashSet<int>(); // test: pick a Tyranid commander for these slots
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
        public static void SetupBattle(Game __instance, BattleSetup __4, bool __5)
        {
            CurrentGame = __instance;
            BattleSlots.Clear();
            SpawnTest.Reset();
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
                foreach (var s in slots)
                {
                    if (s == null) continue;
                    int id = (int)s.BattleSlotId;
                    bool tyr = false;
                    var heroes = s.ChosenHeroIdentifiers;
                    if (heroes != null)
                    {
                        for (int i = 0; i < heroes.Count; i++)
                        {
                            var h = heroes[i];
                            if (h != null && Heroes.TryGetValue(h, out var twin))
                            {
                                heroes[i] = twin.ork;
                                tyr = true;
                            }
                        }
                    }

                    if (tyr && s.ChosenFaction != Faction.Ork)
                    {
                        Plugin.Note($"slot {id} picked a Tyranid commander but plays {s.ChosenFaction}; setting Orks");
                        s.ChosenFaction = Faction.Ork;
                    }

                    if (!tyr && Plugin.IsConfigSlot(id) && s.ChosenFaction == Faction.Ork) tyr = true;
                    if (tyr) BattleSlots.Add(id);
                    Plugin.Note($"battle slot {id}: {s.ChosenFaction}, heroes [{(heroes == null ? "" : string.Join(",", ToList(heroes)))}], AI {s.AIType}{(tyr ? ", TYRANIDS" : "")}");
                }
            }
            catch (Exception e)
            {
                Plugin.Note("SetupBattle hook failed: " + e);
            }

            if (BattleSlots.Count > 0) Units.Prepare();
            else Units.Remove();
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
                Overlay.ReleaseAll();
            }
            catch
            {
            }

            BattleSlots.Clear();
            CurrentGame = null;
            Units.Remove();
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
                bool ork = false;
                string icon = null;
                for (int i = 0; i < entries.Count; i++)
                {
                    var t = entries[i]?.Text;
                    if (t == null) continue;
                    if (Heroes.ContainsKey(t)) return; // already there
                    if (t.StartsWith("unit_ork_", StringComparison.OrdinalIgnoreCase))
                    {
                        ork = true;
                        icon ??= entries[i].Icon;
                    }
                }

                if (!ork) return;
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
                Plugin.Note($"lobby: Tyranid commanders added to slot {sid}");
                if (sid >= 0 && ForceInLobby.Contains(sid) && Forced.Add(__instance.Pointer))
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
