using System;
using System.Collections.Generic;
using System.IO;
using KingArt.Ui.Public.MVVM;
using UnityEngine;
using UnityEngine.UI;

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
            var path = Path.Combine(Plugin.Dir, "cards", Mapping.OverrideDir, model + ".png");
            if (!File.Exists(path)) path = Path.Combine(Plugin.Dir, "cards", model + ".png");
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
            if (key == "CampaignSpriteAtlas$$Icon_Campaign_7") return "faction";
            if (!Plugin.RenameActive) return null;
            if (KeyModel.TryGetValue(key, out var m)) return m;
            m = null;
            if (key.Contains("Icon_strat_ork_attack_rokdrop")) m = "bld_tyranid_base";
            else if (key.Contains("Icon_strat_ork_attack_bombsquig")) m = "spore_mines";
            else if (key.Contains("Icon_strat_ork_buff_bannerovercharge")) m = "bld_capillarytower";
            else if (key.Contains("Icon_strat_ork_buff_moredakka")) m = "biovore";
            if (m != null)
            {
                KeyModel[key] = m;
                return m;
            }
            var k = key.ToLowerInvariant();
            if (k.Contains("ork") && !k.Contains("bdg_") && !k.Contains("building"))
            {
                m = Mapping.ModelForText(k);
            }

            KeyModel[key] = m;
            return m;
        }

        /// <summary>ImageBinding.TryLoadSynchronously prefix: our keys never reach the asset system.</summary>
        public static bool TryLoad(ImageBinding __instance, string __0, ref bool __result)
        {
            if (string.IsNullOrEmpty(__0)) return true;
            try
            {
                var model = ModelFor(__0);
                var sprite = model == null ? null : Get(model);
                if (sprite == null) return true;
                __instance._imageDirty = false;
                __instance.AssignSprite(sprite);
                __result = true;
                SyncLoads++;
                return false;
            }
            catch
            {
                return true;
            }
        }

        /// <summary>ImageBinding.AsyncLoadImage prefix: same for the asynchronous path.</summary>
        public static bool AsyncLoad(ImageBinding __instance, string __0, ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            if (string.IsNullOrEmpty(__0)) return true;
            try
            {
                var model = ModelFor(__0);
                var sprite = model == null ? null : Get(model);
                if (sprite == null) return true;
                __instance._imageDirty = false;
                __instance.AssignSprite(sprite);
                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                AsyncLoads++;
                return false;
            }
            catch
            {
                return true;
            }
        }

        internal static int SyncLoads, AsyncLoads, DropLoads;

        static void SetSprite(Image img, Sprite sprite)
        {
            if (img == null) return;
            img.sprite = sprite;
            img.enabled = true;
            var c = img.color;
            if (c.a < 0.99f) img.color = new Color(c.r, c.g, c.b, 1f);
        }

        /// <summary>DropdownImageBinding.AsyncLoadCaptionImage prefix: the closed dropdown's picture (lobby faction / commander).</summary>
        public static bool DropCaption(DropdownImageBinding __instance, string __0, ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            if (string.IsNullOrEmpty(__0)) return true;
            try
            {
                var model = ModelFor(__0);
                var sprite = model == null ? null : Get(model);
                if (sprite == null) return true;
                var dd = __instance.Dropdown;
                if (dd != null)
                {
                    SetSprite(dd.captionImage, sprite);
                    SetSprite(dd.OpenStateCaptionImage, sprite);
                    SetSprite(dd.DisabledStateCaptionImage, sprite);
                }

                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                DropLoads++;
                return false;
            }
            catch (Exception e)
            {
                Plugin.Note("dropdown caption " + __0 + ": " + e.Message);
                return true;
            }
        }

        /// <summary>DropdownImageBinding.AsyncLoadImage prefix: a dropdown entry's picture.</summary>
        public static bool DropItem(string __0, KingArt.Ui.Public.Components.SingleSelectDropdown.OptionData __1, ref Il2CppSystem.Threading.Tasks.Task __result)
        {
            if (string.IsNullOrEmpty(__0) || __1 == null) return true;
            try
            {
                var model = ModelFor(__0);
                var sprite = model == null ? null : Get(model);
                if (sprite == null) return true;
                __1.image = sprite;
                __result = Il2CppSystem.Threading.Tasks.Task.CompletedTask;
                DropLoads++;
                return false;
            }
            catch (Exception e)
            {
                Plugin.Note("dropdown item " + __0 + ": " + e.Message);
                return true;
            }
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
                if (Logged.Add("assigned:" + key))
                {
                    var img = __instance._image;
                    string state = img == null ? "no image" :
                        $"enabled {img.enabled}, active {img.gameObject.activeInHierarchy}, sprite {(img.sprite == null ? "-" : img.sprite.name)}, colour {img.color}, size {img.rectTransform.rect.width:0}x{img.rectTransform.rect.height:0}, go {img.gameObject.name}";
                    Plugin.Note($"card {key}: {state}");
                }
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
