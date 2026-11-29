using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Randomness;
using TheEmptying.Modules.Map;

namespace TheEmptying.Modules.Zones
{
    /// <summary>
    /// R20: builds a stockpile's fixed list of 2x2 m stack spots from its
    /// painted cells, once, at zone creation. Uniform lays spots out on a
    /// plain north-south grid (no rotation, so no randomness is needed -
    /// the same cells always give the same grid). Natural scatters small,
    /// rotated patches (each its own little uniform grid) so no two spots
    /// overlap and every spot's cells are fully inside the paint, reading
    /// random patch angle/size/position from the given stream - callers
    /// must pass a stream named for this one zone (see
    /// ZonesModule.CreateZone), so the same zone always gets the same
    /// spots, reproducibly after a load.
    /// </summary>
    internal static class StockSpotLayoutGenerator
    {
        public static List<StockSpot> Generate(
            string layoutId,
            HashSet<CellCoord> paintedCells,
            double cellSizeMeters,
            double spotSizeMeters,
            int naturalPatchMinSpotsPerSide,
            int naturalPatchMaxSpotsPerSide,
            double naturalPatchMinAngleDegrees,
            double naturalPatchMaxAngleDegrees,
            int naturalMaxPlacementAttempts,
            SimRandom random)
        {
            if (paintedCells.Count == 0)
            {
                return new List<StockSpot>();
            }

            List<StockSpot> spots = layoutId == ZonesModule.LayoutUniformId
                ? GenerateUniform(paintedCells, cellSizeMeters, spotSizeMeters)
                : GenerateNatural(
                    paintedCells,
                    cellSizeMeters,
                    spotSizeMeters,
                    naturalPatchMinSpotsPerSide,
                    naturalPatchMaxSpotsPerSide,
                    naturalPatchMinAngleDegrees,
                    naturalPatchMaxAngleDegrees,
                    naturalMaxPlacementAttempts,
                    random);

            FillRemainingStraightSpots(spots, paintedCells, cellSizeMeters, spotSizeMeters);
            return spots;
        }

        /// <summary>
        /// R23: a final deterministic pass, run after either layout, that
        /// places a single straight (unrotated) spot into every
        /// spot-sized block of painted cells still free of any
        /// already-placed spot - any origin, not just grid-aligned to the
        /// painted area's bounds, so it catches whatever the Uniform grid
        /// or Natural's random patches missed. This guarantees any shape
        /// that passes the zoning menu's "at least one spot-sized square
        /// fits" check always ends up with at least one real spot, even
        /// when Natural's smallest patch (several spots together) can't
        /// fit a tiny painted area at any rotation.
        /// </summary>
        private static void FillRemainingStraightSpots(List<StockSpot> spots, HashSet<CellCoord> paintedCells, double cellSizeMeters, double spotSizeMeters)
        {
            int span = (int)System.Math.Round(spotSizeMeters / cellSizeMeters);
            if (span <= 0)
            {
                return;
            }

            var covered = new HashSet<CellCoord>();
            foreach (StockSpot spot in spots)
            {
                covered.UnionWith(CellRasterizer.RasterizeRectangleToCells(spot.CenterX, spot.CenterZ, spotSizeMeters, spotSizeMeters, spot.RotationDegrees, cellSizeMeters));
            }

            foreach (CellCoord origin in paintedCells.OrderBy(c => c.X).ThenBy(c => c.Z))
            {
                var block = new List<CellCoord>(span * span);
                bool fits = true;

                for (int dx = 0; dx < span && fits; dx++)
                {
                    for (int dz = 0; dz < span && fits; dz++)
                    {
                        var cell = new CellCoord(origin.X + dx, origin.Z + dz);
                        if (!paintedCells.Contains(cell) || covered.Contains(cell))
                        {
                            fits = false;
                            break;
                        }

                        block.Add(cell);
                    }
                }

                if (!fits)
                {
                    continue;
                }

                double centerX = (origin.X + span * 0.5) * cellSizeMeters;
                double centerZ = (origin.Z + span * 0.5) * cellSizeMeters;

                // R23: the cell check above (cell-center-inside-rectangle) can call a cell "free" even though a rotated existing spot's true square still reaches into it - a true geometric check against every existing spot is the only way to be sure a straight fill spot never actually overlaps a rotated one.
                if (OverlapsAnyGeometrically(spots, centerX, centerZ, spotSizeMeters, 0, cellSizeMeters))
                {
                    continue;
                }

                spots.Add(new StockSpot { CenterX = centerX, CenterZ = centerZ, RotationDegrees = 0 });
                covered.UnionWith(block);
            }
        }

