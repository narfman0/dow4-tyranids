using System;
using System.Collections.Generic;
using System.Diagnostics;
using HarmonyLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Factions;
using KingArt.Data;
using U = UnityEngine.Object;

namespace DoW4Tyranids
{
    /// <summary>
    /// The Tyranid faction as data: every Ork unit, structure, construction option, upgrade and research gets a Tyranid
    /// twin with its own identifier (_ork_ -> _tyr_, or the units.json id). Inside the twins every Ork identifier and
    /// asset reference that has a twin is rewritten, so a Tyranid builder builds Tyranid buildings that produce Tyranid
    /// units and research Tyranid upgrades. Nothing Ork changes. Tyranid slots are kept on Tyranid ids by translating
    /// at the few places where the game picks an identifier for a slot (starting structures and units, scripted spawns,
    /// the skirmish AI). The rules underneath stay Ork (faction value, resource broker).
    /// </summary>
    internal static class Hive
    {
        internal static readonly Dictionary<string, string> ToTyr = new Dictionary<string, string>(StringComparer.Ordinal);
        internal static readonly Dictionary<string, string> ToOrk = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly Dictionary<IntPtr, U> Twin = new Dictionary<IntPtr, U>();
        static bool _done;
        internal static bool Ready;
        internal static bool Trace, NoAbilities;
        internal static int Units_, Structures, Constructions, Upgrades, Researches, Stratagems, Abilities, Rewritten, SpawnsTranslated, ArgsTranslated;

        static string TyrId(string ork)
        {
            var spec = Units.SpecForDonor(ork);
            if (spec != null) return spec.Id;
            int i = ork.IndexOf("_ork_", StringComparison.Ordinal);
            return i < 0 ? null : ork.Substring(0, i) + "_tyr_" + ork.Substring(i + 5);
        }

        internal static string Translate(int slot, string id)
        {
            if (id == null || !Ready) return id;
            if (Plugin.IsTyranidSlot(slot)) return ToTyr.TryGetValue(id, out var t) ? t : id;
            return ToOrk.TryGetValue(id, out var o) ? o : id;
        }

        internal static bool IsTyr(string id) => id != null && ToOrk.ContainsKey(id);

        class Item
        {
            public string Kind, Ork, Tyr;
            public U Src, Clone;
        }

