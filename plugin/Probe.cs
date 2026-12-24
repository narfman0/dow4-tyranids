using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Factions;
using KingArt.Data;
using UnityEngine;

namespace DoW4Tyranids
{
    /// <summary>
    /// Test-only investigation pass (config Test/Probe): full data dumps of the Ork faction pieces that are
    /// still shared (stratagems, Waaagh config, a unit with its audio/VFX refs, abilities), fires every Ork
    /// stratagem for the probe slot, and lists world objects (flat quads, decals) and HUD pieces that look Ork.
    /// Output: debug/probe_data.txt, debug/probe_scene.txt.
    /// </summary>
    internal static class Probe
    {
        internal static bool On;
        internal static int Slot = 1;
        internal static float StratAt = 20f, ScanAt = 45f, TX = 208f, TY = -244f, CX = 180f, CY = -300f, Radius = 110f;
        static float _t;
        static int _stage;
        static bool _vfxDone;

        static void Vfx()
        {
            try
            {
                var vp = Path.Combine(Plugin.DebugDir, "probe_vfx.txt");
                using var vw = new StreamWriter(vp, false);
                var roots = new List<Vector3>();
                foreach (var inst in Overlay.All)
                    if (inst.Root != null) roots.Add(inst.Root.position);
                bool NearOverlay(Vector3 p)
                {
                    foreach (var r in roots)
                        if ((r - p).sqrMagnitude < 25f) return true;
                    return false;
                }

                vw.WriteLine("# VisualEffect components within 5 m of a Tyranid overlay");
                foreach (var ve in UnityEngine.Object.FindObjectsOfType<UnityEngine.VFX.VisualEffect>())
                {
                    if (ve == null || !NearOverlay(ve.transform.position)) continue;
                    vw.WriteLine($"{PathOf(ve.transform)} asset {(ve.visualEffectAsset == null ? "-" : ve.visualEffectAsset.name)} enabled {ve.enabled}/{ve.gameObject.activeInHierarchy} alive {ve.aliveParticleCount}");
                }

                vw.WriteLine("# visible renderers within 6 m of a Tyranid overlay (not ours, not hidden)");
                foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
                {
                    if (r == null || !r.enabled || r.forceRenderingOff || !r.gameObject.activeInHierarchy) continue;
                    var c = r.bounds.center;
                    bool near = false;
                    foreach (var rp in roots)
                        if ((rp - c).sqrMagnitude < 36f) near = true;
                    if (!near || r.gameObject.name.StartsWith("tyr_", StringComparison.Ordinal)) continue;
                    var m = r.sharedMaterial;
                    vw.WriteLine($"{r.GetIl2CppType().Name} {PathOf(r.transform)} mat {(m == null ? "-" : m.name)} shader {(m == null || m.shader == null ? "-" : m.shader.name)} size {r.bounds.size}");
                }

                vw.WriteLine("# ParticleSystems within 5 m of a Tyranid overlay");
                foreach (var ps in UnityEngine.Object.FindObjectsOfType<ParticleSystem>())
                {
                    if (ps == null || !NearOverlay(ps.transform.position)) continue;
                    vw.WriteLine($"{PathOf(ps.transform)} playing {ps.isPlaying} count {ps.particleCount}");
                }
            }
            catch (Exception e)
            {
                Plugin.Note("probe vfx: " + e.Message);
            }
        }

        public static void Tick(float dt)
        {
            if (!On || Lobby.CurrentGame == null) return;
            _t += dt;
            try
            {
                if (_stage == 0 && _t > 8f)
                {
                    _stage = 1;
                    DumpData();
                }
                else if (_stage == 1 && _t > StratAt)
                {
                    _stage = 2;
                    Stratagems();
                }
                else if (_stage == 2 && _t > StratAt + 8f && !_vfxDone)
                {
                    _vfxDone = true;
                    Vfx();
                }
                else if (_stage == 2 && _t > ScanAt)
                {
                    _stage = 3;
                    Scene();
                }
            }
            catch (Exception e)
            {
                Plugin.Note($"probe stage {_stage} failed: {e}");
            }
        }

