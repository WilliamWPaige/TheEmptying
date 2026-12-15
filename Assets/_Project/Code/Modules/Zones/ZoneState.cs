using System.Collections.Generic;
using TheEmptying.Core.Entities;
using TheEmptying.Modules.Map;

namespace TheEmptying.Modules.Zones
{
    /// <summary>
    /// R18b: one placed zone - its type, player-given name, color (as a
    /// hex string; the simulation never touches UnityEngine.Color) and
    /// the set of cells it covers, which may form several separate
    /// pieces. CenterX/CenterZ are a cached centroid (in world meters,
    /// computed once by ZonesModule from Cells) for "nearest zone"
    /// distance heuristics only - never the authoritative shape, and
    /// never recomputed here. A non-stockpile zone has no Spots or
    /// StockpileItems entries.
    /// </summary>
    public sealed class ZoneState
    {
        public string ZoneTypeId { get; set; }
        public string Name { get; set; }
        public string ColorHex { get; set; }
        public double CenterX { get; set; }
        public double CenterZ { get; set; }

        public HashSet<CellCoord> Cells { get; } = new HashSet<CellCoord>();

        /// <summary>Stockpile only: which layout (ZonesModule.LayoutUniformId or LayoutNaturalId) its Spots were generated with.</summary>
        public string LayoutId { get; set; }

        /// <summary>R20: stockpile only - this zone's fixed stack spots, laid out once (from the world seed) when the zone is created, and never moved or added to afterward.</summary>
        public List<StockSpot> Spots { get; } = new List<StockSpot>();

        /// <summary>Stockpile only, keyed by item content Id. An item with no entry here has never had either option set - it's still "known to" the stockpile, just with both options off. Amount stored is the live sum of that item's Spots, not kept here - see ZonesModule.</summary>
        public Dictionary<string, StockpileItemEntry> StockpileItems { get; } = new Dictionary<string, StockpileItemEntry>();

        /// <summary>R24: stockpile only - while on, refuses every incoming delivery of any item, as if every item were Don't store, without touching the per-item options themselves. Turned on automatically by StartMove; otherwise an independent player toggle.</summary>
        public bool StopIncoming { get; set; }

        /// <summary>R24: stockpile only - this zone's active "Move to another stockpile" order, as a source; null when it isn't moving anything out. A zone with an order here can never itself be chosen as another order's target (no chains).</summary>
        public MoveOrderState MoveOrder { get; set; }
    }

    /// <summary>R24: one stockpile's active Move order - where it's going, and (while held) why it's stuck.</summary>
    public sealed class MoveOrderState
    {
        public EntityId TargetZoneId { get; set; }

        /// <summary>Null while the order is running normally. Set to a short, player-facing reason once the target can't currently take anything left to move (full, gone, or refuses every remaining item) - stays set, even if the reason later clears itself, until the player chooses Resume, Change target or Cancel.</summary>
        public string HoldReason { get; set; }
    }

    /// <summary>R22a: one item type's Store only / Don't store options at one stockpile - amount stored is derived from Spots, not stored here.</summary>
    public sealed class StockpileItemEntry
    {
        /// <summary>Stored but not used: people never take it from this stockpile for themselves. Player orders (R23) can still take it.</summary>
        public bool StoreOnly { get; set; }

        /// <summary>No more of this item is taken in. Replaces the old Block.</summary>
        public bool DontStore { get; set; }

        /// <summary>R28: how much of this item at this stockpile is locked to a construction site - untouchable by eating, Move orders and general removal; never more than the amount actually stored.</summary>
        public int LockedAmount { get; set; }
    }
}
