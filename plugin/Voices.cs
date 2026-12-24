using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using HarmonyLib;
using KingArt.Audio;
using UnityEngine;

namespace DoW4Tyranids
{
    /// <summary>
    /// Tyranid voices: unit shouts of Tyranid slots play Ultimate Apocalypse / Tyranid Mod speech instead of Ork lines.
    /// The game keeps deciding when a unit shouts (cooldowns, interruptions, range, annoyance): ShoutDirector.GetNewShoutState
    /// tells us entity + shout id of each new shout state, and PlayEntityShout for a Tyranid entity plays our clip with
    /// AudioManager.PlayAudioClip through the shout collection's own audio-source prefab (game mixer, volume, 3D position).
    /// Clips: audio/speech/&lt;voice&gt;/&lt;event&gt;/*.ogg + audio/index.json (tools/make_audio.py), decoded per voice on first use
    /// with NVorbis on a worker thread (UnityWebRequestMultimedia OGG loading crashed the game natively under Proton).
    /// </summary>
    internal static class Voices
    {
        struct Pending
        {
            public int Entity;
            public string Shout;
            public UnityEngine.AddressableAssets.AssetReferenceGameObject Prefab;
        }

        static readonly Dictionary<int, Pending> States = new Dictionary<int, Pending>();
        static readonly Dictionary<string, Dictionary<string, List<string>>> Speech = new Dictionary<string, Dictionary<string, List<string>>>(StringComparer.Ordinal);
        static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        static readonly HashSet<string> Requested = new HashSet<string>(StringComparer.Ordinal);
        static readonly Queue<string> Queue = new Queue<string>();
        static readonly Dictionary<string, int> Last = new Dictionary<string, int>(StringComparer.Ordinal);
        static readonly Dictionary<string, string> VoiceById = new Dictionary<string, string>(StringComparer.Ordinal);
        static readonly HashSet<string> SeenShouts = new HashSet<string>(StringComparer.Ordinal);
        static readonly HashSet<string> SeenNotes = new HashSet<string>(StringComparer.Ordinal);
        static readonly System.Random Rng = new System.Random();
        static string _dir;
        internal static int Played, Silent, Failed, Loaded;
        internal static bool On = true;

        // overlay model / unit name -> UA voice folders (first that has the event wins, in order)
        static readonly Dictionary<string, string[]> VoiceOfModel = new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            ["termagant"] = new[] { "termagaunt", "spinegaunt" },
            ["hormagaunt"] = new[] { "hormagaunt" },
            ["genestealer"] = new[] { "genestealer", "genestealer_2" },
            ["broodlord"] = new[] { "broodlord", "broodlord_2" },
            ["tyranid_warrior"] = new[] { "warrior", "warrior_2" },
            ["zoanthrope"] = new[] { "zoanthrope", "zoanthrope_2" },
            ["lictor"] = new[] { "lictor", "lictor_2" },
            ["gargoyle_tm05"] = new[] { "gargoyles_2" },
            ["ripper_swarm"] = new[] { "rippers", "rippers_2" },
            ["spore_mines"] = new[] { "spore" },
            ["ravener"] = new[] { "ravener", "ravener_2" },
            ["biovore"] = new[] { "biovore" },
            ["carnifex"] = new[] { "carnifex", "carnifex_2" },
            ["hive_tyrant"] = new[] { "hivetyrant", "hivetyrant_2" },
            ["trygon"] = new[] { "trygon_2", "trygon" },
            ["swarmlord"] = new[] { "hivetyrant_2", "hivetyrant" },
            ["uberfex"] = new[] { "uberfex", "carnifex" },
            ["hierophant"] = new[] { "hierophant" },
        };

        public static void Load(string dir)
        {
            _dir = Path.Combine(dir, "audio");
            var p = Path.Combine(_dir, "index.json");
            if (!File.Exists(p))
            {
                Plugin.Note("voices: no audio/index.json");
                return;
            }

            using var doc = JsonDocument.Parse(File.ReadAllText(p));
            if (!doc.RootElement.TryGetProperty("speech", out var sp)) return;
            int n = 0;
            foreach (var u in sp.EnumerateObject())
            {
                var evs = new Dictionary<string, List<string>>(StringComparer.Ordinal);
                foreach (var e in u.Value.EnumerateObject())
                {
                    var l = new List<string>();
                    foreach (var f in e.Value.EnumerateArray()) l.Add(f.GetString());
                    evs[e.Name] = l;
                    n += l.Count;
                }

                Speech[u.Name] = evs;
            }

            Plugin.Note($"voices: {Speech.Count} voice sets, {n} lines");
        }

