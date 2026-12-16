namespace TheEmptying.Modules.Map
{
    /// <summary>
    /// R30: every setting SectionLayout.Generate needs, read live from
    /// map_settings.json by MapModule.ReadSectionLayoutSettings - bundled
    /// into one plain value so the debug window's "preview another seed"
    /// can build a layout for a seed that isn't the game's own without
    /// touching the simulation at all.
    /// </summary>
    public readonly struct SectionLayoutSettings
    {
        public double WorldWidthMeters { get; }
        public double WorldDepthMeters { get; }
        public double CenterOffsetFraction { get; }
        public int ArmBendCount { get; }
        public double ArmWanderMeters { get; }
        public double MountainsWidthMeters { get; }
        public double RiverWidthMeters { get; }
        public double BarrierWidthMeters { get; }
        public double CliffWidthMeters { get; }

        public SectionLayoutSettings(
            double worldWidthMeters,
            double worldDepthMeters,
            double centerOffsetFraction,
            int armBendCount,
            double armWanderMeters,
            double mountainsWidthMeters,
            double riverWidthMeters,
            double barrierWidthMeters,
            double cliffWidthMeters)
        {
            WorldWidthMeters = worldWidthMeters;
            WorldDepthMeters = worldDepthMeters;
            CenterOffsetFraction = centerOffsetFraction;
            ArmBendCount = armBendCount;
            ArmWanderMeters = armWanderMeters;
            MountainsWidthMeters = mountainsWidthMeters;
            RiverWidthMeters = riverWidthMeters;
            BarrierWidthMeters = barrierWidthMeters;
            CliffWidthMeters = cliffWidthMeters;
        }
    }
}
