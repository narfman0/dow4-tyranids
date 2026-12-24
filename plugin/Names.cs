using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DoW4Tyranids
{
    /// <summary>Unit/building names: names.json maps game text keys to Tyranid names while a Tyranid player is local.</summary>
    internal static class Names
    {
        static readonly Dictionary<string, string> Table = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Logged = new HashSet<string>();
        static StreamWriter _keys;
        internal static int Replaced;

        public static void Load(string dir)
        {
            var p = Path.Combine(dir, "names.json");
            if (File.Exists(p))
            {
                try
                {
                    using var doc = JsonDocument.Parse(File.ReadAllText(p), new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
                    foreach (var e in doc.RootElement.GetProperty("names").EnumerateObject()) Table[e.Name] = e.Value.GetString();
                }
                catch (Exception e)
                {
                    Plugin.Note("names.json unreadable: " + e.Message);
                }
            }

            Plugin.Note($"names: {Table.Count}");
            if (Plugin.CensusOn) _keys = new StreamWriter(Path.Combine(Plugin.DebugDir, "lockeys.tsv"), false) { AutoFlush = true };
        }

        /// <summary>Give a new key the same text as an existing one (Tyranid unit clones reuse the Ork unit's Tyranid name).</summary>
        internal static void Alias(string from, string to)
        {
            if (Table.TryGetValue(from, out var v) && !Table.ContainsKey(to)) Table[to] = v;
        }

        static readonly Dictionary<string, string> Fallback = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>LocalizeString prefix: a Tyranid twin's key without a Tyranid text asks for its Ork original's text.</summary>
        public static void LocalizeKey(ref string key)
        {
            if (key == null || key.IndexOf("_tyr_", StringComparison.Ordinal) < 0 || Table.ContainsKey(key)) return;
            try
            {
                if (!Fallback.TryGetValue(key, out var ork))
                {
                    ork = null;
                    foreach (var suffix in new[] { "_name", "_description", "_role", "_title", "_short" })
                    {
                        if (!key.EndsWith(suffix, StringComparison.Ordinal)) continue;
                        var b = key.Substring(0, key.Length - suffix.Length);
                        if (Hive.ToOrk.TryGetValue(b, out var ob)) ork = ob + suffix;
                        break;
                    }

                    ork ??= key.Replace("_tyr_", "_ork_");
                    Fallback[key] = ork;
                }

                key = ork;
            }
            catch
            {
            }
        }

        /// <summary>Faction-wide Ork texts (resource, stratagems, veterancy, HUD) that a Tyranid player reads about his own faction.</summary>
        static bool FactionText(string key)
        {
            var k = key.ToLowerInvariant();
            return k.Contains("waaagh") || k.Contains("strat_ork") || k.Contains("ork_stratagem") || k.Contains("vet_ork") || k.Contains("resource_ork") ||
                   k.Contains("abi_ork") || k.Contains("upg_ork") || k.Contains("res_ork") || k.Contains("buff_ork") || k == "faction_ork_name";
        }

        static readonly (string from, string to)[] Words =
        {
            ("Waaagh! Banners", "Synapse Spires"), ("Waaagh! Banner", "Synapse Spire"), ("Da Waaagh!", "the Hive Mind"), ("WAAAGH!", "BIOMASS"), ("WAAAGH", "BIOMASS"), ("Waaagh!", "Biomass"), ("Waaagh", "Biomass"),
            ("Banner Overcharge", "Synaptic Surge"), ("Overcharge", "Surge"), ("More Dakka", "Bio-acid Volley"),
            ("Rok Drop", "Mycetic Spore Drop"), ("from orbit", "from the hive ship"), ("Bomb Squigs", "Spore Mines"), ("Bomb Squig", "Spore Mine"),
            ("Squigs", "Rippers"), ("Squig", "Ripper"), ("Boyz", "Gaunts"), ("Mekboyz", "Biomorphs"), ("Mekboy", "Biomorph"), ("Warboss", "Hive Tyrant"),
            ("Orks", "Tyranids"), ("Ork", "Tyranid"), ("ladz", "brood"), ("Loot", "Devour"), ("loot", "devour"),
        };

        static string Reword(string s)
        {
            foreach (var (f, t) in Words) s = s.Replace(f, t);
            return s;
        }

        public static void Localize(string key, ref string __result)
        {
            if (key == null) return;
            try
            {
                if (_keys != null && Logged.Count < 3000 && (key.IndexOf("ork", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                                             (__result != null && __result.IndexOf("Ork", StringComparison.Ordinal) >= 0)) && Logged.Add(key))
                {
                    _keys.WriteLine(key + "\t" + (__result ?? "").Replace("\n", "\\n").Replace("\t", " "));
                }

                if (key == Faction7.NameKey)
                {
                    __result = "Tyranids";
                    return;
                }

                if (Table.Count > 0 && (key.IndexOf("_tyr_", StringComparison.Ordinal) >= 0 || Plugin.RenameActive) && Table.TryGetValue(key, out var v))
                {
                    __result = v;
                    Replaced++;
                }
                else if (Plugin.RenameActive && __result != null && FactionText(key))
                {
                    __result = Reword(__result);
                    Replaced++;
                }
            }
            catch
            {
            }
        }
    }
}