        /// <summary>Game.SetupBattle prefix (once per launch: the twins stay registered).</summary>
        public static void Prepare()
        {
            if (_done) return;
            _done = true;
            var sw = Stopwatch.StartNew();
            var items = new List<Item>();
            try
            {
                void Add(string kind, string id, U src)
                {
                    if (id == null || src == null || ToTyr.ContainsKey(id)) return;
                    var t = TyrId(id);
                    if (t == null || t == id) return;
                    items.Add(new Item { Kind = kind, Ork = id, Tyr = t, Src = src });
                    ToTyr[id] = t;
                    ToOrk[t] = id;
                }

                foreach (var kv in UnitData.DataByName)
                    if (kv.Value?.SimulationData != null && kv.Value.SimulationData.Faction == Faction.Ork)
                        Add("unit", kv.Key, kv.Value);
                foreach (var kv in StructureData.DataByName)
                    if (kv.Value?.SimulationData != null && kv.Value.SimulationData.Faction == Faction.Ork)
                        Add("structure", kv.Key, kv.Value);
                foreach (var kv in ConstructionOptionData.DataByName)
                    if (kv.Value?.SimulationData != null && kv.Value.SimulationData.Faction == Faction.Ork)
                        Add("construction", kv.Key, kv.Value);
                foreach (var kv in UpgradeData.DataByName)
                    if (kv.Value?.SimulationData != null && kv.Value.SimulationData.Faction == Faction.Ork)
                        Add("upgrade", kv.Key, kv.Value);
                foreach (var kv in ResearchData.DataByName)
                    if (kv.Key != null && kv.Key.IndexOf("_ork_", StringComparison.Ordinal) >= 0)
                        Add("research", kv.Key, kv.Value);
                foreach (var kv in StratagemData.DataByName)
                    if (kv.Key != null && kv.Key.StartsWith("strat_ork_", StringComparison.Ordinal))
                        Add("stratagem", kv.Key, kv.Value);
                if (!NoAbilities)
                foreach (var kv in AbstractAbilityData.DataByName)
                    if (kv.Key != null && kv.Key.IndexOf("_ork_", StringComparison.Ordinal) >= 0 && !kv.Key.StartsWith("tls", StringComparison.Ordinal))
                        Add("ability", kv.Key, kv.Value);
            }
            catch (Exception e)
            {
                Plugin.Note("hive: collecting failed: " + e);
                return;
            }

            // 1. copies
            foreach (var it in items)
            {
                try
                {
                    if (Trace) Plugin.Note($"hive trace: copy {it.Kind} {it.Ork}");
                    // Instantiate hands back a plain Object proxy: re-wrap as the real class so the type switches work
                    it.Clone = (U)Graph.Runtime(U.Instantiate(it.Src));
                    if (Trace) Plugin.Note($"hive trace: copied as {it.Clone.GetIl2CppType().Name}");
                    it.Clone.name = it.Tyr;
                    switch (it.Clone)
                    {
                        case UnitData u:
                            u._identifier = it.Tyr;
                            var spec = Units.SpecForDonor(it.Ork);
                            if (spec != null) Units.Apply(spec, (UnitData)it.Src, u);
                            break;
                    }

                    SetIdentifier(it);
                    Twin[it.Src.Pointer] = it.Clone;
                }
                catch (Exception e)
                {
                    Plugin.Note($"hive: {it.Kind} {it.Tyr} not copied: {e.Message}");
                    it.Clone = null;
                }
            }

            // 2. identifiers and references inside the copies
            var v = new Graph.Visitor
            {
                Text = s => ToTyr.TryGetValue(s, out var t) ? t : s,
                Asset = a => a != null && Twin.TryGetValue(a.Pointer, out var c) ? c : a,
                MaxDepth = 12
            };
            int shared = 0;
            foreach (var it in items)
            {
                if (it.Clone == null) continue;
                try
                {
                    if (Trace) Plugin.Note($"hive trace: walk {it.Kind} {it.Tyr}");
                    v.Visited.Clear();
                    Graph.Walk((Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase)(object)it.Clone, v);
                    shared += FixUp(it);
                }
                catch (Exception e)
                {
                    Plugin.Note($"hive: {it.Kind} {it.Tyr} rewrite failed: {e.Message}");
                }
            }

            Rewritten = v.Changed;

            // 3. register
            foreach (var it in items)
            {
                if (it.Clone == null) continue;
                if (Trace) Plugin.Note($"hive trace: register {it.Kind} {it.Tyr}");
                try
                {
                    switch (it.Clone)
                    {
                        case UnitData u:
                            u.Register();
                            Units_++;
                            break;
                        case StructureData s:
                            s.Register();
                            Structures++;
                            break;
                        case ConstructionOptionData c:
                            c.Register();
                            Constructions++;
                            break;
                        case UpgradeData g:
                            g.Register();
                            Upgrades++;
                            break;
                        case ResearchData r:
                            r.Register();
                            Researches++;
                            break;
                        case StratagemData st:
                            SwapStratagemVfx(st, items);
                            st.Register();
                            Stratagems++;
                            break;
                        case AbstractAbilityData ab:
                            ab.Register();
                            Abilities++;
                            break;
                    }
                }
                catch (Exception e)
                {
                    Plugin.Note($"hive: {it.Kind} {it.Tyr} not registered: {e.Message}");
                }
            }

            // drop the twins that did not make it
            foreach (var it in items)
            {
                if (it.Clone != null && Registered(it))
                {
                    if (it.Kind == "unit") Packs.Tyr.TwinUnits.Add((it.Ork, it.Tyr));
                    else if (it.Kind == "upgrade") Packs.Tyr.TwinUpgrades.Add(it.Tyr);
                    continue;
                }

                ToTyr.Remove(it.Ork);
                ToOrk.Remove(it.Tyr);
            }

            Ready = ToTyr.Count > 0;
            foreach (var it in items)
                foreach (var suffix in new[] { "_name", "_description", "_role" })
                    Names.Alias(it.Ork + suffix, it.Tyr + suffix);
            Plugin.Note($"hive: {Units_} units, {Structures} structures, {Constructions} construction options, {Upgrades} upgrades, {Researches} research, {Stratagems} stratagems, {Abilities} abilities, {Units.BuildingsScaled} structures rescaled; " +
                        $"{Rewritten} ids/references rewritten, {shared} shared sub-objects, {sw.ElapsedMilliseconds} ms");
            foreach (var id in new[] { "bdg_tyr_hq_s1", "unit_tyr_mekboy_standard_default", "con_tyr_production1_s1", "unit_tyr_hivetyrant" })
                Plugin.Note($"hive check {id}: unit {UnitData.TryGetData(id, out _)}, structure {StructureData.TryGetData(id, out _)}, construction {ConstructionOptionData.TryGetData(id, out _)}");
        }