        static void Full(StreamWriter w, string title, Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase o, int depth = 9, bool intoAssets = false, int cap = 4000)
        {
            w.WriteLine($"## {title} ({(o == null ? "null" : Graph.Runtime(o).GetType().Name)})");
            if (o == null) return;
            int n = 0;
            var v = new Graph.Visitor
            {
                MaxDepth = depth,
                IntoAssets = intoAssets,
                Seen = (p, s) =>
                {
                    if (n++ < cap) w.WriteLine($"  {p} = \"{s}\"");
                },
                Value = (p, x) =>
                {
                    if (n++ < cap) w.WriteLine($"  {p} = {x}");
                }
            };
            try
            {
                Graph.Walk(o, v);
            }
            catch (Exception e)
            {
                w.WriteLine("  ! " + e.Message);
            }

            if (n >= cap) w.WriteLine($"  ... {n - cap} more lines cut");
        }

        static void DumpData()
        {
            var path = Path.Combine(Plugin.DebugDir, "probe_data.txt");
            using var w = new StreamWriter(path, false) { AutoFlush = true };

            w.WriteLine("# stratagem collections");
            foreach (var kv in StratagemCollectionData.DataByName)
            {
                var c = kv.Value;
                var names = new List<string>();
                if (c?.Stratagems != null)
                    for (int i = 0; i < c.Stratagems.Count; i++)
                        names.Add(c.Stratagems[i]?.name ?? "null");
                w.WriteLine($"{kv.Key}: {string.Join(", ", names)}");
            }

            foreach (var kv in StratagemData.DataByName)
            {
                if (kv.Key.IndexOf("_ork_", StringComparison.Ordinal) < 0 || kv.Key.StartsWith("tls", StringComparison.Ordinal)) continue;
                Full(w, "stratagem " + kv.Key, kv.Value, 10);
            }

            Full(w, "ResourceConfiguration.Main", Configs.Configurations.ResourceConfiguration.MainResourceConfig, 6);

            if (UnitData.DataByName.TryGetValue("unit_ork_shootaboy_shoota_default", out var u)) Full(w, "unit_ork_shootaboy_shoota_default (into assets)", u, 7, true, 6000);
            if (UnitData.DataByName.TryGetValue("unit_ork_warbossuniq_default", out var hb)) Full(w, "unit_ork_warbossuniq_default", hb, 6, false, 3000);
            if (StructureData.DataByName.TryGetValue("bdg_ork_production1_s1", out var sd)) Full(w, "bdg_ork_production1_s1 (into assets)", sd, 6, true, 4000);

            w.WriteLine("# shout assignments");
            foreach (var mn in new[] { "md_ork_shootaboy_shoota", "md_ork_choppaboy_choppa", "md_ork_warbossuniq" })
                if (ModelData.DataByName.TryGetValue(mn, out var md))
                    Full(w, "model " + mn + " (shouts only)", md.Shouts, 5, false, 800);

            w.WriteLine("# ork abilities");
            var abis = new List<string>();
            foreach (var kv in AbstractAbilityData.DataByName)
                if (kv.Key.IndexOf("_ork_", StringComparison.Ordinal) >= 0 && !kv.Key.StartsWith("tls", StringComparison.Ordinal))
                    abis.Add(kv.Key);
            abis.Sort(StringComparer.Ordinal);
            w.WriteLine(string.Join("\n", abis));
            foreach (var a in new[] { "abi_ork_bbossuniq_waaaghcry", "abi_ork_bbosssquiguniq_generatewaaagh", "abi_ork_wurrboyuniq_dagaze" })
                if (AbstractAbilityData.DataByName.TryGetValue(a, out var ad))
                    Full(w, "ability " + a, ad, 8, false, 2000);
            if (Assets.Code.Data.Buff.MultipleComponentBasedBuffData.DataByName.TryGetValue("buff_ork_banner_overcharge", out var bo))
                Full(w, "buff buff_ork_banner_overcharge (into assets)", bo, 9, true, 3000);
            if (StratagemData.DataByName.TryGetValue("strat_tyr_buff_bannerovercharge", out var tb)) Full(w, "stratagem strat_tyr_buff_bannerovercharge", tb, 10);
            w.WriteLine("# visual effect data");
            foreach (var kv in VisualEffectData.DataByName)
                if (kv.Key.IndexOf("status", StringComparison.Ordinal) >= 0 || kv.Key.IndexOf("buff", StringComparison.Ordinal) >= 0 || kv.Key.IndexOf("waaagh", StringComparison.Ordinal) >= 0)
                    w.WriteLine(kv.Key);
            Plugin.Note($"probe: data written to {path}");
        }

