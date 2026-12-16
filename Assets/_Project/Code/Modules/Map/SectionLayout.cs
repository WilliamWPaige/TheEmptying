using System;
using System.Collections.Generic;
using TheEmptying.Core.Randomness;

namespace TheEmptying.Modules.Map
{
    /// <summary>
    /// R30: the generated world map's four sections and their borders - a
    /// rough cross (center offset a little from the map's own center, each
    /// of its four arms wandering gently out to the map edge) plus a cliff
    /// band around the whole outside. Pure data, built once by Generate
    /// from a world seed and the map's current settings and never mutated
    /// again, so the same seed and settings always rebuild the exact same
    /// layout - nothing here is ever saved cell by cell. Section 1 is
    /// bottom right (high X, low Z); 2 bottom left; 3 top left; 4 top
    /// right - see RegionAt.
    /// </summary>
    public sealed class SectionLayout
    {
        public double CenterX { get; }
        public double CenterZ { get; }
        public double WorldWidthMeters { get; }
        public double WorldDepthMeters { get; }
        public double MountainsWidthMeters { get; }
        public double RiverWidthMeters { get; }
        public double BarrierWidthMeters { get; }
        public double CliffWidthMeters { get; }

        private readonly WanderingArm _armTop;
        private readonly WanderingArm _armBottom;
        private readonly WanderingArm _armRight;
        private readonly WanderingArm _armLeft;

        private SectionLayout(
            double centerX,
            double centerZ,
            WanderingArm armTop,
            WanderingArm armBottom,
            WanderingArm armRight,
            WanderingArm armLeft,
            SectionLayoutSettings settings)
        {
            CenterX = centerX;
            CenterZ = centerZ;
            _armTop = armTop;
            _armBottom = armBottom;
            _armRight = armRight;
            _armLeft = armLeft;

            WorldWidthMeters = settings.WorldWidthMeters;
            WorldDepthMeters = settings.WorldDepthMeters;
            MountainsWidthMeters = settings.MountainsWidthMeters;
            RiverWidthMeters = settings.RiverWidthMeters;
            BarrierWidthMeters = settings.BarrierWidthMeters;
            CliffWidthMeters = settings.CliffWidthMeters;
        }

        /// <summary>
        /// Builds a fresh layout for this exact seed and these exact
        /// settings - a standalone RandomService just for this call, never
        /// the simulation's own, so previewing another seed in the debug
        /// window can never disturb (or depend on the order of) anything
        /// else the game has drawn from its real random streams.
        /// </summary>
        public static SectionLayout Generate(ulong seed, SectionLayoutSettings settings)
        {
            var randomService = new RandomService(seed);

            SimRandom centerRandom = randomService.GetStream("map.sections.center");
            double maxOffset = settings.CenterOffsetFraction * Math.Min(settings.WorldWidthMeters, settings.WorldDepthMeters);
            double angle = centerRandom.NextFloat() * 2 * Math.PI;
            double magnitude = centerRandom.NextFloat() * maxOffset;
            double centerX = settings.WorldWidthMeters / 2 + Math.Cos(angle) * magnitude;
            double centerZ = settings.WorldDepthMeters / 2 + Math.Sin(angle) * magnitude;

            var armTop = new WanderingArm(centerZ, settings.WorldDepthMeters, settings.ArmBendCount, settings.ArmWanderMeters, randomService.GetStream("map.sections.arm_top"));
            var armBottom = new WanderingArm(centerZ, 0, settings.ArmBendCount, settings.ArmWanderMeters, randomService.GetStream("map.sections.arm_bottom"));
            var armRight = new WanderingArm(centerX, settings.WorldWidthMeters, settings.ArmBendCount, settings.ArmWanderMeters, randomService.GetStream("map.sections.arm_right"));
            var armLeft = new WanderingArm(centerX, 0, settings.ArmBendCount, settings.ArmWanderMeters, randomService.GetStream("map.sections.arm_left"));

            return new SectionLayout(centerX, centerZ, armTop, armBottom, armRight, armLeft, settings);
        }

        /// <summary>
        /// What this exact world point is: a border band (an arm's own
        /// band wins over the outer cliff, since every arm runs all the
        /// way out through the cliff band to the map edge) or, failing
        /// that, one of the four sections.
        /// </summary>
        public MapRegion RegionAt(double worldX, double worldZ)
        {
            bool topHalf = worldZ >= CenterZ;
            bool rightHalf = worldX >= CenterX;

            double verticalArmX = CenterX + (topHalf ? _armTop : _armBottom).OffsetAt(worldZ);
            double dx = worldX - verticalArmX;

            double horizontalArmZ = CenterZ + (rightHalf ? _armRight : _armLeft).OffsetAt(worldX);
            double dz = worldZ - horizontalArmZ;

            if (topHalf)
            {
                if (Math.Abs(dx) < MountainsWidthMeters / 2)
                {
                    return MapRegion.BorderMountains;
                }
            }
            else if (Math.Abs(dx) < RiverWidthMeters / 2)
            {
                return MapRegion.BorderRiver;
            }

            if (rightHalf)
            {
                if (Math.Abs(dz) < MountainsWidthMeters / 2)
                {
                    return MapRegion.BorderMountains;
                }
            }
            else if (Math.Abs(dz) < BarrierWidthMeters / 2)
            {
                return MapRegion.BorderBarrier;
            }

            double distanceToEdge = Math.Min(Math.Min(worldX, WorldWidthMeters - worldX), Math.Min(worldZ, WorldDepthMeters - worldZ));
            if (distanceToEdge < CliffWidthMeters)
            {
                return MapRegion.BorderCliff;
            }

            if (rightHalf)
            {
                return topHalf ? MapRegion.Section4 : MapRegion.Section1;
            }

            return topHalf ? MapRegion.Section3 : MapRegion.Section2;
        }

