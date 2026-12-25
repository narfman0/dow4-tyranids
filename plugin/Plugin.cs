using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace DoW4Tyranids
{
    /// <summary>
    /// Tyranids for Dawn of War IV (private prototype).
    ///
    /// A Tyranid player runs on the Ork rules (HQ, buildings, research, AI); this plugin draws Tyranid models over that
    /// player's units (overlay on the hidden donor puppet, own skeleton and clips) and renames them.
    /// Models and clips live in BepInEx/plugins/DoW4Tyranids/models/*.tyrm, the donor->model table in mapping.json.
    /// </summary>
    [BepInPlugin("narfman0.dow4.tyranids", "DoW4 Tyranids", "0.1.0")]
    public sealed class Plugin : BasePlugin
    {
        internal static ManualLogSource Log;
        internal static string Dir, DebugDir;
        internal static bool CensusOn;
        internal static float PhotoEvery, PhotoFirst;
        internal static bool PhotoMainCam;
        internal static int PhotoMax;
        static readonly HashSet<int> ConfigSlots = new HashSet<int>();
        static StreamWriter _log;

        public override void Load()
        {
            Log = base.Log;
            Dir = Path.GetDirectoryName(typeof(Plugin).Assembly.Location);
            DebugDir = Path.Combine(Dir, "debug");
            Directory.CreateDirectory(DebugDir);
            _log = new StreamWriter(Path.Combine(DebugDir, "tyranids.log"), false) { AutoFlush = true };
            var enabled = Config.Bind("General", "Enabled", true, "Draw Tyranids for Tyranid players.").Value;
            var slots = Config.Bind("Test", "TyranidSlots", "", "Comma-separated battle slots that play Tyranids when they are Orks (testing; players pick a Tyranid commander in the lobby).").Value;
            var lobbySlots = Config.Bind("Test", "LobbyTyranidSlots", "", "Test: in the lobby, pick the Hive Tyrant for these slots automatically.").Value;
            foreach (var s in lobbySlots.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(s, out var n)) Lobby.ForceInLobby.Add(n);
            }
            Hive.SurgeVfx = Config.Bind("Faction", "SurgeVfx", "vfx_statuseffect_electromancer", "Screen effect of the Tyranid buff stratagem (the Ork one is the green Waaagh! fire); empty = none.").Value;
            Hive.Trace = Config.Bind("Test", "HiveTrace", false, "Test: log every twin copy (native crash hunting).").Value;
            Tint.On = !Config.Bind("Test", "NoTint", false, "Test: no hive colours on effects.").Value;
            Voices.On = !Config.Bind("Test", "NoVoices", false, "Test: Ork voices.").Value;
            Biomass.On = !Config.Bind("Test", "NoBiomass", false, "Test: Ork Waaagh income.").Value;
            Hive.NoAbilities = Config.Bind("Test", "HiveNoAbilities", false, "Test: no ability twins.").Value;
            Ai.Phases = Config.Bind("Test", "AiPhases", true, "A Tyranid slot's skirmish AI gets its own copy of the Ork build order (phase data, army compositions, build spots) with the Tyranid ids, so it compares like with like. false = the AI plans in Ork ids and the plugin translates at the hooks, books filed under both (for comparison runs).").Value;
            Ai.BooksAlways = Config.Bind("Test", "AiBooks", false, "Test: a Tyranid slot's AI books (owned units and structures by id) are filed under the Ork ids too, whatever AiPhases says. With AiPhases=false they always are.").Value;
            Whitelists.On = Config.Bind("Test", "Whitelists", true, "A Tyranid slot's construction, production, research and upgrade whitelists (the scenario's, stock ids only) get entries for the Tyranid twins. false = left alone: where a scenario lists upgrades, Tyranid slots then have none (for comparison runs).").Value;
            Probe.On = Config.Bind("Test", "Probe", false, "Test: investigation dumps (debug/probe_*.txt) and fire every stratagem of the spawn slot.").Value;
            DataDump.On = Config.Bind("Test", "DumpOrk", false, "Test: write Ork data with the ids inside to debug/orkdump.txt.").Value;
            CensusOn = Config.Bind("Test", "Census", false, "Log every puppet type seen (debug/tyranids.log).").Value;
            PhotoEvery = Config.Bind("Test", "PhotoEvery", 0f, "Seconds between close-up pictures of Tyranid units (debug/photo_*.png); 0 = off.").Value;
            PhotoFirst = Config.Bind("Test", "PhotoFirst", 40f, "Seconds into a battle before the first picture.").Value;
            PhotoMax = Config.Bind("Test", "PhotoMax", 12, "Pictures per launch.").Value;
            foreach (var s in slots.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(s, out var n)) ConfigSlots.Add(n);
            }

            SpawnTest.Units = Config.Bind("Test", "SpawnUnits", "", "Test: unit ids to spawn (comma-separated).").Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            SpawnTest.Structures = Config.Bind("Test", "SpawnStructures", "", "Test: structure ids to spawn finished (comma-separated), 5 per row.").Value
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var spp = Config.Bind("Test", "StructPos", "0;0", "Test: x;y of the first test structure.").Value.Split(';');
            if (spp.Length == 2)
            {
                float.TryParse(spp[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out SpawnTest.StructX);
                float.TryParse(spp[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out SpawnTest.StructY);
            }

            foreach (var xy in Config.Bind("Test", "StructPositions", "", "Test: x;y|x;y... positions for the test structures (overrides StructPos grid).").Value
                         .Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                var a = xy.Split(';');
                if (a.Length == 2 && float.TryParse(a[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var px) &&
                    float.TryParse(a[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var py))
                    SpawnTest.StructPositions.Add((px, py));
            }

            SpawnTest.Slot = Config.Bind("Test", "SpawnSlot", 1, "Test: slot that gets them.").Value;
            SpawnTest.Enemies = Config.Bind("Test", "EnemyUnits", "", "Test: enemy unit ids to spawn next to the test units (comma-separated).").Value
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            SpawnTest.EnemySlot = Config.Bind("Test", "EnemySlot", 4, "Test: slot of the enemy test units.").Value;
            SpawnTest.EnemyAt = Config.Bind("Test", "EnemyAt", 20f, "Test: seconds into the battle for the enemy units.").Value;
            var ep = Config.Bind("Test", "EnemyPos", "0;0", "Test: x;y of the enemy test units.").Value.Split(';');
            if (ep.Length == 2 && float.TryParse(ep[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ex) &&
                float.TryParse(ep[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ey))
            {
                SpawnTest.EnemyX = ex;
                SpawnTest.EnemyY = ey;
            }
            foreach (var pp in Config.Bind("Test", "UnitPositions", "", "Test: x;y|x;y... per spawned unit (else a grid at SpawnPos).").Value
                         .Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                var xy = pp.Split(';');
                if (xy.Length == 2 && float.TryParse(xy[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ux) &&
                    float.TryParse(xy[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var uy))
                    SpawnTest.UnitPositions.Add((ux, uy));
            }

            PhotoMainCam = Config.Bind("Test", "PhotoMainCam", false, "Test: gallery photos through the game's camera (decals right, but motion blur).").Value;
            Overlay.Gallery = Config.Bind("Test", "PhotoGallery", false, "Test: photos for a gallery: one per model, 1920x1080, squads framed whole, idle preferred.").Value;
            SpawnTest.At = Config.Bind("Test", "SpawnAt", 30f, "Test: seconds into the battle.").Value;
            var sp = Config.Bind("Test", "SpawnPos", "0;0", "Test: x;y map position.").Value.Split(';');
            if (sp.Length == 2)
            {
                float.TryParse(sp[0], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out SpawnTest.X);
                float.TryParse(sp[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out SpawnTest.Y);
            }

            Note($"DoW4 Tyranids {typeof(Plugin).Assembly.GetName().Version?.ToString(3)}, enabled {enabled}, test slots [{string.Join(",", ConfigSlots)}]");
            if (!enabled) return;
            try
            {
                Mapping.Load(Dir);
                Note($"mapping: {Mapping.Models.Count} models");
            }
            catch (Exception e)
            {
                Note("mapping.json unreadable, plugin off: " + e.Message);
                return;
            }

            var h = new Harmony("narfman0.dow4.tyranids");
            // Per-frame tick: the application update (VehicleSystem.Interpolate postfixes never fired here).
            var upd = Type.GetType("KingArt.GameCore.Internal.ApplicationUpdater.ApplicationUpdateBehaviour, KingArt.GameCore.Internal", false);
            if (upd != null) Hook(h, upd, "Update", postfix: nameof(Hooks.Update));
            else Note("no ApplicationUpdateBehaviour: no tick");
            Hook(h, typeof(KingArt.Dow.Pool.ModelInstance), "OnRetrieveInstance", postfix: nameof(Overlay.ModelReady), cls: typeof(Overlay));
            HookRefreshId(h);
            Hook(h, typeof(KingArt.Localization.Internal.Text.LocalizationTextManager), "LocalizeString", prefix: nameof(Names.LocalizeKey), postfix: nameof(Names.Localize), cls: typeof(Names));
            Names.Load(Dir);
            Voices.Load(Dir);
            Units.Load(Dir);
            Units.Install(h);
            Hive.Install(h);
            Ai.Install(h);
            Biomass.Install(h);
            Voices.Install(h);
            Tint.Install(h);
            if (!Config.Bind("Test", "NoLobbyFaction", false, "Test: no Tyranids entry in the lobby faction list.").Value) Faction7.Install(h);
            Cards.Init();
            Hook(h, typeof(KingArt.Ui.Public.MVVM.ImageBinding), "OnPropertyChanged", prefix: nameof(Cards.OnPropertyChanged), cls: typeof(Cards));
            Hook(h, typeof(KingArt.Ui.Public.MVVM.ImageBinding), "TryLoadSynchronously", prefix: nameof(Cards.TryLoad), cls: typeof(Cards));
            Hook(h, typeof(KingArt.Ui.Public.MVVM.ImageBinding), "AsyncLoadImage", prefix: nameof(Cards.AsyncLoad), cls: typeof(Cards));
            Hook(h, typeof(KingArt.Ui.Public.MVVM.DropdownImageBinding), "AsyncLoadCaptionImage", prefix: nameof(Cards.DropCaption), cls: typeof(Cards));
            Hook(h, typeof(KingArt.Ui.Public.MVVM.DropdownImageBinding), "AsyncLoadImage", prefix: nameof(Cards.DropItem), cls: typeof(Cards));
            Hook(h, typeof(KingArt.GameLib.Game), "SetupBattle", prefix: nameof(Lobby.SetupBattle), cls: typeof(Lobby));
            Hook(h, typeof(KingArt.GameLib.Game), "UnloadBattle", prefix: nameof(Lobby.UnloadBattle), cls: typeof(Lobby));
            Hook(h, typeof(Assets.Code.UI.com.kingart.dow.ui.Party.PlayerSlotViewModel), "RefreshFactionHeroes", postfix: nameof(Lobby.RefreshFactionHeroes), cls: typeof(Lobby));
            Hook(h, typeof(Assets.Code.UI.com.kingart.dow.ui.Party.PlayerSlotViewModel), "OnFactionHeroChanged", prefix: nameof(Lobby.OnFactionHeroChanged), cls: typeof(Lobby));
        }

        static void Hook(Harmony h, Type t, string method, string prefix = null, string postfix = null, Type cls = null)
        {
            try
            {
                var m = AccessTools.Method(t, method);
                cls ??= postfix == nameof(Names.Localize) ? typeof(Names) : typeof(Hooks);
                h.Patch(m, prefix: prefix == null ? null : new HarmonyMethod(cls, prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(cls, postfix));
                Note("hooked " + t.Name + "." + method);
            }
            catch (Exception e)
            {
                Note("could not hook " + t.Name + "." + method + ": " + e.Message);
            }
        }

        static void HookRefreshId(Harmony h)
        {
            try
            {
                var m = AccessTools.Method(typeof(KingArt.Dow.Pool.ModelInstance), "RefreshID",
                    new[] { typeof(int), typeof(KingArt.BattleLib.Factions.FactionSchemeID), typeof(string) });
                h.Patch(m, postfix: new HarmonyMethod(typeof(Overlay), nameof(Overlay.ModelReady)));
                Note("hooked ModelInstance.RefreshID");
            }
            catch (Exception e)
            {
                Note("could not hook ModelInstance.RefreshID: " + e.Message);
            }
        }

        internal static bool IsConfigSlot(int slot) => ConfigSlots.Contains(slot);
        internal static bool AnyConfigSlot => ConfigSlots.Count > 0;
        internal static bool AnyTyranids => Lobby.CurrentGame != null && (Lobby.BattleSlotCount > 0 || ConfigSlots.Count > 0);
        internal static bool IsTyranidSlot(int slot) => Lobby.IsBattleSlot(slot) || ConfigSlots.Contains(slot);

        /// <summary>Ork texts read as Tyranid ones while the local player plays Tyranids.</summary>
        internal static bool RenameActive
        {
            get
            {
                if (Lobby.CurrentGame == null) return false;
                int l = Lobby.LocalSlot;
                return l >= 0 && IsTyranidSlot(l);
            }
        }

        internal static void Note(string line)
        {
            try
            {
                _log?.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff ") + line);
            }
            catch
            {
            }
        }
    }

    internal static class Hooks
    {
        static int _errors, _ticks, _played, _lastTicks;
        static double _ms;
        static float _nextStatus;

        /// <summary>Per-frame tick (application update).</summary>
        public static void Update()
        {
            if (Lobby.CurrentGame == null || (Lobby.BattleSlotCount == 0 && !Plugin.AnyConfigSlot)) return;
            try
            {
                var t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                Overlay.Tick(UnityEngine.Time.deltaTime);
                SpawnTest.Tick(UnityEngine.Time.deltaTime);
                Probe.Tick(UnityEngine.Time.deltaTime);
                Hud.Tick(UnityEngine.Time.deltaTime);
                Voices.Tick();
                Ai.Drain();
                Tint.DecalTick(UnityEngine.Time.time);
                Tint.CheckAttached(UnityEngine.Time.time);
                _ms += (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                _ticks++;
                if (UnityEngine.Time.realtimeSinceStartup > _nextStatus)
                {
                    _nextStatus = UnityEngine.Time.realtimeSinceStartup + 20f;
                    Plugin.Note($"status: ticks {_ticks}, overlays {Overlay.Count}, dying {Overlay.GhostCount}, {(_ticks > _lastTicks ? _ms / (_ticks - _lastTicks) : 0):0.00} ms/frame ({Overlay.ProfReport(_ticks - _lastTicks)}), faction7 listed {Faction7.Listed} asked {Faction7.Asked}, hive {Hive.Units_}u/{Hive.Structures}s spawns {Hive.SpawnsTranslated} args {Hive.ArgsTranslated}, ai {Units.AiMapped}/{Units.BbMapped} books {Units.Booked} phases {Ai.PhasesSwapped} plots {Ai.PlotsMapped} whitelist {Whitelists.Added} tags {Units.TagMapped}, model hooks {Overlay.Hooked}, links {Overlay.LinkedCount}, scan finds {Overlay.ScanFound}, local slot {Lobby.LocalSlot} renaming {Plugin.RenameActive}, names {Names.Replaced}, hud {Hud.Swapped}/{Hud.Scans}/{Hud.Recolored}r/{Hud.Tinted}t, {Biomass.Status()}, {Voices.Status()}, {Tint.Status()}, cards {Cards.Replaced}/{Cards.SyncLoads}/{Cards.AsyncLoads}");
                    _ms = 0;
                    _lastTicks = _ticks;
                }
            }
            catch (Exception e)
            {
                if (_errors++ < 20) Plugin.Note("tick failed: " + e);
            }
        }

        /// <summary>VisualPuppetController.Play postfix: a unit model was (re)activated.</summary>
        public static void Played(Assets.Code.Gameplay.Puppet.VisualPuppetController __instance)
        {
            _played++;
            if (Lobby.CurrentGame == null || (Lobby.BattleSlotCount == 0 && !Plugin.AnyConfigSlot)) return;
            Overlay.Consider(__instance);
        }
    }
}
