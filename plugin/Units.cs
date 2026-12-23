using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using HarmonyLib;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Data.Overrides;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Production;
using KingArt.BattleLib.Resources;
using KingArt.Data;
using KingArt.ListWrapper;
using U = UnityEngine.Object;

namespace DoW4Tyranids
{
    /// <summary>
    /// Own Tyranid units: clones of Ork units (data/units.json) with their own identifiers and numbers.
    /// Production buildings get the clone as an extra option; a RegisterProducer prefix gives Tyranid slots the clone
    /// and Ork slots the original. The skirmish AI keeps thinking in Ork ids: its lookups are translated per slot.
    /// </summary>
    internal static class Units
    {
        internal class Spec
        {
            public string Id, Donor, Card;
            public float Squad = 1, Hp = 1, Speed = 1, Damage = 1, Cost = 1, Time = 1;
        }

        internal static readonly List<Spec> Specs = new List<Spec>();
        internal static readonly Dictionary<string, string> OrkToTyr = new Dictionary<string, string>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, string> TyrToOrk = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<string, UnitData> Made = new Dictionary<string, UnitData>();
        static readonly List<(StructureData s, UnitBuildOptionData b, string owner)> Added = new List<(StructureData, UnitBuildOptionData, string)>();
        static bool _failed;
        /// <summary>Clone model/vehicle identifier -> donor's (the overlay mapping is keyed by donor models).</summary>
        internal static readonly Dictionary<string, string> ModelAlias = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        internal static int Swapped, Kept, AiMapped, TagMapped;

        public static void Load(string dir)
        {
            var p = Path.Combine(dir, "units.json");
            if (!File.Exists(p)) return;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(p));
                foreach (var e in doc.RootElement.GetProperty("units").EnumerateArray())
                {
                    var s = new Spec { Id = e.GetProperty("id").GetString(), Donor = e.GetProperty("donor").GetString() };
                    if (e.TryGetProperty("card", out var c)) s.Card = c.GetString();
                    float F(string k, float d) => e.TryGetProperty(k, out var v) ? v.GetSingle() : d;
                    s.Squad = F("squad", 1);
                    s.Hp = F("hp", 1);
                    s.Speed = F("speed", 1);
                    s.Damage = F("damage", 1);
                    s.Cost = F("cost", 1);
                    s.Time = F("time", 1);
                    Specs.Add(s);
                    OrkToTyr[s.Donor] = s.Id;
                    TyrToOrk[s.Id] = s.Donor;
                    foreach (var suffix in new[] { "_name", "_description", "_role" }) Names.Alias(s.Donor + suffix, s.Id + suffix);
                }
            }
            catch (Exception e)
            {
                Plugin.Note("units.json unreadable: " + e.Message);
            }

