namespace TheEmptying.Modules.Resources
{
    /// <summary>R26: one item the crown knows about - who found it, when, and whether the crown currently buys it.</summary>
    public sealed class FoundResourceEntry
    {
        public string FinderName { get; set; } = string.Empty;
        public long FoundTick { get; set; }
        public bool HarvestOn { get; set; }
    }
}