        public static void Install(Harmony h)
        {
            if (Speech.Count == 0 || !On) return;
            try
            {
                var d = typeof(ShoutDirector);
                h.Patch(AccessTools.Method(d, "GetNewShoutState"), postfix: new HarmonyMethod(typeof(Voices), nameof(NewState)));
                h.Patch(AccessTools.Method(d, "PlayEntityShout"), prefix: new HarmonyMethod(typeof(Voices), nameof(PlayPre)));
                h.Patch(AccessTools.Method(d, "RequestPlayNotification"), prefix: new HarmonyMethod(typeof(Voices), nameof(Notification)));
                h.Patch(AccessTools.Method(d, "PlayNotificationShout"), prefix: new HarmonyMethod(typeof(Voices), nameof(NotePlay)));
                Plugin.Note("voices: hooked ShoutDirector");
            }
            catch (Exception e)
            {
                Plugin.Note("voices: hook failed: " + e.Message);
            }
        }

        public static void Reset()
        {
            States.Clear();
            VoiceById.Clear();
        }

        public static void NewState(ShoutDatabase.Result __0, ShoutAudioStateId __result)
        {
            try
            {
                if (__0 == null || (int)__result < 0) return;
                States[(int)__result] = new Pending { Entity = __0.EntityId, Shout = __0.ShoutId, Prefab = __0.ShoutItem?.AudioCollection?.AudioSourcePrefab };
                if (States.Count > 512) States.Clear();
            }
            catch
            {
            }
        }

        /// <summary>PlayEntityShout prefix: Tyranid entities play our line (or stay silent while it loads) and skip the Ork collection.
        /// A state without an audio handle counts as stopped (ShoutDirector.IsShoutStateStopped), so the director cleans it up.</summary>
        public static bool PlayPre(ShoutDirector __instance, ShoutAudioStateId __0, Vector3 __1)
        {
            try
            {
                if (!States.TryGetValue((int)__0, out var st)) return true;
                States.Remove((int)__0);
                var es = KingArt.Entities.PuppetFactory.Instance.EntityService;
                int slot = (int)es.GetBattleSlotId(st.Entity);
                if (!Plugin.IsTyranidSlot(slot)) return true;
                var id = es.GetEntityIdentifier(st.Entity);
                var voices = VoicesFor(id);
                if (SeenShouts.Add(st.Shout ?? "?") && SeenShouts.Count < 80)
                    Plugin.Note($"voices: shout '{st.Shout}' from {id} -> {(voices == null ? "-" : voices[0])}/{EventFor(st.Shout)[0]}");
                var clip = voices == null ? null : Pick(voices, st.Shout);
                if (clip != null && st.Prefab != null)
                {
                    __instance._audioManager.PlayAudioClip(clip, st.Prefab, new Il2CppSystem.Nullable<Vector3>(__1), "tyr_voice", 0f);
                    Played++;
                }
                else Silent++;
                return false;
            }
            catch (Exception e)
            {
                if (Failed++ < 5) Plugin.Note("voices: " + e.Message);
                return true;
            }
        }

        static readonly string[] HiveMind = { "hivetyrant_2", "hivetyrant" };

        /// <summary>Advisor notifications (Ork narrator) for a Tyranid local player: a Hive Tyrant line instead.</summary>
        public static bool NotePlay(ShoutDirector __instance, ShoutAudioStateId __0)
        {
            try
            {
                if (!States.TryGetValue((int)__0, out var st)) return true;
                States.Remove((int)__0);
                if (!Plugin.RenameActive) return true;
                var sid = (st.Shout ?? "").ToLowerInvariant();
                string[] ev = sid.Contains("attack") ? new[] { "under_fire", "damage", "attack" }
                    : sid.Contains("stratagem") || sid.Contains("waaagh") || sid.Contains("ability") ? new[] { "ability", "attack" }
                    : sid.Contains("complete") || sid.Contains("research") || sid.Contains("upgrade") || sid.Contains("ready") ? new[] { "unit_complete", "selection" }
                    : sid.Contains("lost") || sid.Contains("destroy") || sid.Contains("dead") ? new[] { "die", "damage" }
                    : new[] { "selection" };
                AudioClip clip = null;
                foreach (var e in ev)
                {
                    foreach (var v in HiveMind)
                    {
                        if (!Speech.TryGetValue(v, out var evs) || !evs.TryGetValue(e, out var files) || files.Count == 0) continue;
                        Request(v);
                        Clips.TryGetValue(files[Rng.Next(Math.Min(files.Count, 6))], out clip);
                        if (clip != null) break;
                    }

                    if (clip != null) break;
                }

                if (clip != null && st.Prefab != null)
                {
                    __instance._audioManager.PlayAudioClip(clip, st.Prefab, new Il2CppSystem.Nullable<Vector3>(), "tyr_hivemind", 0f);
                    Played++;
                }
                else Silent++;
                return false;
            }
            catch (Exception e)
            {
                if (Failed++ < 5) Plugin.Note("voices note: " + e.Message);
                return true;
            }
        }