        static void Stratagems()
        {
            var ss = KingArt.BattleLib.Battle.StratagemSystem;
            var ids = new Il2CppSystem.Collections.Generic.List<KingArt.BattleLib.Stratagem.StratagemId>();
            ss.FillBattleSlotStratagemsInto((BattleSlotId)Slot, ids);
            var names = new List<string>();
            for (int i = 0; i < ids.Count; i++) names.Add(ss.GetStratagemIdentifier(ids[i]));
            Plugin.Note($"probe: slot {Slot} stratagems: {string.Join(", ", names)}");
            int k = 0;
            foreach (var id in names)
            {
                var pos = new Vectrics.Vector2D(TX + (k % 3) * 14f, TY + (k / 3) * 14f);
                bool ok;
                try
                {
                    var target = new KingArt.BattleLib.Stratagem.StratagemTargetInfo(-1, -1, pos, new Vectrics.Vector2D(0f, 1f), -1);
                    ok = ss.ForceTriggerStratagem((BattleSlotId)Slot, id, target, true);
                }
                catch (Exception e)
                {
                    Plugin.Note($"probe: stratagem {id} threw {e.Message}");
                    ok = false;
                }

                Plugin.Note($"probe: stratagem {id} at {pos.X:0},{pos.Y:0}: {(ok ? "fired" : "refused")}");
                k++;
            }
        }

        static string PathOf(Transform t)
        {
            var sb = new StringBuilder(t.name);
            for (int i = 0; i < 7 && t.parent != null; i++)
            {
                t = t.parent;
                sb.Insert(0, t.name + "/");
            }

            return sb.ToString();
        }

        static string Textures(Material m)
        {
            if (m == null) return "no material";
            var sb = new StringBuilder($"{m.name} [{m.shader?.name}]");
            try
            {
                foreach (var p in m.GetTexturePropertyNames())
                {
                    var tx = m.GetTexture(p);
                    if (tx != null) sb.Append($" {p}={tx.name}");
                }
            }
            catch
            {
            }

            return sb.ToString();
        }

        static bool Near(Vector3 p) => (p.x - CX) * (p.x - CX) + (p.z - CY) * (p.z - CY) < Radius * Radius;

        static void Scene()
        {

            var path = Path.Combine(Plugin.DebugDir, "probe_scene.txt");
            using var w = new StreamWriter(path, false) { AutoFlush = true };

            w.WriteLine("# decal projectors near the probe area");
            foreach (var d in UnityEngine.Object.FindObjectsOfType<UnityEngine.Rendering.HighDefinition.DecalProjector>())
            {
                var p = d.transform.position;
                if (!Near(p)) continue;
                w.WriteLine($"{PathOf(d.transform)} at {p.x:0.0},{p.y:0.0},{p.z:0.0} enabled {d.enabled}/{d.gameObject.activeInHierarchy} size {d.size} fade {d.fadeFactor} :: {Textures(d.material)}");
            }

            w.WriteLine("# flat renderers (>3 m wide, <0.6 m high) near the probe area");
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var b = r.bounds;
                if (!Near(b.center) || Math.Max(b.size.x, b.size.z) < 3f || b.size.y > 0.6f) continue;
                w.WriteLine($"{PathOf(r.transform)} {r.GetIl2CppType().Name} at {b.center.x:0.0},{b.center.y:0.0},{b.center.z:0.0} size {b.size.x:0.0}x{b.size.y:0.00}x{b.size.z:0.0} off {r.forceRenderingOff} :: {Textures(r.sharedMaterial)}");
            }

