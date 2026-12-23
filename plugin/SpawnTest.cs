using System;
using System.Collections.Generic;
using KingArt.BattleLib.Factions;

namespace DoW4Tyranids
{
    /// <summary>Test helper: spawn units for a slot a few seconds into a battle (config [Test] Spawn*).</summary>
    internal static class SpawnTest
    {
        internal static string[] Units = Array.Empty<string>();
        internal static string[] Structures = Array.Empty<string>();
        internal static float StructX, StructY, StructGap = 32f;
        internal static List<(float x, float y)> StructPositions = new List<(float, float)>();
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
            if ((Units.Length == 0 && Structures.Length == 0) || Lobby.CurrentGame == null) return;
            _t += dt;
            if (_done && !_census && _t > At + 25f)
            {
                _census = true;
                SceneCensus();
            }

            if (_done || _t < At) return;
            _done = true;
            int j = 0;
            foreach (var b in Structures)
            {
                try
                {
                    var pos = j < StructPositions.Count
                        ? new Vectrics.Vector2D(StructPositions[j].x, StructPositions[j].y)
                        : new Vectrics.Vector2D(StructX + (j % 5) * StructGap, StructY + (j / 5) * StructGap);
                    Lobby.CurrentGame.SpawnStructure(b, (BattleSlotId)Slot, KingArt.BattleLib.Systems.StructurePhaseSpawnOption.FinishedStructure, pos, 0f);
                    Plugin.Note($"spawned {b} for slot {Slot} at {pos.X:0},{pos.Y:0}");
                }
                catch (Exception e)
                {
                    Plugin.Note($"spawn {b} failed: {e.Message}");
                }

                j++;
            }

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
