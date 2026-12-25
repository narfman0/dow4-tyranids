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
        /// <summary>Every Tyranid structure: grown, not built (units.json "buildings").</summary>
        internal static float BuildingHp = 1f, BuildingCost = 1f, BuildingTime = 1f;
        internal static int BuildingsScaled;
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
                if (doc.RootElement.TryGetProperty("buildings", out var bl))
                {
                    if (bl.TryGetProperty("hp", out var v1)) BuildingHp = v1.GetSingle();
                    if (bl.TryGetProperty("cost", out var v2)) BuildingCost = v2.GetSingle();
                    if (bl.TryGetProperty("time", out var v3)) BuildingTime = v3.GetSingle();
                }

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
                "OwnsUnit", "PostConsideredUnitProduction", "PostPlannedUnitProduction",
                "OwnsStructure", "GetDesiredStructureCount", "HasConsideredProductionDependants", "HasPlannedProductionDependants",
                "TryGetDesiredFortificationCount", "TryGetDesiredStructureCount" };
            var second = new HashSet<string> { "CanStructureProduceUnit", "CanUpgradedBuildingProduceUnit" };
            foreach (var m in AccessTools.GetDeclaredMethods(bb))
            {
                if (m.IsStatic) continue;
                var ps = m.GetParameters();
                if (first.Contains(m.Name) && ps.Length >= 1 && ps[0].ParameterType == typeof(string)) Patch(h, m, nameof(BlackboardAlias1));
                if (second.Contains(m.Name) && ps.Length >= 2 && ps[1].ParameterType == typeof(string)) Patch(h, m, nameof(BlackboardAlias2));
            }

            // The blackboard's own books (owned units and structures by id, upgrade conversions) are filled from the
            // entities, so on a Tyranid slot they hold Tyranid ids. The buying agents do not ask the blackboard: they
            // read those tables themselves with the ids they plan in (ProductionBuildingAgent.ComputeUtilityValue:
            // _ownedStructureIdentifiers[option id]). While the AI plans in Ork ids (the fallback of Ai.cs, or
            // [Test] AiPhases=false) every entry of a Tyranid slot is kept under the Ork id as well; otherwise it
            // found 0 and bought the same building again and again.
            foreach (var m in AccessTools.GetDeclaredMethods(bb))
            {
                if (m.IsStatic) continue;
                var ps = m.GetParameters();
                bool one = ps.Length == 1 && ps[0].ParameterType == typeof(string);
                if (one && m.Name == "AddToOwnedStructuresIdentifiers") PatchPost(h, m, nameof(BookStructureAdd));
                if (one && m.Name == "RemoveFromOwnedStructureIdentifiers") PatchPost(h, m, nameof(BookStructureRemove));
                if (one && m.Name == "AddToOwnedUnitIdentifiers") PatchPost(h, m, nameof(BookUnitAdd));
                if (one && m.Name == "RemoveFromOwnedUnitIdentifiers") PatchPost(h, m, nameof(BookUnitRemove));
                if (m.Name == "AddToConversions" && ps.Length == 3) PatchPost(h, m, nameof(BookConversionAdd));
                if (m.Name == "RemoveFromConversions" && ps.Length == 2) PatchPost(h, m, nameof(BookConversionRemove));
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

        static void PatchPost(Harmony h, System.Reflection.MethodBase m, string postfix)
        {
            try
            {
                h.Patch(m, postfix: new HarmonyMethod(typeof(Units), postfix));
                Plugin.Note("hooked Blackboard." + m.Name + " (books also under donor ids)");
            }
            catch (Exception e)
            {
                Plugin.Note($"could not hook {m?.Name}: {e.Message}");
            }
        }

        [ThreadStatic] static bool _inBook;
        internal static int Booked;

        /// <summary>The Ork id a Tyranid slot's blackboard should also file a Tyranid id under; null when there is none.</summary>
        static string BookDonor(KingArt.BattleLib.AI.Skirmish.Blackboard bb, string id)
        {
            if (_inBook || !Hive.Ready || id == null || bb == null) return null;
            var pack = Packs.ForSlot((int)bb.BattleSlotId);
            // only an AI that still plans in Ork ids needs the second entry (Ai.cs); otherwise it would be a phantom
            // unit or building in every list the AI makes from its books
            if (pack == null || !Ai.BooksUnderDonorIds(pack)) return null;
            return Packs.ToDonor.TryGetValue(id, out var donor) && donor != id ? donor : null;
        }

        public static void BookStructureAdd(KingArt.BattleLib.AI.Skirmish.Blackboard __instance, string __0)
        {
            try
            {
                var d = BookDonor(__instance, __0);
                if (d == null) return;
                _inBook = true;
                __instance.AddToOwnedStructuresIdentifiers(d);
                Booked++;
            }
            catch { }
            finally { _inBook = false; }
        }

        public static void BookStructureRemove(KingArt.BattleLib.AI.Skirmish.Blackboard __instance, string __0)
        {
            try
            {
                var d = BookDonor(__instance, __0);
                if (d == null) return;
                _inBook = true;
                __instance.RemoveFromOwnedStructureIdentifiers(d);
            }
            catch { }
            finally { _inBook = false; }
        }

        public static void BookUnitAdd(KingArt.BattleLib.AI.Skirmish.Blackboard __instance, string __0)
        {
            try
            {
                var d = BookDonor(__instance, __0);
                if (d == null) return;
                _inBook = true;
                __instance.AddToOwnedUnitIdentifiers(d);
                Booked++;
            }
            catch { }
            finally { _inBook = false; }
        }

        public static void BookUnitRemove(KingArt.BattleLib.AI.Skirmish.Blackboard __instance, string __0)
        {
            try
            {
                var d = BookDonor(__instance, __0);
                if (d == null) return;
                _inBook = true;
                __instance.RemoveFromOwnedUnitIdentifiers(d);
            }
            catch { }
            finally { _inBook = false; }
        }

        public static void BookConversionAdd(KingArt.BattleLib.AI.Skirmish.Blackboard __instance,
            Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.AI.Skirmish.Blackboard.EntityConversion> __0, string __1, string __2)
        {
            try
            {
                var d1 = BookDonor(__instance, __1);
                var d2 = BookDonor(__instance, __2);
                if (d1 == null && d2 == null) return;
                _inBook = true;
                __instance.AddToConversions(__0, d1 ?? __1, d2 ?? __2);
            }
            catch { }
            finally { _inBook = false; }
        }

        public static void BookConversionRemove(KingArt.BattleLib.AI.Skirmish.Blackboard __instance,
            Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.AI.Skirmish.Blackboard.EntityConversion> __0, string __1)
        {
            try
            {
                var d = BookDonor(__instance, __1);
                if (d == null) return;
                _inBook = true;
                __instance.RemoveFromConversions(__0, d);
            }
            catch { }
            finally { _inBook = false; }
        }

        internal static IEnumerable<T> Find<T>(SystemDataList data) where T : Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase
        {
            foreach (var item in data._list)
            {
                var o = item?.TryCast<T>();
                if (o != null) yield return o;
            }
        }

        internal static Spec SpecForDonor(string donor) => Specs.Find(x => x.Donor == donor);

        /// <summary>Own numbers for a unit clone (Hive made and renamed it; Hive registers it afterwards).</summary>
        internal static void Apply(Spec spec, UnitData src, UnitData u)
        {
            if (u.SimulationData.Pointer == src.SimulationData.Pointer || u.UnitySystemData.Pointer == src.UnitySystemData.Pointer ||
                (u.Vehicles.Count > 0 && u.Vehicles[0].Pointer == src.Vehicles[0].Pointer) ||
                (u.Models.Count > 0 && u.Models[0].Pointer == src.Models[0].Pointer)) throw new Exception("shallow unit clone");
            var short_ = spec.Id.Substring("unit_tyr_".Length);
            int donorHp = SafeHp(src);
            int k = 0, before = 0, after = 0;
            float speed0 = 0, speed1 = 0;
            // donor weapon -> this unit's copy (a weapon may aim with a sibling's bone, see CloneWeapons)
            var weapons = new Dictionary<IntPtr, WeaponSharedData>();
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
                k += CloneWeapons(v.UnitySystemData, short_, ref k, spec.Damage, weapons);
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
                StatusVfx(m, srcM);
                var ms = m.SimulationData;
                int mh = ms._maxHealth;
                ScaleInt(ms._skirmishOverrides, "OVERRIDE_KEY_Health", ref mh, spec.Hp);
                ms._maxHealth = mh;
                k += CloneWeapons(m.UnitySystemData, short_, ref k, spec.Damage, weapons);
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

            k += CloneWeapons(u.UnitySystemData, short_, ref k, spec.Damage, weapons);
            var s = u.SimulationData;
            float up = s._requisitionUpkeep;
            if (s._skirmishOverrides != null && s._skirmishOverrides.TryGetFloatOverride("OVERRIDE_KEY_RequisitionUpkeep", out var o)) up = o;
            s._skirmishOverrides?.ClearFloatOverride("OVERRIDE_KEY_RequisitionUpkeep");
            s._requisitionUpkeep = up * spec.Cost;
            if (!string.IsNullOrEmpty(spec.Card))
                foreach (var ui in Find<UIEntityData>(u.UnitySystemData))
                    ui.CardIdentifier = ui.CardSquareIdentifier = Cards.Prefix + spec.Card;
            Plugin.Note($"unit {spec.Id} from {spec.Donor}: models {before} -> {after}, HP {donorHp} -> (after register), " +
                        $"speed {speed0:0.0} -> {speed1:0.0}, weapons cloned {k}");
        }

        static int CloneWeapons(SystemDataList list, string short_, ref int k, float mult, Dictionary<IntPtr, WeaponSharedData> weapons)
        {
            if (list == null || Math.Abs(mult - 1f) < 0.001f) return 0;
            int n = 0;
            var donors = new List<WeaponSharedData>();
            var copies = new List<WeaponSharedData>();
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
                donors.Add(ws);
                copies.Add(g);
                if (!weapons.ContainsKey(ws.Pointer)) weapons[ws.Pointer] = g;
                n++;
            }

            // A weapon can aim with a sibling's bone. The game looks the sibling up by id among the weapons of the same
            // entity; a copy still naming the donor's weapon finds none ("failed to find its SharedAimBoneWeapon"), the
            // weapon's view then throws and the battle is disposed (seen in dow4-factions on an AdeptusMechanicus
            // twin). Point each copy at the copy of its sibling.
            for (int i = 0; i < copies.Count; i++)
            {
                var g = copies[i];
                var a0 = g.SharedAimBoneWeaponSharedData;
                if (a0 == null) continue;
                if (!weapons.TryGetValue(a0.Pointer, out var a1))
                {
                    Plugin.Note($"units: {g._identifier}: aims with {a0._identifier}, which this unit has no copy of: left");
                    continue;
                }

                g.SharedAimBoneWeaponSharedData = a1;
                var ss = g.SimulationData;
                var ds = donors[i].SimulationData;
                if (ss != null && (ds == null || ss.Pointer != ds.Pointer))
                {
                    ss.SharedAimBoneWeaponIdentifier = a1._identifier;
                    Plugin.Note($"units: {g._identifier}: aims with {a1._identifier} (was {a0._identifier})");
                }
                else Plugin.Note($"units: {g._identifier}: aims with {a0._identifier}, simulation data shared with the donor: left");
            }

            return n;
        }

        internal static bool DropOrkStatusVfx = true;
        internal static int StatusVfxDropped;
        static readonly HashSet<string> VfxLogged = new HashSet<string>();

        /// <summary>Per-model status effect visuals (ModelData.VFXAssignments, e.g. the green Waaagh! fire of the buff
        /// stratagem: baked colour, not tintable): logged once per entry, the Waaagh/Ork ones dropped from the clone.</summary>
        static void StatusVfx(ModelData m, ModelData src)
        {
            try
            {
                var l = m.VFXAssignments;
                if (l == null) return;
                if (src.VFXAssignments != null && src.VFXAssignments.Pointer == l.Pointer)
                {
                    Plugin.Note($"units: {m.name} VFXAssignments shared with {src.name}, left alone");
                    return;
                }

                for (int i = l.Count - 1; i >= 0; i--)
                {
                    var c = l[i];
                    if (c == null) continue;
                    string key = "";
                    try { key = c.VisualEffect?.RuntimeKey?.ToString() ?? ""; } catch { }
                    var desc = $"{c.Name} effect {c.EffectType} status {c.StatusEffectType} at {c.TargetTransform} key {key}";
                    if (VfxLogged.Add(desc)) Plugin.Note($"units: vfx {src.name}: {desc}");
                    var n = (c.Name ?? "").ToLowerInvariant();
                    if (DropOrkStatusVfx && (int)c.StatusEffectType != 0 && (n.Contains("waaagh") || n.Contains("waagh") || n.Contains("overcharge") || n.Contains("banner")))
                    {
                        l.RemoveAt(i);
                        StatusVfxDropped++;
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Note($"units: vfx {m.name}: {e.Message}");
            }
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

        /// <summary>Tyranid structure twin: phase health and construction points (never on objects shared with the Ork original).</summary>
        internal static void ScaleStructure(StructureData src, StructureData s)
        {
            var sim = s.SimulationData;
            if (sim == null || src.SimulationData == null || sim.Pointer == src.SimulationData.Pointer) return;
            var phases = sim.StructureSimPhases;
            var srcPhases = src.SimulationData.StructureSimPhases;
            if (phases == null || (srcPhases != null && phases.Pointer == srcPhases.Pointer)) return;
            for (int i = 0; i < phases.Count; i++)
            {
                var ph = phases[i];
                if (ph == null || (srcPhases != null && i < srcPhases.Count && srcPhases[i] != null && ph.Pointer == srcPhases[i].Pointer)) continue;
                int hp = ph._maxHealth;
                ScaleInt(ph._skirmishOverrides, "OVERRIDE_KEY_Health", ref hp, BuildingHp);
                ph._maxHealth = hp;
                var site = ph.TryCast<KingArt.BattleLib.Data.ConstructionSitePhaseSimulationData>();
                if (site != null) site.MaxConstructionPoints *= BuildingTime;
            }

            BuildingsScaled++;
        }

        internal static void ScaleConstruction(ConstructionOptionData src, ConstructionOptionData c)
        {
            var sim = c.SimulationData;
            if (sim == null || src.SimulationData == null || sim.Pointer == src.SimulationData.Pointer || Math.Abs(BuildingCost - 1f) < 0.001f) return;
            var o = sim._skirmishOverrides;
            if (o != null && o.TryGetResourceCostsOverride("OVERRIDE_KEY_ResourceCost", out var oc) && oc != null)
                o.SetResourceCostsOverride("OVERRIDE_KEY_ResourceCost", ScaleCost(oc, BuildingCost));
            if (sim._buildCost != null) sim._buildCost = ScaleCost(sim._buildCost, BuildingCost);
            sim._cachedCombinedBuildCost = null;
        }

        static ResourceCost[] ScaleCost(ResourceCost[] cost, float mult)
        {
            if (cost == null) return null;
            var r = new ResourceCost[cost.Length];
            for (int i = 0; i < cost.Length; i++) r[i] = new ResourceCost(cost[i].TypeOfResource, (float)Math.Round(cost[i].Amount * mult));
            return r;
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

        static string Translate(int slot, string id) => Hive.Translate(slot, id);

        public static void AgentAlias(KingArt.BattleLib.AI.Skirmish.Purchase.AbstractUnitAgent __instance, ref string __0)
        {
            try
            {
                if (!Hive.Ready || __0 == null) return;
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
                if (!Hive.Ready || __0 == null) return;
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
                if (!Hive.Ready || __1 == null) return;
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
                if (__result == null || !Hive.Ready) return;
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