        /// <summary>
        /// Every border band (type plus its exact, wander-accurate world
        /// rectangle) that crosses this rectangle - for drawing a chunk's
        /// borders without sampling every cell in it. A chunk straddling
        /// the cross's own center can hold more than one band per side
        /// (the top half's mountains and the bottom half's river both
        /// touching the same chunk, say), so each side is clipped to its
        /// own half before the arm's offset range is read.
        /// </summary>
        public IReadOnlyList<(MapRegion Region, double MinX, double MinZ, double MaxX, double MaxZ)> BorderBandsInRect(double minX, double minZ, double maxX, double maxZ)
        {
            var results = new List<(MapRegion, double, double, double, double)>();

            double topLo = Math.Max(minZ, CenterZ);
            if (topLo < maxZ)
            {
                (double offMin, double offMax) = _armTop.OffsetRange(topLo, maxZ);
                AddVerticalBand(results, MapRegion.BorderMountains, MountainsWidthMeters, offMin, offMax, minX, maxX, topLo, maxZ);
            }

            double bottomHi = Math.Min(maxZ, CenterZ);
            if (minZ < bottomHi)
            {
                (double offMin, double offMax) = _armBottom.OffsetRange(minZ, bottomHi);
                AddVerticalBand(results, MapRegion.BorderRiver, RiverWidthMeters, offMin, offMax, minX, maxX, minZ, bottomHi);
            }

            double rightLo = Math.Max(minX, CenterX);
            if (rightLo < maxX)
            {
                (double offMin, double offMax) = _armRight.OffsetRange(rightLo, maxX);
                AddHorizontalBand(results, MapRegion.BorderMountains, MountainsWidthMeters, offMin, offMax, minZ, maxZ, rightLo, maxX);
            }

            double leftHi = Math.Min(maxX, CenterX);
            if (minX < leftHi)
            {
                (double offMin, double offMax) = _armLeft.OffsetRange(minX, leftHi);
                AddHorizontalBand(results, MapRegion.BorderBarrier, BarrierWidthMeters, offMin, offMax, minZ, maxZ, minX, leftHi);
            }

            if (minX < CliffWidthMeters)
            {
                results.Add((MapRegion.BorderCliff, minX, minZ, Math.Min(maxX, CliffWidthMeters), maxZ));
            }

            if (maxX > WorldWidthMeters - CliffWidthMeters)
            {
                results.Add((MapRegion.BorderCliff, Math.Max(minX, WorldWidthMeters - CliffWidthMeters), minZ, maxX, maxZ));
            }

            if (minZ < CliffWidthMeters)
            {
                results.Add((MapRegion.BorderCliff, minX, minZ, maxX, Math.Min(maxZ, CliffWidthMeters)));
            }

            if (maxZ > WorldDepthMeters - CliffWidthMeters)
            {
                results.Add((MapRegion.BorderCliff, minX, Math.Max(minZ, WorldDepthMeters - CliffWidthMeters), maxX, maxZ));
            }

            return results;
        }

        private void AddVerticalBand(
            List<(MapRegion, double, double, double, double)> results,
            MapRegion region,
            double widthMeters,
            double offsetMin,
            double offsetMax,
            double chunkMinX,
            double chunkMaxX,
            double bandMinZ,
            double bandMaxZ)
        {
            double clipMinX = Math.Max(chunkMinX, CenterX + offsetMin - widthMeters / 2);
            double clipMaxX = Math.Min(chunkMaxX, CenterX + offsetMax + widthMeters / 2);

            if (clipMinX < clipMaxX)
            {
                results.Add((region, clipMinX, bandMinZ, clipMaxX, bandMaxZ));
            }
        }

        private void AddHorizontalBand(
            List<(MapRegion, double, double, double, double)> results,
            MapRegion region,
            double widthMeters,
            double offsetMin,
            double offsetMax,
            double chunkMinZ,
            double chunkMaxZ,
            double bandMinX,
            double bandMaxX)
        {
            double clipMinZ = Math.Max(chunkMinZ, CenterZ + offsetMin - widthMeters / 2);
            double clipMaxZ = Math.Min(chunkMaxZ, CenterZ + offsetMax + widthMeters / 2);

            if (clipMinZ < clipMaxZ)
            {
                results.Add((region, bandMinX, clipMinZ, bandMaxX, clipMaxZ));
            }
        }
    }
}