        public static void Notification(ShoutDatabase.Result __0)
        {
            try
            {
                if (__0 != null && Plugin.RenameActive && SeenNotes.Add(__0.ShoutId ?? "?") && SeenNotes.Count < 60)
                    Plugin.Note($"voices: notification '{__0.ShoutId}'");
            }
            catch
            {
            }
        }

        static string[] VoicesFor(string id)
        {
            if (id == null) return null;
            if (id.StartsWith("bdg_", StringComparison.Ordinal)) return Speech.ContainsKey("buildings") ? Buildings : null;
            if (!VoiceById.TryGetValue(id, out var key))
            {
                key = ModelKey(id);
                VoiceById[id] = key;
            }

            return key != null && VoiceOfModel.TryGetValue(key, out var v) ? v : null;
        }

        static string ModelKey(string id)
        {
            var low = id.ToLowerInvariant();
            if (low.Contains("swarmlord")) return "swarmlord";
            ModelSpec spec = null;
            try
            {
                spec = Mapping.For(id);
                if (spec == null)
                {
                    var bare = low.StartsWith("unit_") ? low.Substring(5) : low;
                    spec = Mapping.For("md_" + bare);
                    if (spec == null && Hive.ToOrk.TryGetValue(id, out var ork)) spec = Mapping.For(ork) ?? Mapping.For("md_" + ork.Replace("unit_", ""));
                }
            }
            catch
            {
            }

            if (spec != null) return spec.Name;
            foreach (var k in VoiceOfModel.Keys)
                if (low.Contains(k.Replace("_tm05", "").Replace("tyranid_", "")))
                    return k;
            if (low.Contains("hivetyrant")) return "hive_tyrant";
            if (low.Contains("neurothrope")) return "zoanthrope";
            if (low.Contains("rippers")) return "ripper_swarm";
            if (low.Contains("bombsquig") || low.Contains("spore")) return "spore_mines";
            return low.Contains("vehicle") ? "carnifex" : "termagant";
        }

        /// <summary>DoW4 shout id -> UA speech event folder (in order of preference).</summary>
        static string[] EventFor(string shout)
        {
            var s = (shout ?? "").ToLowerInvariant();
            if (s.Contains("select")) return new[] { "selection" };
            if (s.Contains("attacked") || s.Contains("under_attack") || s.Contains("underattack")) return new[] { "under_fire", "damage", "attack" };
            if (s.Contains("retreat")) return new[] { "morale", "move" };
            if (s.Contains("charge") || s.Contains("jump") || s.Contains("leap")) return new[] { "charge", "jump", "attack" };
            if (s.Contains("melee") || s.Contains("combat")) return new[] { "combat", "attack" };
            if (s.Contains("attack") || s.Contains("target") || s.Contains("fire") || s.Contains("engage")) return new[] { "attack" };
            if (s.Contains("move") || s.Contains("order") || s.Contains("go")) return new[] { "move" };
            if (s.Contains("death") || s.Contains("die") || s.Contains("dead") || s.Contains("kill")) return new[] { "die" };
            if (s.Contains("damage") || s.Contains("hit") || s.Contains("hurt") || s.Contains("underfire") || s.Contains("under_fire")) return new[] { "under_fire", "damage" };
            if (s.Contains("capture") || s.Contains("conquer")) return new[] { "strategic_point_capture", "capture" };
            if (s.Contains("reinforce") || s.Contains("join")) return new[] { "join", "unit_complete" };
            if (s.Contains("complete") || s.Contains("spawn") || s.Contains("produced") || s.Contains("ready") || s.Contains("recruit")) return new[] { "unit_complete" };
            if (s.Contains("build") || s.Contains("construct")) return new[] { "buildstructure", "unit_complete" };
            if (s.Contains("ability") || s.Contains("cry") || s.Contains("waaagh") || s.Contains("unleash") || s.Contains("abi")) return new[] { "ability", "attack" };
            if (s.Contains("morale") || s.Contains("flee") || s.Contains("broken")) return new[] { "morale" };
            if (s.Contains("idle") || s.Contains("spot") || s.Contains("enemy")) return new[] { "attack" };
            return new[] { "selection" };
        }

