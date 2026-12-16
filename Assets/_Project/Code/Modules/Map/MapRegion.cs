namespace TheEmptying.Modules.Map
{
    /// <summary>
    /// R30: what a cell is, in the generated world map - one of the four
    /// roughly equal sections the cross divides the map into, or one of
    /// the four border bands the cross (and the outer cliff) are made of.
    /// Order matters: IsBorder relies on every border value sorting after
    /// every section value.
    /// </summary>
    public enum MapRegion
    {
        Section1,
        Section2,
        Section3,
        Section4,
        BorderMountains,
        BorderRiver,
        BorderBarrier,
        BorderCliff
    }

    public static class MapRegionExtensions
    {
        public static bool IsBorder(this MapRegion region) => region >= MapRegion.BorderMountains;
    }
}