        static bool Registered(Item it)
        {
            switch (it.Kind)
            {
                case "unit": return UnitData.TryGetData(it.Tyr, out _);
                case "structure": return StructureData.TryGetData(it.Tyr, out _);
                case "construction": return ConstructionOptionData.TryGetData(it.Tyr, out _);
                case "upgrade": return UpgradeData.TryGetData(it.Tyr, out _);
                case "research": return ResearchData.TryGetData(it.Tyr, out _);
                case "stratagem": return StratagemData.TryGetData(it.Tyr, out _);
                case "ability": return AbstractAbilityData.TryGetData(it.Tyr, out _);
            }

            return false;
        }

        static void SetIdentifier(Item it)
        {
            switch (it.Clone)
            {
                case StructureData s:
                    s._identifier = it.Tyr;
                    break;
                case ConstructionOptionData c:
                    c._identifier = it.Tyr;
                    break;
                case UpgradeData g:
                    g._identifier = it.Tyr;
                    break;
                case ResearchData r:
                    r._identifier = it.Tyr;
                    break;
                case StratagemData st:
                    st._identifier = it.Tyr;
                    break;
                case AbstractAbilityData ab:
                    ab._identifier = it.Tyr;
                    break;
            }
        }

        /// <summary>Per-kind touches after the rewrite; returns how many system-data items are still shared with the donor (should be 0).</summary>
        static int FixUp(Item it)
        {
            int shared = 0;
            switch (it.Clone)
            {
                case UnitData u:
                {
                    var src = (UnitData)it.Src;
                    u.SpawnlordTags?.Clear(); // tag spawns pick Ork ids; Tyranid slots get translated
                    shared += Shared(src.UnitySystemData, u.UnitySystemData);
                    var spec = Units.SpecForDonor(it.Ork);
                    var card = spec?.Card ?? Mapping.ModelForText(it.Ork.ToLowerInvariant());
                    foreach (var ui in Units.Find<UIEntityData>(u.UnitySystemData))
                    {
                        if (card != null) ui.CardIdentifier = ui.CardSquareIdentifier = Cards.Prefix + card;
                        ui.LocaKeyNameOverride = ui.LocaKeyDescriptionOverride = ui.LocaKeyRoleOverride = it.Tyr;
                        ui._cachedLocaKeyName = ui._cachedLocaKeyDescription = ui._cachedLocaKeyRole = null;
                        ui.SubFactionOverrides?.Clear();
                    }

                    break;
                }
                case ConstructionOptionData c:
                {
                    var model = Mapping.NameFor(c.SimulationData?.StructureIdentifier);
                    if (model != null) c.CardIdentifier = Cards.Prefix + model;
                    Units.ScaleConstruction((ConstructionOptionData)it.Src, c);
                    break;
                }
                case StructureData s:
                {
                    var src = (StructureData)it.Src;
                    s.SpawnlordTags = null;
                    shared += Shared(src.UnitySystemData, s.UnitySystemData);
                    Units.ScaleStructure(src, s);
                    var model = Mapping.NameFor(it.Tyr);
                    foreach (var ui in Units.Find<UIEntityData>(s.UnitySystemData))
                    {
                        if (model != null) ui.CardIdentifier = ui.CardSquareIdentifier = Cards.Prefix + model;
                        ui.LocaKeyNameOverride = ui.LocaKeyDescriptionOverride = ui.LocaKeyRoleOverride = it.Tyr;
                        ui._cachedLocaKeyName = ui._cachedLocaKeyDescription = ui._cachedLocaKeyRole = null;
                        ui.SubFactionOverrides?.Clear();
                    }

                    break;
                }
            }

            return shared;
        }

