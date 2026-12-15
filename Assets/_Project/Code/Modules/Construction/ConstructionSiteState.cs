using System.Collections.Generic;
using TheEmptying.Core.Entities;
using TheEmptying.Modules.Map;

namespace TheEmptying.Modules.Construction
{
    /// <summary>
    /// R28: one placed building site - its building type, footprint and
    /// position (fixed at placement, like BuildingState), how much work
    /// has gone into it and of what materials, and who's currently
    /// building it. TotalWorkHoursDone is the one running tally; which
    /// stage is "current" and how much of it is done are both derived
    /// from it against the building content's own work-hours total, never
    /// stored separately, so they can never drift out of sync.
    /// </summary>
    public sealed class ConstructionSiteState
    {
        public string ContentId { get; }
        public double WorldX { get; }
        public double WorldZ { get; }
        public int FootprintWidth { get; }
        public int FootprintDepth { get; }
        public CellCoord MinCell { get; }

        /// <summary>Unskilled-equivalent work hours completed so far, cumulative across every stage - compared against the building content's own WorkHoursUnskilled (and its per-stage cumulative shares) to find the current stage and its progress.</summary>
        public double TotalWorkHoursDone { get; set; }

        /// <summary>Delivered so far, cumulative across the whole building (never decremented) - by item content Id.</summary>
        public Dictionary<string, int> DeliveredAmounts { get; } = new Dictionary<string, int>();

        /// <summary>Currently locked to this site specifically (not yet carried off by a Hauler) - by item content Id. The actual lock lives in ZonesModule, aggregated per stockpile; this is this site's own share of that total, so several sites needing the same item never double-claim the same locked units.</summary>
        public Dictionary<string, int> LockedAmounts { get; } = new Dictionary<string, int>();

        public List<EntityId> AssignedBuilders { get; } = new List<EntityId>();

        /// <summary>R28: true once Cancel has been confirmed on a site with work already done - Builders must take it down (a quarter of the work already done) before it's actually removed.</summary>
        public bool IsCancelling { get; set; }

        public double TakedownHoursNeeded { get; set; }

        public double TakedownHoursDone { get; set; }

        public ConstructionSiteState(string contentId, double worldX, double worldZ, int footprintWidth, int footprintDepth, CellCoord minCell)
        {
            ContentId = contentId;
            WorldX = worldX;
            WorldZ = worldZ;
            FootprintWidth = footprintWidth;
            FootprintDepth = footprintDepth;
            MinCell = minCell;
        }

        public bool CoversCell(CellCoord cell)
        {
            return cell.X >= MinCell.X && cell.X < MinCell.X + FootprintWidth &&
                   cell.Z >= MinCell.Z && cell.Z < MinCell.Z + FootprintDepth;
        }

        public int DeliveredOf(string itemId) => DeliveredAmounts.TryGetValue(itemId, out int amount) ? amount : 0;

        public int LockedOf(string itemId) => LockedAmounts.TryGetValue(itemId, out int amount) ? amount : 0;
    }
}
