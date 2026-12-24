using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.VFX;
using KingArt.Entities.Components;

namespace DoW4Tyranids
{
    /// <summary>
    /// Hive colours for effects that belong to Tyranid units: warm Ork hues (Waaagh! green, fire orange/yellow) are
    /// turned to hive purple on particle systems, VFX graphs (exposed colour properties) and particle materials.
    /// Effects are pooled and shared with Ork units, so the original colours are kept and put back when the same
    /// object is used for a non-Tyranid owner (Set(go, false)).
    /// </summary>
    internal static class Tint
    {
        sealed class Saved
        {
            public readonly List<(ParticleSystem ps, ParticleSystem.MinMaxGradient start)> Ps = new List<(ParticleSystem, ParticleSystem.MinMaxGradient)>();

            public readonly List<(VisualEffect ve, string prop, Vector4 v)> Vfx = new List<(VisualEffect, string, Vector4)>();
            public readonly List<(Material m, int id, Color c)> Mats = new List<(Material, int, Color)>();
        }

        static readonly Dictionary<IntPtr, Saved> Tinted = new Dictionary<IntPtr, Saved>();
        static readonly int[] ColorIds =
        {
            Shader.PropertyToID("_BaseColor"), Shader.PropertyToID("_Color"), Shader.PropertyToID("_TintColor"),
            Shader.PropertyToID("_EmissiveColor"), Shader.PropertyToID("_EmissionColor"), Shader.PropertyToID("_UnlitColor"),
        };

        internal const float Hue = 0.79f;
        internal static bool On = true;
        internal static int Objects, Restored;

        internal static void Set(GameObject go, bool tyranid)
        {
            if (go == null) return;
            var key = go.Pointer;
            bool has = Tinted.TryGetValue(key, out var saved);
            if (tyranid == has) return;
            if (tyranid)
            {
                Tinted[key] = Apply(go);
                Objects++;
            }
            else
            {
                Restore(saved);
                Tinted.Remove(key);
                Restored++;
            }
        }

        static Saved Apply(GameObject go)
        {
            var s = new Saved();
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                try
                {
                    var main = ps.main;
                    var start = main.startColor;
                    var c = start.color;
                    if (c.a > 0.01f && c.r + c.g + c.b > 0.01f)
                    {
                        var n = Shift(c);
                        if (n != c)
                        {
                            s.Ps.Add((ps, start));
                            main.startColor = new ParticleSystem.MinMaxGradient(n);
                        }
                    }
                    var r = ps.GetComponent<ParticleSystemRenderer>();
                    if (r != null) TintMaterial(s, r.material);
                }
                catch
                {
                }
            }

            foreach (var ve in go.GetComponentsInChildren<VisualEffect>(true))
            {
                try
                {
                    var asset = ve.visualEffectAsset;
                    if (asset == null) continue;
                    var props = new Il2CppSystem.Collections.Generic.List<VFXExposedProperty>();
                    asset.GetExposedProperties(props);
                    foreach (var p in props)
                    {
                        var n = p.name;
                        if (string.IsNullOrEmpty(n) || !ve.HasVector4(n)) continue;
                        var low = n.ToLowerInvariant();
                        if (!(low.Contains("color") || low.Contains("colour") || low.Contains("tint") || low.Contains("emiss"))) continue;
                        var v = ve.GetVector4(n);
                        s.Vfx.Add((ve, n, v));
                        var c = Shift(new Color(v.x, v.y, v.z, v.w));
                        ve.SetVector4(n, new Vector4(c.r, c.g, c.b, c.a));
                    }
                }
                catch
                {
                }
            }

            return s;
        }

        static void TintMaterial(Saved s, Material m)
        {
            if (m == null) return;
            foreach (var id in ColorIds)
            {
                if (!m.HasProperty(id)) continue;
                var c = m.GetColor(id);
                s.Mats.Add((m, id, c));
                m.SetColor(id, Shift(c));
            }
        }

        static void Restore(Saved s)
        {
            if (s == null) return;
            foreach (var (ps, start) in s.Ps)
            {
                try
                {
                    if (ps == null) continue;
                    var main = ps.main;
                    main.startColor = start;
                }
                catch
                {
                }
            }

            foreach (var (ve, n, v) in s.Vfx)
            {
                try
                {
                    if (ve != null) ve.SetVector4(n, v);
                }
                catch
                {
                }
            }

            foreach (var (m, id, c) in s.Mats)
            {
                try
                {
                    if (m != null) m.SetColor(id, c);
                }
                catch
                {
                }
            }
        }

        internal static Color Shift(Color c)
        {
            float a = c.a;
            float max = Mathf.Max(c.r, Mathf.Max(c.g, c.b));
            float scale = max > 1f ? max : 1f;
            Color.RGBToHSV(new Color(c.r / scale, c.g / scale, c.b / scale), out var h, out var sat, out var v);
            // warm/green hues only (red 0.0 stays: blood), greys stay
            if (sat < 0.15f || h < 0.03f || h > 0.5f) return c;
            var o = Color.HSVToRGB(Hue, Mathf.Min(1f, sat * 0.9f), v);
            return new Color(o.r * scale, o.g * scale, o.b * scale, a);
        }

