using System;
using System.Collections.Generic;
using HarmonyLib;
using KingArt.BattleLib.Config;

namespace DoW4Tyranids
{
    /// <summary>
    /// "Tyranids" as its own entry in the lobby's faction list (enum value 7, which the game does not have).
    /// Only the lobby sees 7: the Game.SetupBattle prefix turns it into Orks + a Tyranid slot before the battle is built.
    /// Faction helpers are answered as for Orks, except name and icon.
    /// </summary>
    internal static class Faction7
    {
        internal const Faction Tyranids = (Faction)7;
        internal const string NameKey = "faction_tyranids_name";
        internal static int Listed, Asked;

        public static void Install(Harmony h)
        {
            Post(h, AccessTools.Method(typeof(BattleSlotConfig), "GetAvailableFactionsAsList"), nameof(AvailableFactions));
            _h = h;
            // the faction helpers are hot and called off the main thread during battle start (patched there they crash
            // the game): patch them only while the lobby is open
            var arm = AccessTools.Method(typeof(Assets.Code.UI.com.kingart.dow.ui.Party.PlayerSlotViewModel), "AssignGameSetupSlot");
            if (arm != null) h.Patch(arm, prefix: new HarmonyMethod(typeof(Faction7), nameof(Arm)));
            Plugin.Note("faction 7: helpers patched while the lobby is open");
        }

        static Harmony _h;
        static readonly List<System.Reflection.MethodBase> Armed = new List<System.Reflection.MethodBase>();

        public static void Arm()
        {
            if (Armed.Count > 0 || _h == null) return;
            var fx = typeof(KingArt.BattleLib.Config.FactionExtensions);
            void P(string n, string prefix)
            {
                var m = AccessTools.Method(fx, n);
                if (m == null) return;
                try
                {
                    _h.Patch(m, prefix: new HarmonyMethod(typeof(Faction7), prefix));
                    Armed.Add(m);
                }
                catch (Exception e)
                {
                    Plugin.Note($"could not hook {n}: {e.Message}");
                }
            }

            P("AsFlag", nameof(AsFlag));
            P("FactionNameLocaKey", nameof(NameLocaKey));
            P("Icon", nameof(Icon));
            // Only these three. The other helpers are not asked for the lobby's rows, and a patch on them breaks the game:
            // GetFactionDefaultSubfaction, ...UnitCardSubfaction, GetFactionDefaultColor, HasResourceType, GetShortcutName and
            // IngameHUDAtlasIconPrefix begin with short jumps inside the bytes a patch overwrites (first jump: Space Marines),
            // and PrewarmPoolsTask asks the first of them while a battle loads: stock Labyrinth from the lobby crashed there.
            // ShowBuildButton is "return true", code that the compiler shares between about 1100 methods.
            Plugin.Note($"faction 7: lobby helpers armed ({Armed.Count})");
        }

        /// <summary>Game.SetupBattle: the battle never sees faction 7.</summary>
        public static void Disarm()
        {
            if (Armed.Count == 0 || _h == null) return;
            foreach (var m in Armed)
            {
                try
                {
                    _h.Unpatch(m, HarmonyPatchType.Prefix, _h.Id);
                }
                catch (Exception e)
                {
                    Plugin.Note($"could not unhook {m.Name}: {e.Message}");
                }
            }

            Plugin.Note($"faction 7: lobby helpers disarmed ({Armed.Count})");
            Armed.Clear();
        }

        static void Pre(Harmony h, System.Reflection.MethodBase m, string prefix)
        {
            try
            {
                h.Patch(m, prefix: new HarmonyMethod(typeof(Faction7), prefix));
                Plugin.Note($"hooked {m.DeclaringType?.Name}.{m.Name}");
            }
            catch (Exception e)
            {
                Plugin.Note($"could not hook {m?.Name}: {e.Message}");
            }
        }

        static void Post(Harmony h, System.Reflection.MethodBase m, string postfix)
        {
            try
            {
                h.Patch(m, postfix: new HarmonyMethod(typeof(Faction7), postfix));
                Plugin.Note($"hooked {m.DeclaringType?.Name}.{m.Name}");
            }
            catch (Exception e)
            {
                Plugin.Note($"could not hook {m?.Name}: {e.Message}");
            }
        }

        internal static bool Multiplayer()
        {
            try
            {
                var setup = KingArt.GameCore.ServiceLocator.GetService<Assets.Code.GameSetupService>()?.CurrentSetup;
                return setup != null && setup.IsMultiplayer;
            }
            catch
            {
                return false;
            }
        }

        public static void AvailableFactions(Il2CppSystem.Collections.Generic.List<Faction> __result)
        {
            try
            {
                if (__result == null || !__result.Contains(Faction.Ork) || __result.Contains(Tyranids) || Multiplayer()) return;
                __result.Add(Tyranids);
                Listed++;
            }
            catch
            {
            }
        }

        public static bool AsFlag(Faction __0, ref FactionFlags __result)
        {
            if (__0 != Tyranids) return true;
            Asked++;
            __result = (FactionFlags)(1 << (int)Faction.Ork);
            return false;
        }

        public static bool NameLocaKey(Faction __0, ref string __result)
        {
            if (__0 != Tyranids) return true;
            Asked++;
            __result = NameKey;
            return false;
        }

        public static bool Icon(Faction __0, ref string __result)
        {
            if (__0 != Tyranids) return true;
            Asked++;
            __result = Cards.Prefix + "faction";
            return false;
        }
    }
}
