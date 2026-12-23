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
            var fx = typeof(KingArt.BattleLib.Config.FactionExtensions);
            Pre(h, AccessTools.Method(fx, "AsFlag"), nameof(AsFlag));
            Pre(h, AccessTools.Method(fx, "FactionNameLocaKey"), nameof(NameLocaKey));
            Pre(h, AccessTools.Method(fx, "Icon"), nameof(Icon));
            foreach (var n in new[] { "GetFactionDefaultColor", "GetFactionDefaultSubfaction", "GetFactionDefaultUnitCardSubfaction", "GetShortcutName",
                         "HasResourceType", "IngameHUDAtlasIconPrefix", "ShowBuildButton" })
                Pre(h, AccessTools.Method(fx, n), nameof(AsOrk));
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

        public static void AsOrk(ref Faction __0)
        {
            if (__0 == Tyranids)
            {
                Asked++;
                __0 = Faction.Ork;
            }
        }
    }
}