        /// <summary>True if the given spot-sized box would geometrically overlap (SAT, not cell rasterization) any spot already in the list - exact, so it also catches a near-miss the cell grid's center test would otherwise let through.</summary>
        private static bool OverlapsAnyGeometrically(List<StockSpot> spots, double centerX, double centerZ, double sizeMeters, double rotationDegrees, double cellSizeMeters)
        {
            // A tiny safety margin (a hundredth of a cell) so two boxes that are merely edge-to-edge (touching, not overlapping) are never flagged, which would otherwise starve the fill pass on perfectly tiled areas.
            double margin = cellSizeMeters * 0.01;

            foreach (StockSpot existing in spots)
            {
                if (ObbsOverlap(centerX, centerZ, sizeMeters, rotationDegrees, existing.CenterX, existing.CenterZ, sizeMeters, existing.RotationDegrees, margin))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Separating Axis Theorem for two centered squares/rectangles, one possibly rotated relative to the other - true if no separating axis exists (i.e. they overlap by more than margin).</summary>
        private static bool ObbsOverlap(double cx1, double cz1, double size1, double rotation1Degrees, double cx2, double cz2, double size2, double rotation2Degrees, double margin)
        {
            double half1 = size1 * 0.5;
            double half2 = size2 * 0.5;

            (double a1x, double a1z) = AxisFor(rotation1Degrees);
            (double a2x, double a2z) = AxisFor(rotation2Degrees);

            double dx = cx2 - cx1;
            double dz = cz2 - cz1;

            // The two boxes' own local axes (each box's second axis is its first rotated 90 degrees) are the only candidate separating axes for two rectangles in 2D.
            (double, double)[] axes = { (a1x, a1z), (-a1z, a1x), (a2x, a2z), (-a2z, a2x) };

            foreach ((double ax, double az) in axes)
            {
                double distance = System.Math.Abs(dx * ax + dz * az);
                double projected1 = System.Math.Abs(a1x * ax + a1z * az) * half1 + System.Math.Abs(-a1z * ax + a1x * az) * half1;
                double projected2 = System.Math.Abs(a2x * ax + a2z * az) * half2 + System.Math.Abs(-a2z * ax + a2x * az) * half2;

                if (distance > projected1 + projected2 - margin)
                {
                    return false;
                }
            }

            return true;
        }

        private static (double X, double Z) AxisFor(double rotationDegrees)
        {
            double rad = rotationDegrees * System.Math.PI / 180.0;
            return (System.Math.Cos(rad), System.Math.Sin(rad));
        }

        private static List<StockSpot> GenerateUniform(HashSet<CellCoord> paintedCells, double cellSizeMeters, double spotSizeMeters)
        {
            var spots = new List<StockSpot>();
            (int minX, int minZ, int maxX, int maxZ) = Bounds(paintedCells);

            double originX = minX * cellSizeMeters;
            double originZ = minZ * cellSizeMeters;
            double spanX = (maxX - minX + 1) * cellSizeMeters;
            double spanZ = (maxZ - minZ + 1) * cellSizeMeters;

            for (double z = originZ + spotSizeMeters * 0.5; z < originZ + spanZ; z += spotSizeMeters)
            {
                for (double x = originX + spotSizeMeters * 0.5; x < originX + spanX; x += spotSizeMeters)
                {
                    HashSet<CellCoord> covered = CellRasterizer.RasterizeRectangleToCells(x, z, spotSizeMeters, spotSizeMeters, 0, cellSizeMeters);
                    if (covered.Count > 0 && covered.All(paintedCells.Contains))
                    {
                        spots.Add(new StockSpot { CenterX = x, CenterZ = z, RotationDegrees = 0 });
                    }
                }
            }

            return spots;
        }

        private static List<StockSpot> GenerateNatural(
            HashSet<CellCoord> paintedCells,
            double cellSizeMeters,
            double spotSizeMeters,
            int minSpotsPerSide,
            int maxSpotsPerSide,
            double minAngleDegrees,
            double maxAngleDegrees,
            int maxPlacementAttempts,
            SimRandom random)
        {
            var spots = new List<StockSpot>();
            var placedCovered = new List<HashSet<CellCoord>>();

            (int minX, int minZ, int maxX, int maxZ) = Bounds(paintedCells);
            double minWorldX = minX * cellSizeMeters;
            double minWorldZ = minZ * cellSizeMeters;
            double maxWorldX = (maxX + 1) * cellSizeMeters;
            double maxWorldZ = (maxZ + 1) * cellSizeMeters;

            for (int attempt = 0; attempt < maxPlacementAttempts; attempt++)
            {
                double angleDegrees = minAngleDegrees + random.NextFloat() * (maxAngleDegrees - minAngleDegrees);
                int patchWidth = random.NextInt(minSpotsPerSide, maxSpotsPerSide + 1);
                int patchHeight = random.NextInt(minSpotsPerSide, maxSpotsPerSide + 1);
                double anchorX = minWorldX + random.NextFloat() * (maxWorldX - minWorldX);
                double anchorZ = minWorldZ + random.NextFloat() * (maxWorldZ - minWorldZ);

                List<(double X, double Z)> centers = PatchSpotCenters(anchorX, anchorZ, angleDegrees, patchWidth, patchHeight, spotSizeMeters);
                var candidateCovered = new List<HashSet<CellCoord>>(centers.Count);
                bool fits = true;

                foreach ((double x, double z) in centers)
                {
                    HashSet<CellCoord> covered = CellRasterizer.RasterizeRectangleToCells(x, z, spotSizeMeters, spotSizeMeters, angleDegrees, cellSizeMeters);
                    if (covered.Count == 0 || !covered.All(paintedCells.Contains) || OverlapsAny(covered, placedCovered) || OverlapsAny(covered, candidateCovered))
                    {
                        fits = false;
                        break;
                    }

                    candidateCovered.Add(covered);
                }

                if (!fits)
                {
                    continue;
                }

                foreach ((double x, double z) in centers)
                {
                    spots.Add(new StockSpot { CenterX = x, CenterZ = z, RotationDegrees = angleDegrees });
                }

                placedCovered.AddRange(candidateCovered);
            }

            return spots;
        }

        private static List<(double X, double Z)> PatchSpotCenters(double anchorX, double anchorZ, double angleDegrees, int patchWidth, int patchHeight, double spotSizeMeters)
        {
            double rad = angleDegrees * System.Math.PI / 180.0;
            double axisUx = System.Math.Cos(rad);
            double axisUz = System.Math.Sin(rad);
            double axisVx = -axisUz;
            double axisVz = axisUx;

            var centers = new List<(double, double)>(patchWidth * patchHeight);
            for (int i = 0; i < patchWidth; i++)
            {
                double localX = (i - (patchWidth - 1) * 0.5) * spotSizeMeters;
                for (int j = 0; j < patchHeight; j++)
                {
                    double localZ = (j - (patchHeight - 1) * 0.5) * spotSizeMeters;
                    double worldX = anchorX + localX * axisUx + localZ * axisVx;
                    double worldZ = anchorZ + localX * axisUz + localZ * axisVz;
                    centers.Add((worldX, worldZ));
                }
            }

            return centers;
        }

        private static bool OverlapsAny(HashSet<CellCoord> covered, List<HashSet<CellCoord>> placed)
        {
            foreach (HashSet<CellCoord> other in placed)
            {
                if (covered.Overlaps(other))
                {
                    return true;
                }
            }

            return false;
        }

        private static (int MinX, int MinZ, int MaxX, int MaxZ) Bounds(HashSet<CellCoord> cells)
        {
            int minX = int.MaxValue, minZ = int.MaxValue, maxX = int.MinValue, maxZ = int.MinValue;
            foreach (CellCoord cell in cells)
            {
                if (cell.X < minX) minX = cell.X;
                if (cell.X > maxX) maxX = cell.X;
                if (cell.Z < minZ) minZ = cell.Z;
                if (cell.Z > maxZ) maxZ = cell.Z;
            }

            return (minX, minZ, maxX, maxZ);
        }
    }
}
