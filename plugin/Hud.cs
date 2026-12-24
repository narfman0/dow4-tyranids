using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace DoW4Tyranids
{
    /// <summary>
    /// Tyranid in-game HUD: while the local player is Tyranid, every Image under the Ork HUD
    /// (InGameHud_ORK, ORK_UnitBar) whose sprite has a Tyranid version in hud/*.png gets that version
    /// (same rect, pivot, 9-slice border and pixels-per-unit, so sliced and filled images keep working).
    /// Built by tools/make_hud.py: purple frames, the faction badge for the Ork glyphs, BIOMASS for WAAAGH!.
    /// </summary>
    internal static class Hud
    {
        static readonly Dictionary<string, Sprite> Mine = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        static readonly HashSet<string> Missing = new HashSet<string>(StringComparer.Ordinal);
        static readonly HashSet<IntPtr> OurSprites = new HashSet<IntPtr>();
        static readonly HashSet<string> Seen = new HashSet<string>(StringComparer.Ordinal);
        static readonly HashSet<IntPtr> OurTextures = new HashSet<IntPtr>();
        static readonly Dictionary<IntPtr, Texture2D> RawDone = new Dictionary<IntPtr, Texture2D>();

        static Texture2D RecolorWhole(Texture t)
        {
            try
            {
                var rt = RenderTexture.GetTemporary(t.width, t.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                var prev = RenderTexture.active;
                Graphics.Blit(t, rt);
                RenderTexture.active = rt;
                var tex = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false) { name = "tyr_" + t.name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                tex.ReadPixels(new Rect(0, 0, t.width, t.height), 0, 0);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                var px = tex.GetPixels();
                for (int i = 0; i < px.Length; i++) px[i] = Purple(px[i]);
                tex.SetPixels(px);
                tex.Apply(false);
                return tex;
            }
            catch (Exception e)
            {
                Plugin.Note($"hud raw recolor {t.name}: {e.Message}");
                return null;
            }
        }

        static Color Purple(Color c)
        {
            Color.RGBToHSV(c, out var hh, out var ss, out var vv);
            if (!(ss > 0.25f && hh > 10f / 360f && hh < 70f / 360f)) return c;
            var o = Color.HSVToRGB(285f / 360f, Mathf.Min(1f, ss * 0.85f), vv * 0.8f);
            return new Color(o.r, o.g, o.b, c.a);
        }
        static GameObject _root;
        static float _next, _t;
        internal static int Swapped, Scans, Recolored, Tinted;
        static readonly Dictionary<IntPtr, Texture2D> Atlases = new Dictionary<IntPtr, Texture2D>();

        /// <summary>The sprite's pixels (GPU read-back of its atlas), Ork hazard yellow/orange/rust turned hive purple.</summary>
        static Texture2D Recolor(Sprite sp, string name)
        {
            try
            {
                var src = sp.texture;
                if (src == null) return null;
                if (!Atlases.TryGetValue(src.Pointer, out var atlas) || atlas == null)
                {
                    var rt = RenderTexture.GetTemporary(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                    var prev = RenderTexture.active;
                    Graphics.Blit(src, rt);
                    RenderTexture.active = rt;
                    atlas = new Texture2D(src.width, src.height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontUnloadUnusedAsset };
                    atlas.ReadPixels(new Rect(0, 0, src.width, src.height), 0, 0);
                    atlas.Apply(false);
                    RenderTexture.active = prev;
                    RenderTexture.ReleaseTemporary(rt);
                    Atlases[src.Pointer] = atlas;
                }

                var r = sp.textureRect;
                int x = Mathf.RoundToInt(r.x), y = Mathf.RoundToInt(r.y), w = Mathf.RoundToInt(r.width), h = Mathf.RoundToInt(r.height);
                if (w <= 0 || h <= 0) return null;
                var px = atlas.GetPixels(x, y, w, h);
                for (int i = 0; i < px.Length; i++)
                {
                    var c = px[i];
                    Color.RGBToHSV(c, out var hh, out var ss, out var vv);
                    if (ss > 0.25f && hh > 10f / 360f && hh < 70f / 360f)
                    {
                        var o = Color.HSVToRGB(285f / 360f, Mathf.Min(1f, ss * 0.85f), vv * 0.8f);
                        px[i] = new Color(o.r, o.g, o.b, c.a);
                    }
                }

                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "tyr_hud_" + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                tex.SetPixels(px);
                tex.Apply(false);
                if (Probe.On)
                {
                    File.WriteAllBytes(Path.Combine(Plugin.DebugDir, "hud_" + name + ".png"), ImageConversion.EncodeToPNG(tex));
                    Plugin.Note($"hud recolored {name} {w}x{h} from {src.name} rect {r}");
                }

                return tex;
            }
            catch (Exception e)
            {
                Plugin.Note($"hud recolor {name}: {e.Message}");
                return null;
            }
        }

        public static void Tick(float dt)
        {
            if (Lobby.CurrentGame == null)
            {
                _root = null;
                _t = 0;
                return;
            }

            _t += dt;
            if (_t < _next) return;
            _next = _t + (_t < 120f ? 1f : 4f);
            if (!Plugin.RenameActive) return;
            try
            {
                Scan();
            }
            catch (Exception e)
            {
                Plugin.Note("hud: " + e.Message);
                _next = _t + 30f;
            }
        }

        static void Scan()
        {
            if (_root == null)
            {
                var ork = GameObject.Find("InGameHud_ORK");
                // the whole in-game HUD: some Ork-tinted parts (unit bar frame) sit beside the Ork-specific prefab
                _root = ork != null && ork.transform.parent != null ? ork.transform.parent.gameObject : ork;

                if (_root == null) return;
                Plugin.Note("hud: Ork HUD found, swapping sprites");
            }

            Scans++;
            foreach (var ri in _root.GetComponentsInChildren<RawImage>(true))
            {
                var t = ri.texture;
                if (t == null || OurTextures.Contains(t.Pointer)) continue;
                if (Plugin.CensusOn && Seen.Add("raw:" + t.name) && Seen.Count < 450)
                    Plugin.Note($"hud raw {t.name} {t.width}x{t.height} at {ri.transform.parent?.name}/{ri.name}");
                if (t.name.IndexOf("ork", StringComparison.OrdinalIgnoreCase) < 0 && t.name.IndexOf("unitbar", StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!RawDone.TryGetValue(t.Pointer, out var nt))
                {
                    nt = RecolorWhole(t);
                    RawDone[t.Pointer] = nt;
                    if (nt != null) OurTextures.Add(nt.Pointer);
                }

                if (nt != null)
                {
                    ri.texture = nt;
                    Recolored++;
                }
            }

            foreach (var im in _root.GetComponentsInChildren<Image>(true))
            {
                // grey sprites coloured by the faction palette (unit bar frame, spikes): Ork yellow tint -> hive purple
                var col = im.color;
                Color.RGBToHSV(col, out var ch, out var cs, out var cv);
                if (cs > 0.25f && ch > 10f / 360f && ch < 70f / 360f)
                {
                    var o = Color.HSVToRGB(285f / 360f, Mathf.Min(1f, cs * 0.85f), cv * 0.85f);
                    im.color = new Color(o.r, o.g, o.b, col.a);
                    Tinted++;
                }

                var sp = im.sprite;
                if (sp == null || OurSprites.Contains(sp.Pointer)) continue;
                var name = sp.name;
                if (name.EndsWith("(Clone)", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 7);
                if (Plugin.CensusOn && Seen.Add(name) && Seen.Count < 400)
                    Plugin.Note($"hud sprite {name} tex {(sp.texture == null ? "-" : sp.texture.name)} at {im.transform.parent?.name}/{im.name}");
                bool unitBarFrame = name == "Background" && im.name == "UnitBar";
                if (!(name.StartsWith("ORK_", StringComparison.Ordinal) || name.StartsWith("OKR_", StringComparison.Ordinal) ||
                      name.StartsWith("WAAAGH", StringComparison.Ordinal) || unitBarFrame ||
                      (sp.texture != null && sp.texture.name.IndexOf("ORK_", StringComparison.Ordinal) >= 0))) continue;
                var mine = Get(unitBarFrame ? "ORK_UnitBar_Background" : name, sp);
                if (mine == null) continue;
                im.sprite = mine;
                Swapped++;
            }
        }

        static Sprite Get(string name, Sprite like)
        {
            if (Mine.TryGetValue(name, out var s) && s != null) return s;
            if (Missing.Contains(name)) return null;
            var path = Path.Combine(Plugin.Dir, "hud", name + ".png");
            Texture2D tex;
            if (File.Exists(path))
            {
                tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "tyr_hud_" + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                ImageConversion.LoadImage(tex, File.ReadAllBytes(path), false);
            }
            else
            {
                // no prepared picture (e.g. the unit bar atlas): recolour the game's own sprite at runtime
                tex = Recolor(like, name);
                if (tex == null)
                {
                    Missing.Add(name);
                    return null;
                }

                Recolored++;
            }
            var r = like.rect;
            var pivot = new Vector2(r.width > 0 ? like.pivot.x / r.width : 0.5f, r.height > 0 ? like.pivot.y / r.height : 0.5f);
            // our PNG is the sprite's own rect; scale the border if the sizes differ
            float sx = r.width > 0 ? tex.width / r.width : 1f, sy = r.height > 0 ? tex.height / r.height : 1f;
            var b = like.border;
            var border = new Vector4(b.x * sx, b.y * sy, b.z * sx, b.w * sy);
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), pivot, like.pixelsPerUnit * sx, 0, SpriteMeshType.FullRect, border);
            s.name = "tyr_hud_" + name;
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Mine[name] = s;
            OurSprites.Add(s.Pointer);
            return s;
        }
    }
}
