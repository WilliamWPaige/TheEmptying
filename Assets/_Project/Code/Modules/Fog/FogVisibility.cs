namespace TheEmptying.Modules.Fog
{
    /// <summary>R31: a fog square's state - never seen, seen before but not in sight now, or in someone's sight right now.</summary>
    public enum FogVisibility
    {
        Unexplored,
        Explored,
        Visible
    }
}