        static int Shared(KingArt.ListWrapper.SystemDataList a, KingArt.ListWrapper.SystemDataList b)
        {
            if (a == null || b == null) return 0;
            if (a.Pointer == b.Pointer) return 1000;
            int n = 0;
            var pa = new HashSet<IntPtr>();
            foreach (var x in a._list)
                if (x != null)
                    pa.Add(x.Pointer);
            foreach (var x in b._list)
                if (x != null && pa.Contains(x.Pointer))
                    n++;
            return n;
        }

        // ---- slot translation at the spawn points ----

        public static void Install(Harmony h)
        {
            Pre(h, AccessTools.Method(typeof(KingArt.BattleLib.Control.Actions.AbstractSpawnStructureAction), "SpawnStructure", new[] { typeof(string) }),
                nameof(SpawnStructure));
            var su = AccessTools.TypeByName("KingArt.BattleLib.Util.SpawnUtil");
            if (su != null)
                foreach (var m in AccessTools.GetDeclaredMethods(su))
                {
                    var ps = m.GetParameters();
                    if (m.Name == "SpawnStructure" && ps.Length > 2 && ps[1].ParameterType == typeof(BattleSlotId) && ps[2].ParameterType == typeof(string))
                        Pre(h, m, nameof(SpawnUtilStructure));
                }

            foreach (var t in new[]
                     {
                         typeof(KingArt.BattleLib.Control.Actions.SpawnUnitAction), typeof(KingArt.BattleLib.Control.Actions.SpawnUnitByTagAction),
                         typeof(KingArt.BattleLib.Control.Actions.SpawnUnitInTransitAction), typeof(KingArt.BattleLib.Control.Actions.SpawnUnitWithModelAction)
                     })
            {
                var m = AccessTools.DeclaredMethod(t, "Execute");
                if (m != null) Pre(h, m, nameof(SpawnUnit));
            }

            // lookups by identifier for a slot (AI and scripts ask in Ork ids)
            foreach (var t in new[]
                     {
                         typeof(KingArt.BattleLib.Construction.ConstructionSystem), typeof(KingArt.BattleLib.Production.ProductionSystem),
                         typeof(KingArt.BattleLib.Upgrades.UpgradeSystem), typeof(KingArt.BattleLib.Research.ResearchSystem),
                         typeof(KingArt.BattleLib.Stratagem.StratagemSystem)
                     })
            {
                foreach (var m in AccessTools.GetDeclaredMethods(t))
                {
                    if (m.IsAbstract || m.ContainsGenericParameters) continue;
                    var ps = m.GetParameters();
                    int slot = -1, strings = 0;
                    for (int i = 0; i < ps.Length; i++)
                    {
                        if (ps[i].ParameterType == typeof(BattleSlotId)) slot = i;
                        if (ps[i].ParameterType == typeof(string)) strings++;
                    }

                    if (slot < 0 || strings == 0) continue;
                    if (m.Name.StartsWith("<", StringComparison.Ordinal) || m.Name.StartsWith("Register", StringComparison.Ordinal)) continue;
                    Pre(h, m, nameof(SlotArgs), quiet: true);
                    _slotPatched++;
                }
            }

            Pre(h, AccessTools.Method(typeof(KingArt.BattleLib.Stratagem.StratagemSystem), "RegisterStratagem"), nameof(RegisterStratagem));
            Plugin.Note($"hive: {_slotPatched} slot lookups translated");
        }

        static int _slotPatched, _stratLogged;