        /// <summary>ProjectileVisualPuppet.Init postfix: projectiles fired by Tyranid units get hive colours.</summary>
        public static void ProjectileInit(Assets.Code.Combat.Projectiles.ProjectileVisualPuppet __instance, int __3)
        {
            try
            {
                bool tyr = IsTyr(__3);
                Set(__instance._root, tyr);
                var a = __instance._pooledVFX;
                if (a != null) Set(a.gameObject, tyr);
                var b = __instance._pooledShurikenEffect;
                if (b != null) Set(b.gameObject, tyr);
            }
            catch
            {
            }
        }

        static bool IsTyr(int entity)
        {
            if (entity <= 0 || !Plugin.AnyTyranids) return false;
            int slot = (int)KingArt.Entities.PuppetFactory.Instance.EntityService.GetBattleSlotId(entity);
            return slot > 0 && Plugin.IsTyranidSlot(slot);
        }

        // effects kept visible under Tyranid donors (Overlay.HideDonor): tinted while attached, restored when they leave
        static readonly Dictionary<IntPtr, (GameObject go, Transform owner)> Attached = new Dictionary<IntPtr, (GameObject, Transform)>();

        internal static void UnderTyranid(Renderer r, Transform owner)
        {
            try
            {
                var top = r.GetComponentInParent<KingArt.VFX.Pooling.AbstractPooledVFX>(true);
                var go = top != null ? top.gameObject : r.gameObject;
                if (Attached.ContainsKey(go.Pointer)) return;
                Set(go, true);
                Attached[go.Pointer] = (go, owner);
            }
            catch
            {
            }
        }

        static float _nextCheck;

        internal static void CheckAttached(float now)
        {
            if (now < _nextCheck || Attached.Count == 0) return;
            _nextCheck = now + 0.5f;
            List<IntPtr> gone = null;
            foreach (var kv in Attached)
            {
                var (go, owner) = kv.Value;
                bool still = false;
                try
                {
                    still = go != null && owner != null && go.activeInHierarchy && go.transform.IsChildOf(owner);
                }
                catch
                {
                }

                if (still) continue;
                try
                {
                    if (go != null) Set(go, false);
                    else Tinted.Remove(kv.Key);
                }
                catch
                {
                }

                (gone ??= new List<IntPtr>()).Add(kv.Key);
            }

            if (gone != null)
                foreach (var k in gone)
                    Attached.Remove(k);
        }

        public static void Install(HarmonyLib.Harmony h)
        {
            if (!On) return;
            int n = 0;
            try
            {
                h.Patch(HarmonyLib.AccessTools.Method(typeof(Assets.Code.Combat.Projectiles.ProjectileVisualPuppet), "Init",
                        new[] { typeof(KingArt.Entities.IPuppetFactory), typeof(int), typeof(string), typeof(int), typeof(KingArt.BattleLib.Combat.WeaponModelId), typeof(int), typeof(Vector3), typeof(Vector3), typeof(Vector3), typeof(bool), typeof(int) }),
                    postfix: new HarmonyLib.HarmonyMethod(typeof(Tint), nameof(ProjectileInit)));
                n++;
            }
            catch (Exception e)
            {
                Plugin.Note("tint: projectile Init: " + e.Message);
            }

            var mc = typeof(KingArt.Dow.Pool.ModelInstanceVfxController);
            foreach (var name in new[] { "UpdateBattleSlotId", "InitializeModelConfigs", "InitializeVehicleConfigs" })
                try
                {
                    h.Patch(HarmonyLib.AccessTools.Method(mc, name), postfix: new HarmonyLib.HarmonyMethod(typeof(Tint), nameof(FilterStatusVfx)));
                    n++;
                }
                catch (Exception e)
                {
                    Plugin.Note($"tint: ModelInstanceVfxController.{name}: {e.Message}");
                }

            Plugin.Note($"tint: {n} effect hooks");
        }

        // Ork status effect visuals on Tyranid models (the Waaagh! green fire of the buff stratagem samples the hidden
        // donor's skinned mesh, so hiding the donor does not hide it): dropped from the model's effect list.
        internal static int StatusDropped;
        static int _filterCalls;
        static readonly HashSet<string> StatusLogged = new HashSet<string>();
        static readonly HashSet<int> WaaaghTypes = new HashSet<int> { 10, 21, 33 }; // UnleashTheWaaagh, WaaaghCry, WaaaaghOverload

        public static void FilterStatusVfx(KingArt.Dow.Pool.ModelInstanceVfxController __instance) => FilterStatusVfxOf(__instance, false);

