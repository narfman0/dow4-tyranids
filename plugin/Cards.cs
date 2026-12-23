using System;
using System.Collections.Generic;
using System.IO;
using KingArt.Ui.Public.MVVM;
using UnityEngine;

namespace DoW4Tyranids
{
    /// <summary>
    /// Unit card pictures: while the local player plays Tyranids, Ork unit card images are replaced by Tyranid ones
    /// (cards/<model>.png, rendered offline by tools/render_portraits.py + make_cards.py). Keys "tyr_card_<model>" are
    /// always ours (used by the lobby's Tyranid commanders).
    /// </summary>
    internal static class Cards
    {
        static readonly Dictionary<string, Sprite> Sprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Missing = new HashSet<string>();
        static readonly HashSet<string> Logged = new HashSet<string>();
        static readonly Dictionary<string, string> KeyModel = new Dictionary<string, string>();
        static StreamWriter _keys;
        internal const string Prefix = "tyr_card_";
        internal static int Replaced;

        public static void Init()
        {
            if (Plugin.CensusOn) _keys = new StreamWriter(Path.Combine(Plugin.DebugDir, "imagekeys.tsv"), false) { AutoFlush = true };
        }

        static Sprite Get(string model)
        {
            if (Sprites.TryGetValue(model, out var s) && s != null) return s;
            if (Missing.Contains(model)) return null;
            var path = Path.Combine(Plugin.Dir, "cards", model + ".png");
            if (!File.Exists(path))
            {
                Missing.Add(model);
                return null;
            }

            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "tyr_card_" + model, hideFlags = HideFlags.DontUnloadUnusedAsset };
            ImageConversion.LoadImage(tex, File.ReadAllBytes(path), false);
            s = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            s.name = "tyr_card_" + model;
            s.hideFlags = HideFlags.DontUnloadUnusedAsset;
            Sprites[model] = s;
            return s;
        }

        /// <summary>Which model an image key shows, if any (Ork unit cards while the local player is Tyranid).</summary>
        static string ModelFor(string key)
        {
            if (key.StartsWith(Prefix, StringComparison.Ordinal)) return key.Substring(Prefix.Length);
            if (!Plugin.RenameActive) return null;
            if (KeyModel.TryGetValue(key, out var m)) return m;
            m = null;
            var k = key.ToLowerInvariant();
            if (k.Contains("ork") && !k.Contains("bdg_") && !k.Contains("building"))
            {
                m = Mapping.ModelForText(k);
            }

            KeyModel[key] = m;
            return m;
        }

        /// <summary>ImageBinding.OnPropertyChanged prefix.</summary>
        public static bool OnPropertyChanged(ImageBinding __instance, string __0)
        {
            var key = __0;
            if (string.IsNullOrEmpty(key)) return true;
            try
            {
                if (_keys != null && Logged.Count < 2000 && (key.IndexOf("ork", StringComparison.OrdinalIgnoreCase) >= 0 || key.IndexOf("tyr", StringComparison.OrdinalIgnoreCase) >= 0) && Logged.Add(key))
                    _keys.WriteLine(key);
                var model = ModelFor(key);
                if (model == null) return true;
                var sprite = Get(model);
                if (sprite == null) return true;
                __instance._value = key;
                __instance._imageDirty = false;
                __instance.AssignSprite(sprite);
                Replaced++;
                return false;
            }
            catch (Exception e)
            {
                Plugin.Note("card " + key + ": " + e.Message);
                return true;
            }
        }
    }
}
