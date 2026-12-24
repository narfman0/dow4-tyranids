using System;
using System.Collections.Generic;
using HarmonyLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Messages.Public;
using KingArt.BattleLib.Public.Resources.FactionResourceBrokers;
using KingArt.BattleLib.Resources;
using KingArt.BattleLib.Statistic;

namespace DoW4Tyranids
{
    /// <summary>
    /// Biomass, the Tyranid resource. Tyranid slots ride the Ork rules, so their faction resource is the
    /// Waaagh! slot (ResourceType.Waaagh: same meter, levels and ability costs). For Tyranid slots every
    /// Ork income of the OrkResourceBroker is switched off (damage-dealt thresholds, reinforced models,
    /// veterancy, captured points) and Biomass comes from devouring: each enemy model, vehicle, structure
    /// or hero their units kill. Gains are collected from EntityRemovedMessage (StatisticSystem handler)
    /// and granted in the broker's own Plan step. Ork slots and the shared config are untouched.
    /// </summary>
    internal static class Biomass
    {
        // per kill, by what died (the Ork meter runs 0-70; Orks get ~+1 per 500-1700 damage dealt early on)
        internal static float PerModel = 0.15f, PerVehicle = 1.5f, PerStructure = 2f, PerManable = 0.5f, PerHero = 3f;
        static readonly Dictionary<int, float> Pending = new Dictionary<int, float>();
        internal static readonly Dictionary<int, float> Granted = new Dictionary<int, float>();
        internal static readonly Dictionary<int, int> Kills = new Dictionary<int, int>();
        internal static int Blocked;
        static int _logged;
        internal static bool On = true;

        public static void Install(Harmony h)
        {
            if (!On) return;
            var ork = typeof(OrkResourceBroker);
            Patch(h, ork, "Plan", nameof(Plan));
            foreach (var m in new[] { "FinalizeTick", "OnEntitySpawned", "OnVeterancyLevelGained", "OnBattleSlotChanged" })
                Patch(h, ork, m, nameof(OrkOnly));
            try
            {
                h.Patch(AccessTools.Method(typeof(StatisticSystem), "OnEntityRemoved"), postfix: new HarmonyMethod(typeof(Biomass), nameof(Removed)));
                Plugin.Note("hooked StatisticSystem.OnEntityRemoved (biomass)");
            }
            catch (Exception e)
            {
                Plugin.Note("biomass: could not hook OnEntityRemoved: " + e.Message);
            }
        }

        static void Patch(Harmony h, Type t, string method, string prefix)
        {
            try
            {
                h.Patch(AccessTools.Method(t, method), prefix: new HarmonyMethod(typeof(Biomass), prefix));
                Plugin.Note($"hooked {t.Name}.{method} (biomass)");
            }
            catch (Exception e)
            {
                Plugin.Note($"biomass: could not hook {t.Name}.{method}: {e.Message}");
            }
        }

        public static void Reset()
        {
            Pending.Clear();
            Granted.Clear();
            Kills.Clear();
            Blocked = 0;
            _logged = 0;
        }

        /// <summary>Ork income handlers: skipped for Tyranid slots.</summary>
        public static bool OrkOnly(OrkResourceBroker __instance)
        {
            if (!Plugin.IsTyranidSlot((int)__instance.BattleSlotId)) return true;
            Blocked++;
            return false;
        }

        /// <summary>Broker Plan: Ork damage income for Orks; devoured biomass for Tyranids.</summary>
        public static bool Plan(OrkResourceBroker __instance)
        {
            int s = (int)__instance.BattleSlotId;
            if (!Plugin.IsTyranidSlot(s)) return true;
            if (Pending.TryGetValue(s, out var a) && a > 0f)
            {
                Pending[s] = 0f;
                try
                {
                    Battle.ResourceSystem.GrantResource(__instance.BattleSlotId, ResourceType.Waaagh, ResourceChangeReason.Kill, a, false, -1, default);
                    Granted[s] = (Granted.TryGetValue(s, out var g) ? g : 0f) + a;
                }
                catch (Exception e)
                {
                    if (_logged++ < 5) Plugin.Note("biomass grant: " + e.Message);
                }
            }

            return false;
        }

        public static void Removed(EntityRemovedMessage __0)
        {
            try
            {
                var m = __0;
                if (m == null || m.RemovalType != EntityRemovalType.FatalDamage) return;
                int killer = (int)m.AttackerBattleSlotId, victim = (int)m.BattleSlotId;
                if (killer <= 0 || victim <= 0 || killer == victim || !Plugin.IsTyranidSlot(killer)) return;
                float v = m.EntityType switch
                {
                    EntityType.Model => PerModel,
                    EntityType.Vehicle => PerVehicle,
                    EntityType.Structure => PerStructure,
                    EntityType.ManableStructure => PerManable,
                    EntityType.DownedHero => PerHero,
                    _ => 0f,
                };
                if (v <= 0f) return;
                Pending[killer] = (Pending.TryGetValue(killer, out var p) ? p : 0f) + v;
                Kills[killer] = (Kills.TryGetValue(killer, out var k) ? k : 0) + 1;
                if (_logged++ < 8) Plugin.Note($"biomass: slot {killer} devoured {m.EntityType} of slot {victim} (+{v})");
            }
            catch (Exception e)
            {
                if (_logged++ < 5) Plugin.Note("biomass: " + e.Message);
            }
        }

        internal static string Status()
        {
            var parts = new List<string>();
            foreach (var kv in Granted) parts.Add($"{kv.Key}:+{kv.Value:0.0}/{(Kills.TryGetValue(kv.Key, out var k) ? k : 0)}k");
            return $"biomass [{string.Join(" ", parts)}] ork-income-blocked {Blocked}";
        }
    }
}
