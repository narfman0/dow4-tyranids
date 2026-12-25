using System;
using System.Collections.Generic;
using KingArt.BattleLib.AI;
using KingArt.BattleLib.Config;

namespace DoW4Tyranids
{
    /// <summary>
    /// The Tyranid faction in the shape dow4-factions gives a faction pack, so that Ai.cs and Whitelists.cs (ported from
    /// there) read the same here: one pack, id "tyr", on the Ork donor. The id tables are Hive's.
    /// </summary>
    internal sealed class Pack
    {
        public readonly string Id = "tyr";
        public readonly Faction Donor = Faction.Ork;
        public readonly string DonorInfix = "_ork_", Infix = "_tyr_";
        public readonly int Value = 7;
        /// <summary>Ork id -> Tyranid twin id (Hive.ToTyr: every kind of twin that registered).</summary>
        public Dictionary<string, string> ToTwin => Hive.ToTyr;
        /// <summary>The unit twins that registered: (Ork id, Tyranid id); the upgrade twins. Filled by Hive.Prepare.</summary>
        public readonly List<(string donor, string twin)> TwinUnits = new List<(string, string)>();
        public readonly List<string> TwinUpgrades = new List<string>();
        /// <summary>How the Tyranid skirmish AI reads ids (Ai.Undecided / Twin / DonorIds) and its copies of the Ork AI data.</summary>
        public int AiMode;
        public readonly Dictionary<IntPtr, GamePhaseSimulationData> AiPhaseCopies = new Dictionary<IntPtr, GamePhaseSimulationData>();
        public readonly HashSet<IntPtr> AiPhaseCopyPointers = new HashSet<IntPtr>();
        public readonly Dictionary<string, string> AiCompositions = new Dictionary<string, string>(StringComparer.Ordinal);
    }

    internal static class Packs
    {
        internal static readonly Pack Tyr = new Pack();
        /// <summary>Tyranid twin id -> the Ork id it was made from.</summary>
        internal static Dictionary<string, string> ToDonor => Hive.ToOrk;
        /// <summary>The slots that play Tyranids in this battle (Lobby.SetupBattle decides; a [Test] TyranidSlots slot only when it is Ork).</summary>
        internal static Pack ForSlot(int slot) => Lobby.IsBattleSlot(slot) ? Tyr : null;
        internal static bool AnySlots => Lobby.BattleSlotCount > 0;
    }
}