        internal static string SurgeVfx = "vfx_statuseffect_electromancer";
        internal static int VfxSwapped;

        /// <summary>The Ork stratagems play the Waaagh! green fire screen effect (vfx_statuseffect_waaagh, baked colour,
        /// cannot be tinted). On the twin it becomes another status effect (config SurgeVfx; "" = none).</summary>
        static void SwapStratagemVfx(StratagemData st, List<Item> items)
        {
            try
            {
                var steps = st.Steps?._list;
                if (steps == null) steps = new Il2CppSystem.Collections.Generic.List<StratagemStepData>();
                StratagemData orig = null;
                foreach (var it in items)
                    if (it.Clone != null && it.Clone.Pointer == st.Pointer) orig = it.Src?.TryCast<StratagemData>();
                var origActs = new HashSet<IntPtr>();
                if (orig?.Steps?._list != null)
                    foreach (var os in orig.Steps._list)
                        if (os?.StepActions?._list != null)
                            foreach (var oa in os.StepActions._list)
                                if (oa != null) origActs.Add(oa.Pointer);
                VisualEffectData repl = null;
                if (!string.IsNullOrEmpty(SurgeVfx)) VisualEffectData.TryGetData(SurgeVfx, out repl);
                foreach (var step in steps)
                {
                    var acts = step?.StepActions?._list;
                    if (acts == null) continue;
                    for (int i = acts.Count - 1; i >= 0; i--)
                    {
                        var vfx = acts[i]?.TryCast<PlayVfxEffectActionConfigData>();
                        if (vfx == null) continue;
                        var id = vfx.SimulationData?.NoTargetOverrideEffectIdentifier ?? vfx.NoTargetOverrideEffect?.name;
                        if (id == null || id.IndexOf("waaagh", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (origActs.Contains(vfx.Pointer))
                        {
                            Plugin.Note($"hive: {st.name} vfx action shared with the Ork original, left alone");
                            continue;
                        }

                        if (repl != null)
                        {
                            vfx.NoTargetOverrideEffect = repl;
                            if (vfx.SimulationData != null) vfx.SimulationData.NoTargetOverrideEffectIdentifier = SurgeVfx;
                        }
                        else acts.RemoveAt(i);

                        VfxSwapped++;
                        Plugin.Note($"hive: {st.name} {id} -> {(repl != null ? SurgeVfx : "none")}");
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Note("hive vfx swap: " + e.Message);
            }

            // the simulation's own copy (SimulationData.Sequences[].Steps[].Actions), baked from Steps in the editor
            try
            {
                StratagemData orig = null;
                foreach (var it in items)
                    if (it.Clone != null && it.Clone.Pointer == st.Pointer) orig = it.Src?.TryCast<StratagemData>();
                var origActs = new HashSet<IntPtr>();
                if (orig?.SimulationData?.Sequences != null)
                    foreach (var sq in orig.SimulationData.Sequences)
                        if (sq?.Steps != null)
                            foreach (var stp in sq.Steps)
                                if (stp?.Actions != null)
                                    foreach (var a in stp.Actions)
                                        if (a != null) origActs.Add(a.Pointer);
                var seqs = st.SimulationData?.Sequences;
                Plugin.Note($"hive: {st.name} simulation sequences {(seqs == null ? -1 : seqs.Count)}");
                if (seqs == null) return;
                foreach (var sq in seqs)
                {
                    if (sq?.Steps == null) continue;
                    foreach (var stp in sq.Steps)
                    {
                        if (stp?.Actions == null) continue;
                        foreach (var a in stp.Actions)
                        {
                            Plugin.Note($"hive: {st.name} simulation action {a?.GetIl2CppType()?.FullName}");
                            var v = a?.TryCast<KingArt.BattleLib.Data.Actions.PlayVfxEffectActionConfigSimulationData>();
                            if (v == null || v.NoTargetOverrideEffectIdentifier == null ||
                                v.NoTargetOverrideEffectIdentifier.IndexOf("waaagh", StringComparison.OrdinalIgnoreCase) < 0) continue;
                            if (origActs.Contains(v.Pointer))
                            {
                                Plugin.Note($"hive: {st.name} simulation vfx action shared with the Ork original, left alone");
                                continue;
                            }

                            var was = v.NoTargetOverrideEffectIdentifier;
                            v.NoTargetOverrideEffectIdentifier = string.IsNullOrEmpty(SurgeVfx) ? "" : SurgeVfx;
                            VfxSwapped++;
                            Plugin.Note($"hive: {st.name} simulation {was} -> {v.NoTargetOverrideEffectIdentifier}");
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Note("hive sim vfx swap: " + e.Message);
            }
        }

        /// <summary>StratagemSystem.RegisterStratagem prefix (after the slot's whitelist check): Tyranid slots get the twin.</summary>
        public static void RegisterStratagem(ref string __0, BattleSlotId __1)
        {
            var n = Translate((int)__1, __0);
            if (_stratLogged++ < 12) Plugin.Note($"hive: stratagem {__0} for slot {(int)__1} -> {n} (ready {Ready})");
            __0 = n;
        }

        static void Pre(Harmony h, System.Reflection.MethodBase m, string prefix, bool quiet = false)
        {
            if (m == null) return;
            try
            {
                h.Patch(m, prefix: new HarmonyMethod(typeof(Hive), prefix));
                if (!quiet) Plugin.Note($"hooked {m.DeclaringType?.Name}.{m.Name}");
            }
            catch (Exception e)
            {
                Plugin.Note($"could not hook {m.DeclaringType?.Name}.{m.Name}: {e.Message}");
            }
        }

        public static void SpawnStructure(KingArt.BattleLib.Control.Actions.AbstractSpawnStructureAction __instance, ref string __0)
        {
            if (!Ready || __0 == null) return;
            try
            {
                var n = Translate((int)__instance._battleSlotId, __0);
                if (n != __0)
                {
                    __0 = n;
                    SpawnsTranslated++;
                    var sa = __instance.TryCast<KingArt.BattleLib.Control.Actions.SpawnStructureAction>();
                    if (sa != null) sa._identifier = n; // keeps the action (and spawn logs) truthful
                }
            }
            catch
            {
            }
        }

        public static void SpawnUtilStructure(BattleSlotId __1, ref string __2)
        {
            if (!Ready || __2 == null) return;
            var n = Translate((int)__1, __2);
            if (n != __2)
            {
                __2 = n;
                SpawnsTranslated++;
            }
        }

        public static void SpawnUnit(KingArt.BattleLib.Control.Actions.SpawnUnitAction __instance)
        {
            if (!Ready) return;
            try
            {
                var id = __instance.Identifier;
                if (id == null) return;
                var n = Translate((int)__instance.BattleSlotId, id);
                if (n != id)
                {
                    __instance.Identifier = n;
                    SpawnsTranslated++;
                }
            }
            catch
            {
            }
        }

        static readonly Dictionary<System.Reflection.MethodBase, (int slot, int[] strings)> ArgCache = new Dictionary<System.Reflection.MethodBase, (int, int[])>();

        public static void SlotArgs(System.Reflection.MethodBase __originalMethod, object[] __args)
        {
            if (!Ready || __args == null) return;
            try
            {
                if (!ArgCache.TryGetValue(__originalMethod, out var a))
                {
                    var ps = __originalMethod.GetParameters();
                    int slot = -1;
                    var strs = new List<int>();
                    for (int i = 0; i < ps.Length; i++)
                    {
                        if (ps[i].ParameterType == typeof(BattleSlotId)) slot = i;
                        if (ps[i].ParameterType == typeof(string)) strs.Add(i);
                    }

                    a = (slot, strs.ToArray());
                    ArgCache[__originalMethod] = a;
                }

                if (a.slot < 0 || a.slot >= __args.Length) return;
                int sl = Convert.ToInt32(__args[a.slot]);
                foreach (var i in a.strings)
                {
                    if (!(__args[i] is string s)) continue;
                    var n = Translate(sl, s);
                    if (n != s)
                    {
                        __args[i] = n;
                        ArgsTranslated++;
                    }
                }
            }
            catch
            {
            }
        }
    }
}
