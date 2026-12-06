namespace TheEmptying.Modules.Resources
{
    /// <summary>R26: one item the crown knows about - who found it and when. R27: the Harvest toggle (a per-item bool here) is retired; whether people gather it now depends on the Jobs module's Forager priority list instead.</summary>
    public sealed class FoundResourceEntry
    {
        public string FinderName { get; set; } = string.Empty;
        public long FoundTick { get; set; }
    }
}
