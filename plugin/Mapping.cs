using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace DoW4Tyranids
{
    /// <summary>mapping.json: which Tyranid model replaces which donor puppet, and which clips play when.</summary>
    internal sealed class ModelSpec
    {
        public string Name;
        public string File;
        public float Height = 1.5f;   // metres, scales the model to this bind-pose height
        public float Yaw;             // degrees, extra turn so the model faces the puppet's forward
        public float Lift;            // metres above the donor's origin (flyers)
        public float MoveSpeed = 3f;  // puppet speed (m/s) at which the move clip plays at 1x
        public string[] Idle = Array.Empty<string>();
        public string[] Move = Array.Empty<string>();
        public string[] Melee = Array.Empty<string>();
        public string[] Fire = Array.Empty<string>();
        public string[] Die = Array.Empty<string>();
        public TyrModel Model;
        public bool Failed;
        public ModelSpec Stock;       // set on a local override: the packaged model it stands in for

        public ModelSpec Copy() => (ModelSpec)MemberwiseClone();
    }

    internal static class Mapping
    {
        public static readonly Dictionary<string, ModelSpec> Models = new Dictionary<string, ModelSpec>(StringComparer.OrdinalIgnoreCase);
        // donor identifier (exact) or prefix ending in '*' -> model name
        static readonly Dictionary<string, string> Exact = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static readonly List<(string prefix, string model)> Prefixes = new List<(string, string)>();
        public static string Dir;
        static readonly List<(string word, string model)> CardWords = new List<(string, string)>();

        public static void Load(string dir)
        {
            Dir = dir;
            var path = Path.Combine(dir, "mapping.json");
            using var doc = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var root = doc.RootElement;
            foreach (var m in root.GetProperty("models").EnumerateObject())
            {
                var s = new ModelSpec { Name = m.Name, File = m.Name + ".tyrm" };
                Read(s, m.Value);
                Models[s.Name] = s;
            }

            LoadOverrides(Path.Combine(dir, "models", OverrideDir));

            foreach (var u in root.GetProperty("units").EnumerateObject())
            {
                var model = u.Value.GetString();
                if (u.Name.EndsWith("*")) Prefixes.Add((u.Name.TrimEnd('*'), model));
                else Exact[u.Name] = model;
            }

            Prefixes.Sort((a, b) => b.prefix.Length.CompareTo(a.prefix.Length));
            if (root.TryGetProperty("cards", out var cards))
            {
                foreach (var c in cards.EnumerateObject()) CardWords.Add((c.Name.ToLowerInvariant(), c.Value.GetString()));
                CardWords.Sort((a, b) => b.word.Length.CompareTo(a.word.Length));
            }
        }

        /// <summary>Folder under models/ and cards/ for the player's own files; never part of a release.</summary>
        public const string OverrideDir = "override";

        /// <summary>Fields present in the JSON replace the spec's; the rest stay.</summary>
        static void Read(ModelSpec s, JsonElement v)
        {
            if (v.TryGetProperty("file", out var f)) s.File = f.GetString();
            if (v.TryGetProperty("height", out var h)) s.Height = h.GetSingle();
            if (v.TryGetProperty("yaw", out var y)) s.Yaw = y.GetSingle();
            if (v.TryGetProperty("lift", out var lf)) s.Lift = lf.GetSingle();
            if (v.TryGetProperty("moveSpeed", out var ms)) s.MoveSpeed = ms.GetSingle();
            Arr(v, "idle", ref s.Idle);
            Arr(v, "move", ref s.Move);
            Arr(v, "melee", ref s.Melee);
            Arr(v, "fire", ref s.Fire);
            Arr(v, "die", ref s.Die);
        }

        static void Arr(JsonElement v, string key, ref string[] into)
        {
            if (!v.TryGetProperty(key, out var a)) return;
            var l = new List<string>();
            foreach (var e in a.EnumerateArray()) l.Add(e.GetString());
            into = l.ToArray();
        }

        /// <summary>
        /// models/override/&lt;model&gt;.tyrm stands in for the packaged model of that name (a better model the player
        /// converted from a game they own). An optional &lt;model&gt;.json beside it holds the mapping.json fields
        /// that differ (height, yaw, lift, moveSpeed, clip lists); without it the override must carry the packaged
        /// model's clip names. A broken override falls back to the packaged model.
        /// </summary>
        static void LoadOverrides(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var path in Directory.GetFiles(dir, "*.tyrm"))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (!Models.TryGetValue(name, out var stock))
                {
                    Plugin.Note($"override {Path.GetFileName(path)}: no model named '{name}' in mapping.json, ignored");
                    continue;
                }

                var o = stock.Copy();
                o.File = OverrideDir + "/" + Path.GetFileName(path);
                o.Stock = stock;
                var json = Path.ChangeExtension(path, ".json");
                try
                {
                    if (File.Exists(json))
                    {
                        using var doc = JsonDocument.Parse(File.ReadAllText(json), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
                        Read(o, doc.RootElement);
                        o.File = OverrideDir + "/" + Path.GetFileName(path);
                    }
                }
                catch (Exception e)
                {
                    Plugin.Note($"override {name}: {Path.GetFileName(json)} unreadable ({e.Message}), packaged model kept");
                    continue;
                }

                Models[name] = o;
                Plugin.Note($"override {name}: {o.File}" + (File.Exists(json) ? " + " + Path.GetFileName(json) : ""));
            }
        }

        /// <summary>
        /// An override keeps only the clips it really has (a state left without any plays idle); one that would
        /// stand still (no idle or no move clip it names exists) is refused.
        /// </summary>
        static void CheckClips(ModelSpec spec, TyrModel model)
        {
            string[] Keep(string what, string[] names, bool needed)
            {
                var have = new List<string>();
                foreach (var n in names)
                    if (model.Clips.ContainsKey(n)) have.Add(n);
                if (needed && names.Length > 0 && have.Count == 0)
                    throw new InvalidDataException($"none of its {what} clips ({string.Join(", ", names)}) are in the file; it has: {string.Join(", ", model.Clips.Keys)}");
                if (have.Count < names.Length) Plugin.Note($"override {spec.Name}: {what} clips {have.Count} of {names.Length}");
                return have.ToArray();
            }

            spec.Idle = Keep("idle", spec.Idle, true);
            spec.Move = Keep("move", spec.Move, true);
            spec.Melee = Keep("melee", spec.Melee, false);
            spec.Fire = Keep("fire", spec.Fire, false);
            spec.Die = Keep("die", spec.Die, false);
        }

        /// <summary>Model name for an identifier by the units table (no loading).</summary>
        public static string NameFor(string identifier)
        {
            if (identifier == null) return null;
            if (Exact.TryGetValue(identifier, out var n)) return n;
            foreach (var (p, m) in Prefixes)
                if (identifier.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                    return m;
            return null;
        }

        /// <summary>Model whose donor name appears in a (lower-case) text such as an image key; longest match wins.</summary>
        public static string ModelForText(string lower)
        {
            foreach (var (w, m) in CardWords)
            {
                if (lower.Contains(w)) return m;
            }

            foreach (var (p, m) in Prefixes)
            {
                var core = p.StartsWith("ork_", StringComparison.Ordinal) ? p.Substring(4) : p;
                if (core.Length >= 4 && lower.Contains(core)) return m;
            }

            return null;
        }

        /// <summary>The spec for a donor identifier, with its model loaded; null when unmapped or broken.</summary>
        public static ModelSpec For(string identifier)
        {
            if (identifier == null) return null;
            if (Units.ModelAlias.TryGetValue(identifier, out var donorModel) || Units.ModelAlias.TryGetValue("md_" + identifier, out donorModel)) identifier = donorModel;
            if (identifier.StartsWith("md_", StringComparison.OrdinalIgnoreCase)) identifier = identifier.Substring(3);
            if (identifier.StartsWith("vehicle_", StringComparison.OrdinalIgnoreCase)) identifier = identifier.Substring(8);
            if (!Exact.TryGetValue(identifier, out var name))
            {
                name = null;
                foreach (var (p, m) in Prefixes)
                {
                    if (identifier.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                    {
                        name = m;
                        break;
                    }
                }
            }

            if (name == null || !Models.TryGetValue(name, out var spec) || spec.Failed) return null;
            while (spec.Model == null)
            {
                try
                {
                    var model = TyrModel.Load(Path.Combine(Dir, "models", spec.File));
                    if (spec.Stock != null) CheckClips(spec, model);
                    model.Build();
                    spec.Model = model;
                    Plugin.Note($"loaded model {spec.Name}{(spec.Stock != null ? " (override)" : "")}: {spec.Model.JointCount} joints, " +
                                $"{spec.Model.Pos.Length} verts, {spec.Model.Clips.Count} clips, height {spec.Model.Height:0.00}");
                }
                catch (Exception e)
                {
                    if (spec.Stock != null)
                    {
                        Plugin.Note($"override {spec.Name} failed ({e.Message}), packaged model used");
                        spec = spec.Stock;
                        Models[name] = spec;
                        continue;
                    }

                    spec.Failed = true;
                    Plugin.Note($"model {spec.Name} failed: {e}");
                    return null;
                }
            }

            return spec;
        }
    }
}