            Plugin.Note($"units: {Specs.Count}");
        }

        public static void Install(Harmony h)
        {
            if (Specs.Count == 0) return;
            Patch(h, AccessTools.Method(typeof(ProductionSystem), "RegisterProducer",
                new[] { typeof(int), typeof(string), typeof(BattleSlotId), typeof(UnitBuildOptionSimulationData) }), nameof(RegisterProducer));
            Patch(h, AccessTools.Method(typeof(ProductionSystem), "RemoveProducer",
                new[] { typeof(int), typeof(string), typeof(BattleSlotId), typeof(UnitBuildOptionSimulationData) }), nameof(RegisterProducer));
            var agent = typeof(KingArt.BattleLib.AI.Skirmish.Purchase.AbstractUnitAgent);
            foreach (var m in AccessTools.GetDeclaredMethods(agent))
            {
                if ((m.Name == "CanProduceUnit" || m.Name == "CanProduceUnit_Constructions") && m.GetParameters().Length > 0 &&
                    m.GetParameters()[0].ParameterType == typeof(string) && !m.IsStatic)
                    Patch(h, m, nameof(AgentAlias));
            }

            // the AI plans in Ork ids: every blackboard question about a unit id is asked in the slot's own ids
            var bb = typeof(KingArt.BattleLib.AI.Skirmish.Blackboard);
            var first = new HashSet<string> { "AllowedToProduceUnit", "FindAnyProductionOption", "FindAnyReserveProductionOption", "FindProductionOptions",
                "OwnsUnit", "PostConsideredUnitProduction", "PostPlannedUnitProduction" };
            var second = new HashSet<string> { "CanStructureProduceUnit", "CanUpgradedBuildingProduceUnit" };
            foreach (var m in AccessTools.GetDeclaredMethods(bb))
            {
                if (m.IsStatic) continue;
                var ps = m.GetParameters();
                if (first.Contains(m.Name) && ps.Length >= 1 && ps[0].ParameterType == typeof(string)) Patch(h, m, nameof(BlackboardAlias1));
                if (second.Contains(m.Name) && ps.Length >= 2 && ps[1].ParameterType == typeof(string)) Patch(h, m, nameof(BlackboardAlias2));
            }

            var cua = typeof(KingArt.BattleLib.AI.Skirmish.Purchase.CombatUnitAgent);
            var sc = AccessTools.Method(cua, "ShouldConsiderUnit");
            if (sc != null) Patch(h, sc, nameof(AgentAlias));

            var util = AccessTools.TypeByName("KingArt.BattleLib.Util.BattlePlanUtil");
            var tagList = util == null ? null : AccessTools.Method(util, "GetSpawnUnitByTagIdentifierList");
            if (tagList != null)
            {
                try
                {
                    h.Patch(tagList, postfix: new HarmonyMethod(typeof(Units), nameof(TagListPostfix)));
                    Plugin.Note("hooked BattlePlanUtil.GetSpawnUnitByTagIdentifierList");
                }
                catch (Exception e)
                {
                    Plugin.Note("could not hook tag list: " + e.Message);
                }
            }
        }

        static void Patch(Harmony h, System.Reflection.MethodBase m, string prefix)
        {
            try
            {
                h.Patch(m, prefix: new HarmonyMethod(typeof(Units), prefix));
                Plugin.Note($"hooked {m.DeclaringType?.Name}.{m.Name}({m.GetParameters().Length})");
            }
            catch (Exception e)
            {
                Plugin.Note($"could not hook {m?.Name}: {e.Message}");
            }
        }

        static IEnumerable<T> Find<T>(SystemDataList data) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
        {
            foreach (var item in data._list)
            {
                var o = item?.TryCast<T>();
                if (o != null) yield return o;
            }
        }

        /// <summary>Called from the Game.SetupBattle prefix when the battle has Tyranid slots.</summary>
        public static void Prepare()
        {
            if (_failed || Specs.Count == 0) return;
            Remove();
            Swapped = Kept = AiMapped = TagMapped = 0;
            foreach (var s in Specs)
            {
                if (Made.ContainsKey(s.Id)) continue;
                try
                {
                    Made[s.Id] = Define(s);
                }
                catch (Exception e)
                {
                    Plugin.Note($"unit {s.Id} not made: {e}");
                }
            }

            try
            {
                AddOptions();
            }
            catch (Exception e)
            {
                Plugin.Note("production options failed: " + e);
            }
        }

        static UnitData Define(Spec spec)
        {
            if (!UnitData.TryGetData(spec.Donor, out var src)) throw new Exception("no donor " + spec.Donor);
            var u = U.Instantiate(src);
            if (u.SimulationData.Pointer == src.SimulationData.Pointer || u.UnitySystemData.Pointer == src.UnitySystemData.Pointer ||
                (u.Vehicles.Count > 0 && u.Vehicles[0].Pointer == src.Vehicles[0].Pointer) ||
                (u.Models.Count > 0 && u.Models[0].Pointer == src.Models[0].Pointer)) throw new Exception("shallow unit clone");
            u.name = u._identifier = spec.Id;
            var short_ = spec.Id.Substring("unit_tyr_".Length);
            int donorHp = SafeHp(src);
            int k = 0, before = 0, after = 0;
            float speed0 = 0, speed1 = 0;
            for (int i = 0; i < u.Vehicles.Count; i++)
            {
                var srcVeh = u.Vehicles[i].Vehicle;
                var v = U.Instantiate(srcVeh);
                if (v.SimulationData.Pointer == srcVeh.SimulationData.Pointer) throw new Exception("shallow vehicle clone");
                v.name = v._identifier = $"md_tyr_{short_}" + (i == 0 ? "" : "_" + i);
                ModelAlias[v._identifier] = srcVeh._identifier;
                var vs = v.SimulationData;
                int mh = vs._maxHealth;
                ScaleInt(vs._skirmishOverrides, "OVERRIDE_KEY_Health", ref mh, spec.Hp);
                vs._maxHealth = mh;
                speed0 = vs.MotionSpeed;
                vs.MotionSpeed *= spec.Speed;
                speed1 = vs.MotionSpeed;
                k += CloneWeapons(v.UnitySystemData, short_, ref k, spec.Damage);
                v.Register();
                u.Vehicles[i].Vehicle = v;
                before += u.Vehicles[i].Amount;
                if (u.Vehicles[i].Amount > 1) u.Vehicles[i].Amount = Math.Max(1, (int)Math.Round(u.Vehicles[i].Amount * spec.Squad));
                after += u.Vehicles[i].Amount;
            }

            for (int i = 0; i < u.Models.Count; i++)
            {
                var srcM = u.Models[i].Model;
                var m = U.Instantiate(srcM);
                if (m.SimulationData.Pointer == srcM.SimulationData.Pointer) throw new Exception("shallow model clone");
                m.name = m._identifier = $"md_tyr_{short_}" + (i == 0 ? "" : "_" + i);
                ModelAlias[m._identifier] = srcM._identifier;
                var ms = m.SimulationData;
                int mh = ms._maxHealth;
                ScaleInt(ms._skirmishOverrides, "OVERRIDE_KEY_Health", ref mh, spec.Hp);
                ms._maxHealth = mh;
                k += CloneWeapons(m.UnitySystemData, short_, ref k, spec.Damage);
                m.Register();
                // speeds are filled in by registration
                speed0 = ms.RunSpeed;
                ms.RunSpeed *= spec.Speed;
                ms.ChargeSpeed *= spec.Speed;
                ms.CombatSpeed *= spec.Speed;
                speed1 = ms.RunSpeed;
                u.Models[i].Model = m;
                before += u.Models[i].Amount;
                if (u.Models[i].Amount > 1) u.Models[i].Amount = Math.Max(1, (int)Math.Round(u.Models[i].Amount * spec.Squad));
                after += u.Models[i].Amount;
            }

            k += CloneWeapons(u.UnitySystemData, short_, ref k, spec.Damage);
            u.SpawnlordTags?.Clear();
            var s = u.SimulationData;
            float up = s._requisitionUpkeep;
            if (s._skirmishOverrides != null && s._skirmishOverrides.TryGetFloatOverride("OVERRIDE_KEY_RequisitionUpkeep", out var o)) up = o;
            s._skirmishOverrides?.ClearFloatOverride("OVERRIDE_KEY_RequisitionUpkeep");
            s._requisitionUpkeep = up * spec.Cost;
            foreach (var ui in Find<UIEntityData>(u.UnitySystemData))
            {
                ui.LocaKeyNameOverride = ui.LocaKeyDescriptionOverride = ui.LocaKeyRoleOverride = spec.Id;
                ui._cachedLocaKeyName = ui._cachedLocaKeyDescription = ui._cachedLocaKeyRole = null;
                ui.SubFactionOverrides?.Clear();
                if (!string.IsNullOrEmpty(spec.Card)) ui.CardIdentifier = ui.CardSquareIdentifier = Cards.Prefix + spec.Card;
            }

            u.Register();
            int hp = SafeHp(u);
            Plugin.Note($"unit {spec.Id} from {spec.Donor}: models {before} -> {after}, HP {donorHp} -> {hp}, " +
                        $"speed {speed0:0.0} -> {speed1:0.0}, weapons cloned {k}, registered {UnitSimulationData.HasEntry(spec.Id)}");
            return u;
        }

        static int CloneWeapons(SystemDataList list, string short_, ref int k, float mult)
        {
            if (list == null || Math.Abs(mult - 1f) < 0.001f) return 0;
            int n = 0;
            foreach (var w in Find<WeaponData>(list))
            {
                var ws = w.WeaponSharedData;
                if (ws == null) continue;
                var g = U.Instantiate(ws);
                g.name = g._identifier = $"wpn_tyr_{short_}_{k + n}";
                float dmg = g.Damage;
                ScaleFloat(g._skirmishOverrides, "OVERRIDE_KEY_Damage", ref dmg, mult);
                g.Damage = dmg;
                g.Register();
                w.WeaponSharedData = g;
                n++;
            }

            return n;
        }

        static int SafeHp(UnitData u)
        {
            try
            {
                return (int)u.SimulationData.GetMaxHealth();
            }
            catch
            {
                return -1;
            }
        }

        static void ScaleInt(SkirmishOverrideCollection c, string key, ref int field, float mult)
        {
            if (c != null && c.TryGetIntOverride(key, out var v)) c.SetIntOverride(key, (int)Math.Round(v * mult));
            field = (int)Math.Round(field * mult);
        }

        static void ScaleFloat(SkirmishOverrideCollection c, string key, ref float field, float mult)
        {
            if (c != null && c.TryGetFloatOverride(key, out var v)) c.SetFloatOverride(key, v * mult);
            field *= mult;
        }

        static ResourceCost[] ScaleCost(ResourceCost[] cost, float mult)
        {
            if (cost == null) return null;
            var r = new ResourceCost[cost.Length];
            for (int i = 0; i < cost.Length; i++) r[i] = new ResourceCost(cost[i].TypeOfResource, (float)Math.Round(cost[i].Amount * mult));
            return r;
        }

        static void AddOptions()
        {
            int n = 0;
            foreach (var kv in StructureData.DataByName)
            {
                var sd = kv.Value;
                var owner = kv.Key;
                if (sd == null || owner == null || !owner.StartsWith("bdg_ork_", StringComparison.Ordinal)) continue;
                var opts = new List<UnitBuildOptionData>(Find<UnitBuildOptionData>(sd.UnitySystemData));
                foreach (var src in opts)
                {
                    var unitId = src.UnitIdentifier;
                    if (unitId == null || !OrkToTyr.TryGetValue(unitId, out var tyrId) || !Made.TryGetValue(tyrId, out var unit)) continue;
                    var spec = Specs.Find(x => x.Id == tyrId);
                    var b = src.MemberwiseClone().Cast<UnitBuildOptionData>();
                    var sim = src.SimulationData.MemberwiseClone().Cast<UnitBuildOptionSimulationData>();
                    b.SimulationData = sim;
                    b.Id = StableGuid(owner + "|" + tyrId);
                    b.Unit = unit;
                    sim.UnitIdentifier = tyrId;
                    var oc = new SkirmishOverrideCollection();
                    var so = src.SimulationData._skirmishOverrides;
                    float time = src.SimulationData._buildTime;
                    var cost = src.SimulationData._buildCost;
                    if (so != null)
                    {
                        if (so.TryGetFloatOverride("OVERRIDE_KEY_Duration", out var t)) time = t;
                        if (so.TryGetResourceCostsOverride("OVERRIDE_KEY_ResourceCost", out var rc) && rc != null) cost = rc;
                    }

                    sim._skirmishOverrides = oc;
                    sim._buildTime = time * spec.Time;
                    sim._buildCost = ScaleCost(cost, spec.Cost);
                    sim._cachedCombinedBuildCost = null;
                    int before = UnitBuildOptionSimulationData.AllEntries(owner).Count;
                    sd.UnitySystemData._list.Add(b.Cast<IAbstractSystemData>());
                    b.Register(sd.SimulationData.SystemData, owner);
                    sim.SpawnsBuildingInsteadOfUnit = false;
                    if (UnitBuildOptionSimulationData.AllEntries(owner).Count == before) sim.Register(owner);
                    Added.Add((sd, b, owner));
                    n++;
                    Plugin.Note($"option {owner}: {tyrId} (time {sim._buildTime:0}, cost {CostText(sim._buildCost)}; donor {time:0}, {CostText(cost)})");
                }
            }

            Plugin.Note($"production options added: {n}");
        }

        static string CostText(ResourceCost[] c)
        {
            if (c == null) return "-";
            var parts = new List<string>();
            foreach (var x in c) parts.Add($"{x.TypeOfResource} {x.Amount:0}");
            return string.Join(" + ", parts);
        }

        static string StableGuid(string s)
        {
            using var md5 = System.Security.Cryptography.MD5.Create();
            return new Guid(md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes("dow4-tyranids|" + s))).ToString();
        }

        /// <summary>Game.UnloadBattle / next SetupBattle: take the extra options out again (unit clones stay registered).</summary>
        public static void Remove()
        {
            foreach (var (sd, b, owner) in Added)
            {
                try
                {
                    sd.UnitySystemData._list.Remove(b.Cast<IAbstractSystemData>());
                    sd.SimulationData.SystemData.Remove(b.SimulationData);
                    UnitBuildOptionSimulationData.DataByOwner.Remove(owner, b.SimulationData);
                    UnitBuildOptionData.DataByIdentifier.Remove(owner, b);
                }
                catch (Exception e)
                {
                    Plugin.Note("option removal: " + e.Message);
                }
            }

            if (Added.Count > 0) Plugin.Note($"production options removed: {Added.Count}");
            Added.Clear();
        }

        /// <summary>RegisterProducer/RemoveProducer prefix: Tyranid slots get the clone, everyone else the original.</summary>
        public static bool RegisterProducer(BattleSlotId __2, UnitBuildOptionSimulationData __3)
        {
            try
            {
                var id = __3?.UnitIdentifier;
                if (id == null || Added.Count == 0) return true;
                bool tyrSlot = Plugin.IsTyranidSlot((int)__2);
                if (TyrToOrk.ContainsKey(id))
                {
                    if (tyrSlot) Swapped++;
                    return tyrSlot;
                }

                if (tyrSlot && OrkToTyr.TryGetValue(id, out var t) && Made.ContainsKey(t))
                {
                    Kept++;
                    return false;
                }
            }
            catch
            {
            }

            return true;
        }

        static string Translate(int slot, string id)
        {
            if (id == null) return null;
            if (Plugin.IsTyranidSlot(slot)) return OrkToTyr.TryGetValue(id, out var t) && Made.ContainsKey(t) ? t : id;
            return TyrToOrk.TryGetValue(id, out var o) ? o : id;
        }

        public static void AgentAlias(KingArt.BattleLib.AI.Skirmish.Purchase.AbstractUnitAgent __instance, ref string __0)
        {
            try
            {
                if (Added.Count == 0 || __0 == null) return;
                var bb = __instance._blackBoard;
                if (bb == null) return;
                var n = Translate((int)bb.BattleSlotId, __0);
                if (!ReferenceEquals(n, __0))
                {
                    __0 = n;
                    AiMapped++;
                }
            }
            catch
            {
            }
        }

        internal static int BbMapped;

        public static void BlackboardAlias1(KingArt.BattleLib.AI.Skirmish.Blackboard __instance, ref string __0)
        {
            try
            {
                if (Added.Count == 0 || __0 == null) return;
                var n = Translate((int)__instance.BattleSlotId, __0);
                if (!ReferenceEquals(n, __0)) BbMapped++;
                __0 = n;
            }
            catch
            {
            }
        }

        public static void BlackboardAlias2(KingArt.BattleLib.AI.Skirmish.Blackboard __instance, ref string __1)
        {
            try
            {
                if (Added.Count == 0 || __1 == null) return;
                __1 = Translate((int)__instance.BattleSlotId, __1);
            }
            catch
            {
            }
        }

        /// <summary>Starting units chosen by tag: Tyranid slots get the clones, others never do.</summary>
        public static void TagListPostfix(BattleSlotId __2, Il2CppSystem.Collections.Generic.List<string> __result)
        {
            try
            {
                if (__result == null || Made.Count == 0) return;
                for (int i = 0; i < __result.Count; i++)
                {
                    var n = Translate((int)__2, __result[i]);
                    if (!ReferenceEquals(n, __result[i]))
                    {
                        __result[i] = n;
                        TagMapped++;
                    }
                }
            }
            catch
            {
            }
        }
    }
}