        internal static void FilterStatusVfxOf(KingArt.Dow.Pool.ModelInstanceVfxController __instance, bool known)
        {
            try
            {
                int slot = __instance._battleSlotId;
                var l = __instance._effectConfigs;
                var id = __instance._identifier ?? "";
                // unit clones are md_tyr_* (slot not known yet when the configs are built); Hive twins of other Ork
                // units keep Ork model ids and are caught when their slot arrives (UpdateBattleSlotId)
                if (!known && !id.StartsWith("md_tyr_", StringComparison.Ordinal) && (slot <= 0 || !Plugin.IsTyranidSlot(slot))) return;
                if (l == null) return;
                for (int i = l.Count - 1; i >= 0; i--)
                {
                    var c = l[i];
                    if (c == null) continue;
                    int st = (int)c.StatusEffectType;
                    var n = c.Name ?? "";
                    if (StatusLogged.Add(__instance._identifier + "|" + n + "|" + st))
                        Plugin.Note($"tint: {__instance._identifier} slot {slot} effect '{n}' type {c.EffectType} status {c.StatusEffectType}");
                    if (WaaaghTypes.Contains(st) || n.IndexOf("waaagh", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        l.RemoveAt(i);
                        StatusDropped++;
                    }
                }
            }
            catch (Exception e)
            {
                if (StatusLogged.Add("err")) Plugin.Note("tint status vfx: " + e.Message);
            }
        }

        // ---- Ork decals (hero selection circle) on Tyranid units: purple copy of the material
        static readonly Dictionary<IntPtr, Material> PurpleOf = new Dictionary<IntPtr, Material>();
        static readonly Dictionary<IntPtr, Texture2D> PurpleTex = new Dictionary<IntPtr, Texture2D>();
        static readonly string[] TexProps = { "_BaseColorMap", "_MainTex", "_BaseMap", "_EmissiveColorMap", "_MaskMap_Decal" };
        static float _nextDecals;
        internal static int Decals;

        // Ork selection decals (hero circle DecalMaterial_HeroCircle_ORK on SelectionCircle(Clone), a MeshRenderer, not a
        // DecalProjector): shared materials, so while the local player is Tyranid their texture is swapped for a purple copy
        // and put back when the battle ends (Restore).
        static readonly List<(Material m, string prop, Texture orig)> SwappedMats = new List<(Material, string, Texture)>();
        static readonly HashSet<IntPtr> SeenMats = new HashSet<IntPtr>();
        static int _decalScans;

        internal static void DecalTick(float now)
        {
            if (!On || now < _nextDecals || !Plugin.RenameActive || _decalScans > 40) return;
            _nextDecals = now + 3f;
            _decalScans++;
            try
            {
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (m == null || !SeenMats.Add(m.Pointer)) continue;
                    var n = m.name;
                    if (!n.StartsWith("DecalMaterial_", StringComparison.Ordinal) || !n.EndsWith("_ORK", StringComparison.Ordinal)) continue;
                    foreach (var tp in new[] { "_MainTex", "_BaseColorMap", "_BaseMap" })
                    {
                        if (!m.HasProperty(tp)) continue;
                        var t = m.GetTexture(tp);
                        if (t == null) continue;
                        var nt = PurpleTexture(t);
                        if (nt == null) continue;
                        SwappedMats.Add((m, tp, t));
                        m.SetTexture(tp, nt);
                        Decals++;
                        Plugin.Note($"tint: {n}.{tp} {t.name} -> purple");
                    }
                }
            }
            catch (Exception e)
            {
                Plugin.Note("tint decals: " + e.Message);
                _decalScans = 99;
            }
        }

        /// <summary>Battle over: shared Ork materials back to their own textures.</summary>
        internal static void RestoreShared()
        {
            foreach (var (m, tp, t) in SwappedMats)
            {
                try
                {
                    if (m != null && t != null) m.SetTexture(tp, t);
                }
                catch
                {
                }
            }

            SwappedMats.Clear();
            SeenMats.Clear();
            _decalScans = 0;
            _nextDecals = 0f;
        }

        static Material Purple(Material src)
        {
            if (PurpleOf.TryGetValue(src.Pointer, out var m) && m != null) return m;
            m = new Material(src) { name = src.name + "_TYR", hideFlags = HideFlags.DontUnloadUnusedAsset };
            foreach (var id in ColorIds)
                if (m.HasProperty(id))
                    m.SetColor(id, Shift(m.GetColor(id)));
            foreach (var tp in TexProps)
            {
                if (!m.HasProperty(tp)) continue;
                var t = m.GetTexture(tp);
                if (t == null) continue;
                var nt = PurpleTexture(t);
                if (nt != null) m.SetTexture(tp, nt);
            }

            PurpleOf[src.Pointer] = m;
            Plugin.Note($"tint: purple copy of {src.name}");
            return m;
        }

        static Texture2D PurpleTexture(Texture t)
        {
            if (PurpleTex.TryGetValue(t.Pointer, out var c) && c != null) return c;
            var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(t, rt);
            RenderTexture.active = rt;
            var tex = new Texture2D(t.width, t.height, TextureFormat.RGBA32, true) { name = t.name + "_TYR", hideFlags = HideFlags.DontUnloadUnusedAsset };
            tex.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels();
            for (int i = 0; i < px.Length; i++) px[i] = Shift(px[i]);
            tex.SetPixels(px);
            tex.Apply(true);
            PurpleTex[t.Pointer] = tex;
            return tex;
        }

        internal static string Status() => $"tint {Objects}/{Restored}, decals {Decals}, status-vfx dropped {StatusDropped}";
    }
}
