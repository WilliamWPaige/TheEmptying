using TheEmptying.Modules.Map;

namespace TheEmptying.Modules.LooseItems
{
    /// <summary>R23: one loose item pile on the ground - one item type and an amount, at one cell.</summary>
    public sealed class LooseItemState
    {
        public string ItemContentId { get; set; }
        public int Amount { get; set; }
        public CellCoord Cell { get; set; }
    }
}
