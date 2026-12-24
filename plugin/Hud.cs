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
        static GameObject _root;
        static float _next, _t;
        internal static int Swapped, Scans;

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
                _root = GameObject.Find("InGameHud_ORK");

                if (_root == null) return;
                Plugin.Note("hud: Ork HUD found, swapping sprites");
            }

            Scans++;
            foreach (var im in _root.GetComponentsInChildren<Image>(true))
            {
                var sp = im.sprite;
                if (sp == null || OurSprites.Contains(sp.Pointer)) continue;
                var name = sp.name;
                if (name.EndsWith("(Clone)", StringComparison.Ordinal)) name = name.Substring(0, name.Length - 7);
                if (!(name.StartsWith("ORK_", StringComparison.Ordinal) || name.StartsWith("WAAAGH", StringComparison.Ordinal))) continue;
                var mine = Get(name, sp);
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
            if (!File.Exists(path))
            {
                Missing.Add(name);
                return null;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "tyr_hud_" + name, hideFlags = HideFlags.DontUnloadUnusedAsset };
            ImageConversion.LoadImage(tex, File.ReadAllBytes(path), false);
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
