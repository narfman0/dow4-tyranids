using System;
using System.Collections.Generic;
using System.IO;
using Assets.Code.Gameplay.Vehicles;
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
    [BepInPlugin("local.dow4.tyranids", "DoW4 Tyranids", "0.0.1")]
    public sealed class Plugin : BasePlugin
    {
        internal static ManualLogSource Log;
        internal static string Dir, DebugDir;
        internal static bool CensusOn;
        internal static float PhotoEvery, PhotoFirst;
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
            CensusOn = Config.Bind("Test", "Census", true, "Log every puppet type seen (debug/tyranids.log).").Value;
            PhotoEvery = Config.Bind("Test", "PhotoEvery", 0f, "Seconds between close-up pictures of Tyranid units (debug/photo_*.png); 0 = off.").Value;
            PhotoFirst = Config.Bind("Test", "PhotoFirst", 40f, "Seconds into a battle before the first picture.").Value;
            PhotoMax = Config.Bind("Test", "PhotoMax", 12, "Pictures per launch.").Value;
            foreach (var s in slots.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (int.TryParse(s, out var n)) ConfigSlots.Add(n);
            }

            Note($"DoW4 Tyranids 0.0.1, enabled {enabled}, test slots [{string.Join(",", ConfigSlots)}]");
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

            var h = new Harmony("local.dow4.tyranids");
            // Per-frame tick: the application update (VehicleSystem.Interpolate postfixes never fired here).
            var upd = Type.GetType("KingArt.GameCore.Internal.ApplicationUpdater.ApplicationUpdateBehaviour, KingArt.GameCore.Internal", false);
            if (upd != null) Hook(h, upd, "Update", postfix: nameof(Hooks.Update));
            else Note("no ApplicationUpdateBehaviour: no tick");
            Hook(h, typeof(VehicleSystem), "Interpolate", postfix: nameof(Hooks.Interpolate));
            Hook(h, typeof(VehicleSystem), "CreateVisualPuppet", postfix: nameof(Hooks.Created));
            Hook(h, typeof(VehicleVisualPuppet), "Reset", prefix: nameof(Hooks.PuppetReset));
            Hook(h, typeof(KingArt.Localization.Internal.Text.LocalizationTextManager), "LocalizeString", postfix: nameof(Names.Localize));
            Names.Load(Dir);
            Hook(h, typeof(KingArt.GameLib.Game), "SetupBattle", prefix: nameof(Lobby.SetupBattle), cls: typeof(Lobby));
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

        internal static bool IsConfigSlot(int slot) => ConfigSlots.Contains(slot);
        internal static bool IsTyranidSlot(int slot) => Lobby.IsBattleSlot(slot) || ConfigSlots.Contains(slot);

        /// <summary>Ork texts read as Tyranid ones while the local player plays Tyranids.</summary>
        internal static bool RenameActive
        {
            get
            {
                int l = Lobby.LocalSlot;
                return l >= 0 ? IsTyranidSlot(l) : false;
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
        static int _errors, _interp, _created, _ticks;
        static float _nextStatus;
        internal static VehicleSystem Captured;

        public static void Interpolate(VehicleSystem __instance)
        {
            if (_interp++ == 0) Plugin.Note("VehicleSystem.Interpolate is called");
            Captured = __instance;
        }

        public static void Created(VehicleSystem __instance, VehicleVisualPuppet __result)
        {
            Captured = __instance;
            if (_created++ < 3 && __result != null) Plugin.Note("CreateVisualPuppet: " + __result.Identifier);
        }

        public static void Update()
        {
            VehicleSystem vs = Captured, bvs = null;
            try
            {
                var iv = KingArt.BattleLib.Battle.VehicleSystem;
                if (iv != null) bvs = iv.TryCast<VehicleSystem>();
            }
            catch
            {
            }

            if (vs == null) vs = bvs;
            if (vs == null)
            {
                return;
            }

            try
            {
                float dt = UnityEngine.Time.deltaTime;
                Overlay.Tick(vs, dt);
                _ticks++;
                if (UnityEngine.Time.realtimeSinceStartup > _nextStatus)
                {
                    _nextStatus = UnityEngine.Time.realtimeSinceStartup + 20f;
                    int n = -1, n2 = -1, n3 = -1, n4 = -1;
                    try
                    {
                        n = vs._puppets.Count;
                        n3 = vs._vehicleStateIdByEntityId.Count;
                        n2 = bvs == null ? -2 : bvs._puppets.Count;
                        n4 = vs._unitPuppets == null ? -2 : 0;
                    }
                    catch (Exception e)
                    {
                        Plugin.Note("status read failed: " + e.Message);
                    }

                    Plugin.Note($"status: ticks {_ticks}, puppets {n} (battle's system {n2}, same {(bvs != null && bvs.Pointer == vs.Pointer)}), vehicle states {n3}, overlays {Overlay.Count}, interpolate calls {_interp}, created {_created}");
                }
            }
            catch (Exception e)
            {
                if (_errors++ < 20) Plugin.Note("tick failed: " + e);
            }
        }

        public static void PuppetReset(VehicleVisualPuppet __instance)
        {
            try
            {
                Overlay.Release(__instance.Pointer);
            }
            catch
            {
            }
        }
    }
}
