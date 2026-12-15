namespace TheEmptying.Core.Entities
{
    public enum EntityKind
    {
        Person,
        Building,
        Item,
        Group,

        /// <summary>R28: a building site - a building under construction, before its final stage finishes and it becomes a real Building.</summary>
        Site,

        Zone,

        /// <summary>R17: a pond - the only resource with mutable per-instance state (current drinks), so it's a real entity rather than a stateless map placement.</summary>
        Pond,

        /// <summary>R23: a loose item pile on the ground - one item type and an amount, at one cell.</summary>
        LooseItem
    }
}
