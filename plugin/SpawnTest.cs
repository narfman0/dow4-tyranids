using System;
using System.Collections.Generic;
using KingArt.BattleLib.Factions;

namespace DoW4Tyranids
{
    /// <summary>Test helper: spawn units for a slot a few seconds into a battle (config [Test] Spawn*).</summary>
    internal static class SpawnTest
    {
        internal static string[] Units = Array.Empty<string>();
        internal static int Slot = 1;
        internal static float At = 30f, X, Y;
        static float _t;
        static bool _done;

        public static void Reset()
        {
            _t = 0f;
            _done = false;
            _census = false;
        }

        /// <summary>Every unit-like EntityInfoComponent in the scene: identifier, slot, components, parents.</summary>
        static void SceneCensus()
        {
            try
            {
                var infos = UnityEngine.Object.FindObjectsByType<KingArt.Entities.Components.EntityInfoComponent>(UnityEngine.FindObjectsInactive.Exclude, UnityEngine.FindObjectsSortMode.None);
                var seen = new HashSet<string>();
                int slot1 = 0;
                foreach (var e in infos)
                {
                    var id = e.Identifier ?? "?";
                    if (id.StartsWith("bdg_") || id.Length < 2) continue;
                    int slot = -99;
                    try
                    {
                        slot = (int)KingArt.Entities.PuppetFactory.Instance.EntityService.GetBattleSlotId(e.EntityId);
                    }
                    catch
                    {
                    }

                    if (slot != Slot) continue;
                    slot1++;
                    if (!seen.Add(id)) continue;
                    var go = e.gameObject;
                    var names = new List<string>();
                    foreach (var c in go.GetComponents<UnityEngine.Component>()) names.Add(c.GetIl2CppType().Name);
                    var chain = new List<string>();
                    var t = go.transform;
                    while (t != null && chain.Count < 4)
                    {
                        chain.Add(t.name);
                        t = t.parent;
                    }

                    int smr = go.GetComponentsInChildren<UnityEngine.SkinnedMeshRenderer>(true).Length;
                    int mr = go.GetComponentsInChildren<UnityEngine.MeshRenderer>(true).Length;
                    Plugin.Note($"scene: {id} entity {e.EntityId} smr {smr} mr {mr} comps [{string.Join(",", names)}] chain [{string.Join(" < ", chain)}]");
                }

                Plugin.Note($"scene census: {infos.Length} infos, {slot1} for slot {Slot}");
            }
            catch (Exception e)
            {
                Plugin.Note("scene census failed: " + e);
            }
        }

        static bool _census;

        public static void Tick(float dt)
        {
            if (Units.Length == 0 || Lobby.CurrentGame == null) return;
            _t += dt;
            if (_done && !_census && _t > At + 25f)
            {
                _census = true;
                SceneCensus();
            }

            if (_done || _t < At) return;
            _done = true;
            int k = 0;
            foreach (var u in Units)
            {
                try
                {
                    var pos = new Vectrics.Vector2D(X + (k % 4) * 9f, Y + (k / 4) * 9f);
                    Lobby.CurrentGame.SpawnUnit(u, (BattleSlotId)Slot, 0, pos, 0f, 1f, KingArt.BattleLib.Messages.Public.EntitySpawnedSource.Production, 1f);
                    Plugin.Note($"spawned {u} for slot {Slot} at {pos.X:0},{pos.Y:0}");
                }
                catch (Exception e)
                {
                    Plugin.Note($"spawn {u} failed: {e.Message}");
                }

                k++;
            }
        }
    }
}