            w.WriteLine("# HUD images with ork/waaagh in sprite or texture name");
            foreach (var im in UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.Image>())
            {
                if (im == null || !im.isActiveAndEnabled) continue;
                var sp = im.sprite;
                var n = (sp == null ? "" : sp.name + " " + (sp.texture == null ? "" : sp.texture.name)).ToLowerInvariant();
                if (n.IndexOf("ork", StringComparison.Ordinal) < 0 && n.IndexOf("waaagh", StringComparison.Ordinal) < 0) continue;
                var rt = im.rectTransform.rect;
                w.WriteLine($"{PathOf(im.transform)} sprite {sp?.name} tex {sp?.texture?.name} {sp?.texture?.width}x{sp?.texture?.height} rect {sp?.rect} shown {rt.width:0}x{rt.height:0}");
            }

            foreach (var im in UnityEngine.Object.FindObjectsOfType<UnityEngine.UI.RawImage>())
            {
                if (im == null || !im.isActiveAndEnabled || im.texture == null) continue;
                var n = im.texture.name.ToLowerInvariant();
                if (n.IndexOf("ork", StringComparison.Ordinal) < 0 && n.IndexOf("waaagh", StringComparison.Ordinal) < 0) continue;
                w.WriteLine($"{PathOf(im.transform)} rawimage {im.texture.name} {im.texture.width}x{im.texture.height}");
            }

            w.WriteLine("# HUD texts mentioning waaagh/ork");
            foreach (var t in UnityEngine.Object.FindObjectsOfType<TMPro.TMP_Text>())
            {
                if (t == null || !t.isActiveAndEnabled) continue;
                var s = t.text ?? "";
                var l = s.ToLowerInvariant();
                if (l.IndexOf("waaagh", StringComparison.Ordinal) < 0 && l.IndexOf("ork", StringComparison.Ordinal) < 0 && l.IndexOf("synapse", StringComparison.Ordinal) < 0) continue;
                w.WriteLine($"{PathOf(t.transform)} text \"{s.Replace('\n', ' ')}\" font {t.font?.name}");
            }

            w.WriteLine("# everything under the top object of each vehicle-donor overlay (biovore, carnifex, trygon, hive tyrant)");
            var seenRoots = new HashSet<IntPtr>();
            foreach (var inst in Overlay.All)
            {
                if (inst.Spec == null || inst.Root == null) continue;
                if (inst.Spec.Name != "biovore" && inst.Spec.Name != "carnifex" && inst.Spec.Name != "trygon" && inst.Spec.Name != "hive_tyrant") continue;
                var top = inst.Root.root;
                if (!seenRoots.Add(top.Pointer)) continue;
                w.WriteLine($"## {inst.Spec.Name} ({inst.Id}) root {PathOf(inst.Root)} top {top.name}");
                foreach (var r in top.GetComponentsInChildren<Renderer>(true))
                {
                    var b = r.bounds;
                    w.WriteLine($"  R {PathOf(r.transform)} {r.GetIl2CppType().Name} enabled {r.enabled} active {r.gameObject.activeInHierarchy} off {r.forceRenderingOff} under-root {r.transform.IsChildOf(inst.Root)} size {b.size.x:0.0}x{b.size.y:0.00}x{b.size.z:0.0} :: {Textures(r.sharedMaterial)}");
                }

                foreach (var d in top.GetComponentsInChildren<UnityEngine.Rendering.HighDefinition.DecalProjector>(true))
                    w.WriteLine($"  D {PathOf(d.transform)} enabled {d.enabled} size {d.size} :: {Textures(d.material)}");
                var c = inst.Root.position;
                foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
                {
                    if (r == null || !r.enabled || r.forceRenderingOff || r.transform.IsChildOf(top)) continue;
                    var b = r.bounds;
                    if ((b.center - c).sqrMagnitude > 12f * 12f || b.size.magnitude > 60f) continue;
                    w.WriteLine($"  near {PathOf(r.transform)} {r.GetIl2CppType().Name} size {b.size.x:0.0}x{b.size.y:0.00}x{b.size.z:0.0} :: {Textures(r.sharedMaterial)}");
                }
            }

            Plugin.Note($"probe: scene written to {path}");
        }
    }
}
