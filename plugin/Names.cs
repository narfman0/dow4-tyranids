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

                if (Table.Count > 0 && (key.StartsWith("unit_tyr_", StringComparison.Ordinal) || Plugin.RenameActive) && Table.TryGetValue(key, out var v))
                {
                    __result = v;
                    Replaced++;
                }
            }
            catch
            {
            }
        }
    }
}