        static readonly string[] Buildings = { "buildings" };
        static readonly string[] AnyBuildingEvent = { "hq", "troophive", "warriorhive", "capillarytower", "reclamationpool", "relichive", "heavyhive", "elitehive" };

        static AudioClip Pick(string[] voices, string shout)
        {
            if (voices == Buildings) return PickFrom("buildings", AnyBuildingEvent);
            foreach (var ev in EventFor(shout))
            foreach (var v in voices)
            {
                if (!Speech.TryGetValue(v, out var evs) || !evs.TryGetValue(ev, out var files) || files.Count == 0) continue;
                Request(v);
                var key = v + "/" + ev;
                int i = Rng.Next(Math.Min(files.Count, 6));
                if (files.Count > 1 && Last.TryGetValue(key, out var l) && l == i) i = (i + 1) % Math.Min(files.Count, 6);
                Last[key] = i;
                return Clips.TryGetValue(files[i], out var c) ? c : null;
            }

            return null;
        }

        static AudioClip PickFrom(string voice, string[] events)
        {
            if (!Speech.TryGetValue(voice, out var evs)) return null;
            Request(voice);
            var ev = events[Rng.Next(events.Length)];
            if (!evs.TryGetValue(ev, out var files) || files.Count == 0) return null;
            var f = files[Rng.Next(files.Count)];
            return Clips.TryGetValue(f, out var c) ? c : null;
        }

        /// <summary>Queue a voice's lines (at most 6 per event: memory, the clips are decompressed PCM).</summary>
        static void Request(string voice)
        {
            if (!Requested.Add(voice)) return;
            foreach (var l in Speech[voice].Values)
                for (int i = 0; i < l.Count && i < 6; i++)
                    Queue.Enqueue(l[i]);
        }

        /// <summary>Preload the voice of a model as soon as it appears (Overlay calls this).</summary>
        internal static void Warm(string modelName)
        {
            if (modelName != null && VoiceOfModel.TryGetValue(modelName, out var v))
                foreach (var x in v)
                    if (Speech.ContainsKey(x))
                        Request(x);
        }

        // decoding runs on a worker thread (pure managed NVorbis, no Il2Cpp calls); clips are made on the main thread
        static readonly System.Collections.Concurrent.ConcurrentQueue<(string rel, float[] pcm, int rate, int ch, string err)> Decoded =
            new System.Collections.Concurrent.ConcurrentQueue<(string, float[], int, int, string)>();
        static int _working;

        static void Decode(string rel)
        {
            try
            {
                using var vr = new NVorbis.VorbisReader(Path.Combine(_dir, rel));
                int ch = vr.Channels, rate = vr.SampleRate;
                var all = new List<float>((int)Math.Min(vr.TotalSamples * ch, 4_000_000));
                var buf = new float[4096 * ch];
                int n;
                while ((n = vr.ReadSamples(buf, 0, buf.Length)) > 0)
                    for (int i = 0; i < n; i++) all.Add(buf[i]);
                Decoded.Enqueue((rel, all.ToArray(), rate, ch, null));
            }
            catch (Exception e)
            {
                Decoded.Enqueue((rel, null, 0, 0, e.Message));
            }
        }

        public static void Tick()
        {
            if (!Requested.Contains("hivetyrant_2") && Speech.ContainsKey("hivetyrant_2") && Plugin.RenameActive)
            {
                Request("hivetyrant_2");
                Request("hivetyrant");
            }

            int made = 0;
            while (made < 4 && Decoded.TryDequeue(out var d))
            {
                System.Threading.Interlocked.Decrement(ref _working);
                if (d.pcm == null || d.pcm.Length == 0)
                {
                    if (Failed++ < 5) Plugin.Note($"voices: {d.rel}: {d.err ?? "empty"}");
                    continue;
                }

                try
                {
                    var clip = AudioClip.Create("tyr_" + d.rel, d.pcm.Length / d.ch, d.ch, d.rate, false);
                    clip.SetData(d.pcm, 0);
                    clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
                    Clips[d.rel] = clip;
                    Loaded++;
                    made++;
                }
                catch (Exception e)
                {
                    if (Failed++ < 5) Plugin.Note($"voices: clip {d.rel}: {e.Message}");
                }
            }

            while (_working < 4 && Queue.Count > 0)
            {
                var rel = Queue.Dequeue();
                if (Clips.ContainsKey(rel)) continue;
                System.Threading.Interlocked.Increment(ref _working);
                System.Threading.ThreadPool.QueueUserWorkItem(_ => Decode(rel));
            }
        }

        internal static string Status() => $"voices {Played} played/{Silent} silent/{Loaded} clips";
    }
}
