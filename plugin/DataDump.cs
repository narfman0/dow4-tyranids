using System;
using System.Collections.Generic;
using System.IO;
using KingArt.BattleLib.Config;
using KingArt.Data;

namespace DoW4Tyranids
{
    /// <summary>Test: write every Ork unit / structure / construction option / upgrade / research with the ids inside (debug/orkdump.txt).</summary>
    internal static class DataDump
    {
        internal static bool On;
        static bool _done;
        internal static bool TraceOn = true;
        static StreamWriter _trace;

        static bool Interesting(string s) =>
            s.Length > 3 && s.Length < 120 && s.IndexOf(' ') < 0 && s.IndexOf('_') > 0;

        static void Dump(StreamWriter w, string kind, string id, Il2CppInterop.Runtime.InteropTypes.Il2CppObjectBase o)
        {
            w.WriteLine($"## {kind} {id} ({Graph.Runtime(o).GetType().Name})");
            var seen = new HashSet<string>();
            var v = new Graph.Visitor
            {
                Seen = (p, s) =>
                {
                    if (!Interesting(s)) return;
                    var line = $"  {p} = {s}";
                    if (seen.Add(line)) w.WriteLine(line);
                },
                MaxDepth = 10,
                Trace = TraceOn ? (t => { _trace.WriteLine(id + t); }) : null
            };
            try
            {
                Graph.Walk(o, v);
            }
            catch (Exception e)
            {
                w.WriteLine("  ! " + e.Message);
            }
        }

        public static void Run()
        {
            if (!On || _done) return;
            _done = true;
            var path = Path.Combine(Plugin.DebugDir, "orkdump.txt");
            try
            {
                using var w = new StreamWriter(path, false) { AutoFlush = true };
                if (TraceOn) _trace = new StreamWriter(Path.Combine(Plugin.DebugDir, "trace.txt"), false) { AutoFlush = true };
                int n = 0;
                foreach (var kv in UnitData.DataByName)
                {
                    var u = kv.Value;
                    if (u == null || u.SimulationData == null || u.SimulationData.Faction != Faction.Ork) continue;
                    Dump(w, "unit" + (u.SimulationData.IsHeroUnit ? " HERO" : ""), kv.Key, u);
                    n++;
                }

                foreach (var kv in StructureData.DataByName)
                {
                    var s = kv.Value;
                    if (s == null || s.SimulationData == null || s.SimulationData.Faction != Faction.Ork) continue;
                    Dump(w, "structure", kv.Key, s);
                    n++;
                }

                foreach (var kv in ConstructionOptionData.DataByName)
                {
                    var c = kv.Value;
                    if (c == null || c.SimulationData == null || c.SimulationData.Faction != Faction.Ork) continue;
                    Dump(w, "construction " + c.SimulationData.Provider, kv.Key, c);
                    n++;
                }

                foreach (var kv in UpgradeData.DataByName)
                {
                    var c = kv.Value;
                    if (c == null || c.SimulationData == null || c.SimulationData.Faction != Faction.Ork) continue;
                    Dump(w, "upgrade", kv.Key, c);
                    n++;
                }

                foreach (var kv in ResearchData.DataByName)
                {
                    var c = kv.Value;
                    if (c == null || kv.Key == null || kv.Key.IndexOf("ork", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    Dump(w, "research", kv.Key, c);
                    n++;
                }

                Plugin.Note($"ork dump: {n} entries -> {path}");
            }
            catch (Exception e)
            {
                Plugin.Note("ork dump failed: " + e);
            }
        }
    }
}
