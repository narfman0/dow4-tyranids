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
        }

        public static void Tick(float dt)
        {
            if (_done || Units.Length == 0 || Lobby.CurrentGame == null) return;
            _t += dt;
            if (_t < At) return;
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
