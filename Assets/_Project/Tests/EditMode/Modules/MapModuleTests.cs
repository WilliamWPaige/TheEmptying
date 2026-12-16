using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TheEmptying.Core;
using TheEmptying.Core.Content;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Startup;
using TheEmptying.Modules.Map;
using TheEmptying.Presentation;
using TheEmptying.Presentation.World;
using TheEmptying.Tests.EditMode.Startup;

namespace TheEmptying.Tests.EditMode.Modules
{
    /// <summary>
    /// R6: the shipped map settings (map_settings.json) load with the
    /// right defaults, and MapModule's world/cell/chunk conversions are
    /// correct at the center, the edges and the corners. R10: a chunk
    /// already created before a save keeps its exact placements after a
    /// load - never regenerated against its own (by then advanced)
    /// random stream, which would both scramble them and silently shift
    /// every other stream drawn from afterward.
    /// </summary>
    public class MapModuleTests
    {
        private static MapModule BuildFromRealContent()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            SimulationBuilder.Build(1, new[] { core.FolderPath }, modules);
            return (MapModule)modules.First(m => m is MapModule);
        }

        [TestCase(MapModule.WorldWidthSettingId, SettingValueType.Number, 10240.0, 256.0, 100000.0, "Map")]
        [TestCase(MapModule.WorldDepthSettingId, SettingValueType.Number, 10240.0, 256.0, 100000.0, "Map")]
        [TestCase(MapModule.CellSizeSettingId, SettingValueType.Number, 1.0, 0.1, 100.0, "Map")]
        [TestCase(MapModule.ChunkSizeSettingId, SettingValueType.Number, 256.0, 8.0, 4096.0, "Map")]
        [TestCase(WorldMapView.ViewDistanceChunksSettingId, SettingValueType.Integer, 3.0, 1.0, 6.0, "Map")]
        [TestCase(MapModule.TreesPerChunkSettingId, SettingValueType.Integer, 60.0, 0.0, 500.0, "Map")]
        [TestCase(MapModule.StonesPerChunkSettingId, SettingValueType.Integer, 5.0, 0.0, 500.0, "Map")]
        [TestCase(MapModule.GrubMoundsPerChunkSettingId, SettingValueType.Integer, 2.0, 0.0, 500.0, "Map")]
        [TestCase(MapModule.SectionCenterOffsetFractionSettingId, SettingValueType.Number, 0.1, 0.0, 0.5, "Map")]
        [TestCase(MapModule.SectionArmBendCountSettingId, SettingValueType.Integer, 3.0, 1.0, 10.0, "Map")]
        [TestCase(MapModule.SectionArmWanderMetersSettingId, SettingValueType.Number, 150.0, 0.0, 2000.0, "Map")]
        [TestCase(MapModule.BorderMountainsWidthMetersSettingId, SettingValueType.Number, 60.0, 1.0, 500.0, "Map")]
        [TestCase(MapModule.BorderRiverWidthMetersSettingId, SettingValueType.Number, 30.0, 1.0, 500.0, "Map")]
        [TestCase(MapModule.BorderBarrierWidthMetersSettingId, SettingValueType.Number, 10.0, 1.0, 500.0, "Map")]
        [TestCase(MapModule.BorderCliffWidthMetersSettingId, SettingValueType.Number, 40.0, 1.0, 500.0, "Map")]
        public void Setting_LoadsFromRealContent_WithExpectedDefaultRangeAndCategory(
            string settingId, SettingValueType expectedType, double expectedDefault, double expectedMinimum, double expectedMaximum, string expectedCategory)
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules);

            Assert.IsTrue(simulation.Settings.TryGetDefinition(settingId, out SettingDefinition definition), $"Expected '{settingId}' to be declared.");
            Assert.AreEqual(expectedType, definition.ValueType);
            Assert.AreEqual(expectedDefault, definition.Default);
            Assert.AreEqual(expectedMinimum, definition.Minimum);
            Assert.AreEqual(expectedMaximum, definition.Maximum);
            Assert.AreEqual(expectedCategory, definition.Category);
            Assert.AreEqual(expectedDefault, simulation.Settings.Get(settingId), "The live value should start at the default.");
        }

        [Test]
        public void WorldDimensions_DefaultTo10240MeterSquareAtOneMeterCellsAnd256MeterChunks()
        {
            MapModule map = BuildFromRealContent();

            Assert.AreEqual(10240.0, map.WorldWidthMeters);
            Assert.AreEqual(10240.0, map.WorldDepthMeters);
            Assert.AreEqual(1.0, map.CellSizeMeters);
            Assert.AreEqual(256.0, map.ChunkSizeMeters);
        }

        [Test]
        public void WorldToCell_AtTheWorldCenter_IsCorrect()
        {
            MapModule map = BuildFromRealContent();
            Assert.AreEqual(new CellCoord(5120, 5120), map.WorldToCell(5120, 5120));
        }

        [Test]
        public void WorldToCell_AtTheOrigin_IsTheFirstCell()
        {
            MapModule map = BuildFromRealContent();
            Assert.AreEqual(new CellCoord(0, 0), map.WorldToCell(0, 0));
        }

        [Test]
        public void WorldToCell_JustInsideTheFarEdge_IsTheLastCell()
        {
            MapModule map = BuildFromRealContent();
            Assert.AreEqual(new CellCoord(10239, 10239), map.WorldToCell(10239.5, 10239.5));
        }

        [Test]
        public void WorldToChunk_AtEachCorner_IsCorrect()
        {
            MapModule map = BuildFromRealContent();

            Assert.AreEqual(new ChunkCoord(0, 0), map.WorldToChunk(0, 0));
            Assert.AreEqual(new ChunkCoord(map.ChunkCountX - 1, 0), map.WorldToChunk(10239, 0));
            Assert.AreEqual(new ChunkCoord(0, map.ChunkCountZ - 1), map.WorldToChunk(0, 10239));
            Assert.AreEqual(new ChunkCoord(map.ChunkCountX - 1, map.ChunkCountZ - 1), map.WorldToChunk(10239, 10239));
        }

        [Test]
        public void CellToChunk_AgreesWithWorldToChunk()
        {
            MapModule map = BuildFromRealContent();
            CellCoord cell = map.WorldToCell(300, 600);
            Assert.AreEqual(map.WorldToChunk(300, 600), map.CellToChunk(cell));
        }

        [Test]
        public void ClampToWorld_KeepsPositionsInsideTheWorldsEdges()
        {
            MapModule map = BuildFromRealContent();

            (double x, double z) = map.ClampToWorld(-500, 20000);
            Assert.AreEqual(0.0, x);
            Assert.AreEqual(10240.0, z);
        }

        [Test]
        public void ChunkOrigin_ForTheFirstAndLastChunk_IsCorrect()
        {
            MapModule map = BuildFromRealContent();

            (double originX, double originZ) = map.ChunkOrigin(new ChunkCoord(0, 0));
            Assert.AreEqual(0.0, originX);
            Assert.AreEqual(0.0, originZ);

            var lastChunk = new ChunkCoord(map.ChunkCountX - 1, map.ChunkCountZ - 1);
            (double lastOriginX, double lastOriginZ) = map.ChunkOrigin(lastChunk);
            Assert.AreEqual((map.ChunkCountX - 1) * map.ChunkSizeMeters, lastOriginX);
            Assert.AreEqual((map.ChunkCountZ - 1) * map.ChunkSizeMeters, lastOriginZ);
        }

        [Test]
        public void GetOrCreateChunk_ReturnsTheSameInstanceEveryTime_AndIsLazy()
        {
            MapModule map = BuildFromRealContent();
            var coord = new ChunkCoord(3, 4);

            Assert.IsFalse(map.TryGetChunk(coord, out _), "A chunk should not exist before it's first asked for.");

            ChunkData first = map.GetOrCreateChunk(coord);
            ChunkData second = map.GetOrCreateChunk(coord);

            Assert.AreSame(first, second);
            Assert.IsTrue(map.TryGetChunk(coord, out ChunkData found));
            Assert.AreSame(first, found);
        }

        [Test]
        public void GetOrCreateChunk_SameSeedAndChunk_AlwaysGivesTheSamePlacements()
        {
            MapModule first = BuildFromRealContent();
            MapModule second = BuildFromRealContent();
            var coord = new ChunkCoord(12, 7);

            IReadOnlyList<ChunkPlacement> placementsA = first.GetOrCreateChunk(coord).Placements;
            IReadOnlyList<ChunkPlacement> placementsB = second.GetOrCreateChunk(coord).Placements;

            Assert.AreEqual(placementsA.Count, placementsB.Count);
            Assert.Greater(placementsA.Count, 0);

            for (int i = 0; i < placementsA.Count; i++)
            {
                Assert.AreEqual(placementsA[i].Kind, placementsB[i].Kind);
                Assert.AreEqual(placementsA[i].Cell, placementsB[i].Cell);
            }
        }

        [Test]
        public void GetOrCreateChunk_PlacesTheRequestedNumberOfTreesStonesAndGrubMounds()
        {
            MapModule map = BuildFromRealContent();
            ChunkData chunk = map.GetOrCreateChunk(new ChunkCoord(1, 1));

            Assert.AreEqual(60, chunk.Placements.Count(p => p.Kind == PlacementKind.Tree));
            Assert.AreEqual(5, chunk.Placements.Count(p => p.Kind == PlacementKind.Stone));
            Assert.AreEqual(2, chunk.Placements.Count(p => p.Kind == PlacementKind.GrubMound));
        }

        [Test]
        public void IsCellFree_ReturnsFalseOnlyForCellsAPlacementCovers()
        {
            MapModule map = BuildFromRealContent();
            ChunkData chunk = map.GetOrCreateChunk(new ChunkCoord(2, 2));

            var occupied = new HashSet<CellCoord>();
            foreach (ChunkPlacement placement in chunk.Placements)
            {
                int footprint = placement.Kind == PlacementKind.Stone ? 2 : 1;
                for (int dx = 0; dx < footprint; dx++)
                {
                    for (int dz = 0; dz < footprint; dz++)
                    {
                        occupied.Add(new CellCoord(placement.Cell.X + dx, placement.Cell.Z + dz));
                    }
                }
            }

            foreach (CellCoord cell in occupied)
            {
                Assert.IsFalse(map.IsCellFree(cell), $"Expected {cell} to be occupied.");
            }

            // The chunk's own origin corner is vanishingly unlikely to be covered by any of the handful of placements above.
            var chunkOriginCell = new CellCoord(2 * 256, 2 * 256);
            if (!occupied.Contains(chunkOriginCell))
            {
                Assert.IsTrue(map.IsCellFree(chunkOriginCell));
            }
        }

        [Test]
        public void SaveAndLoad_AnAlreadyCreatedChunk_KeepsTheSamePlacements()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules);
            var map = (MapModule)modules.First(m => m is MapModule);

            var coord = new ChunkCoord(5, 9);
            List<ChunkPlacement> before = map.GetOrCreateChunk(coord).Placements.ToList();
            Assert.Greater(before.Count, 0);

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 0 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules);
            var loadedMap = (MapModule)loadedModules.First(m => m is MapModule);

            List<ChunkPlacement> after = loadedMap.GetOrCreateChunk(coord).Placements.ToList();

            Assert.AreEqual(before.Count, after.Count);
            for (int i = 0; i < before.Count; i++)
            {
                Assert.AreEqual(before[i].Kind, after[i].Kind);
                Assert.AreEqual(before[i].Cell, after[i].Cell);
            }
        }

        /// <summary>R11: founding removes whatever a building's footprint overlaps, leaves everything else untouched, and the removal (not just the surviving placements' values) stays exactly as it was after a save and load.</summary>
        [Test]
        public void RemovePlacementsOverlapping_RemovesOnlyTheOverlappingPlacements_AndStaysRemovedAfterSaveAndLoad()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules);
            var map = (MapModule)modules.First(m => m is MapModule);

            var coord = new ChunkCoord(5, 9);
            List<ChunkPlacement> before = map.GetOrCreateChunk(coord).Placements.ToList();
            Assert.Greater(before.Count, 0);

            ChunkPlacement target = before[0];
            var min = new CellCoord(target.Cell.X - 1, target.Cell.Z - 1);
            var maxExclusive = new CellCoord(target.Cell.X + 2, target.Cell.Z + 2);

            map.RemovePlacementsOverlapping(min, maxExclusive);

            List<ChunkPlacement> afterRemoval = map.GetOrCreateChunk(coord).Placements.ToList();
            Assert.IsFalse(afterRemoval.Any(p => p.Cell == target.Cell && p.Kind == target.Kind), "The overlapping placement should be gone.");

            List<ChunkPlacement> expectedSurvivors = before.Where(p => !(p.Cell == target.Cell && p.Kind == target.Kind)).ToList();
            CollectionAssert.AreEquivalent(
                expectedSurvivors.Select(p => (p.Kind, p.Cell)),
                afterRemoval.Select(p => (p.Kind, p.Cell)),
                "Only the overlapping placement should have been removed.");

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 0 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules);
            var loadedMap = (MapModule)loadedModules.First(m => m is MapModule);

            List<ChunkPlacement> afterLoad = loadedMap.GetOrCreateChunk(coord).Placements.ToList();
            CollectionAssert.AreEquivalent(
                afterRemoval.Select(p => (p.Kind, p.Cell)),
                afterLoad.Select(p => (p.Kind, p.Cell)),
                "The removal should still hold after a save and load.");
        }

        [Test]
        public void Layout_SameSeedAndSettings_AlwaysGivesTheSameLayout()
        {
            MapModule first = BuildFromRealContent();
            MapModule second = BuildFromRealContent();

            Assert.AreEqual(first.Layout.CenterX, second.Layout.CenterX);
            Assert.AreEqual(first.Layout.CenterZ, second.Layout.CenterZ);

            for (int x = 0; x < 10240; x += 731)
            {
                for (int z = 0; z < 10240; z += 619)
                {
                    Assert.AreEqual(first.Layout.RegionAt(x, z), second.Layout.RegionAt(x, z), $"({x}, {z})");
                }
            }
        }

        [Test]
        public void Layout_FourSections_AreRoughlyEqualInArea()
        {
            MapModule map = BuildFromRealContent();
            var counts = new Dictionary<MapRegion, int>();
            int sampled = 0;

            for (double x = 5; x < map.WorldWidthMeters; x += 40)
            {
                for (double z = 5; z < map.WorldDepthMeters; z += 40)
                {
                    MapRegion region = map.Layout.RegionAt(x, z);
                    if (!region.IsBorder())
                    {
                        counts.TryGetValue(region, out int count);
                        counts[region] = count + 1;
                        sampled++;
                    }
                }
            }

            foreach (MapRegion section in new[] { MapRegion.Section1, MapRegion.Section2, MapRegion.Section3, MapRegion.Section4 })
            {
                Assert.IsTrue(counts.TryGetValue(section, out int count), $"Expected some samples to land in {section}.");
                double fraction = (double)count / sampled;
                Assert.Greater(fraction, 0.15, $"{section} is far smaller than a roughly equal quarter.");
                Assert.Less(fraction, 0.35, $"{section} is far bigger than a roughly equal quarter.");
            }
        }

        [Test]
        public void Layout_BorderTypes_AreWhereTheyShouldBe()
        {
            MapModule map = BuildFromRealContent();
            SectionLayout layout = map.Layout;
            double width = map.WorldWidthMeters;
            double depth = map.WorldDepthMeters;

            // Each strip spans the border's own arm's full length, so it catches that arm's band wherever its wander put it, regardless of the random seed.
            AssertBandExists(layout, MapRegion.BorderMountains, 0, depth - 50, width, depth, "top arm");
            AssertBandExists(layout, MapRegion.BorderMountains, width - 50, 0, width, depth, "right arm");
            AssertBandExists(layout, MapRegion.BorderRiver, 0, 0, width, 50, "bottom arm");
            AssertBandExists(layout, MapRegion.BorderBarrier, 0, 0, 50, depth, "left arm");

            // The outer cliff: right at a map corner, always far from either arm (an arm's center offset and wander together can never reach a corner - see the section settings' defaults against a 10240 m world).
            Assert.AreEqual(MapRegion.BorderCliff, layout.RegionAt(0.5, 0.5), "A map corner should be Cliff.");
            Assert.AreEqual(MapRegion.BorderCliff, layout.RegionAt(width - 0.5, depth - 0.5), "The opposite map corner should be Cliff.");
        }

        private static void AssertBandExists(SectionLayout layout, MapRegion expected, double minX, double minZ, double maxX, double maxZ, string label)
        {
            var bands = layout.BorderBandsInRect(minX, minZ, maxX, maxZ);
            Assert.IsTrue(bands.Any(b => b.Region == expected), $"Expected a {expected} band near the {label}.");
        }

        [Test]
        public void IsBorderCell_IsNeverFreeAndNeverHoldsAPlacement()
        {
            MapModule map = BuildFromRealContent();

            foreach (ChunkCoord coord in new[] { new ChunkCoord(0, 0), new ChunkCoord(5, 9), new ChunkCoord(20, 3), new ChunkCoord(40, 40) })
            {
                ChunkData chunk = map.GetOrCreateChunk(coord);
                foreach (ChunkPlacement placement in chunk.Placements)
                {
                    Assert.IsFalse(map.IsBorderCell(placement.Cell), $"Placement at {placement.Cell} in chunk {coord} should never be on a border cell.");
                }
            }

            // A cell guaranteed to sit inside the river band near the bottom edge - the midpoint of the exact clipped rectangle BorderBandsInRect itself reports there.
            var riverBand = map.Layout.BorderBandsInRect(0, 0, map.WorldWidthMeters, 50).First(b => b.Region == MapRegion.BorderRiver);
            CellCoord borderCell = map.WorldToCell((riverBand.MinX + riverBand.MaxX) / 2, (riverBand.MinZ + riverBand.MaxZ) / 2);
            Assert.IsTrue(map.IsBorderCell(borderCell));
            Assert.IsFalse(map.IsCellFree(borderCell));
        }

        [Test]
        public void ComputeSection1StartingPoint_IsInsideSection1AndAwayFromBorders()
        {
            MapModule map = BuildFromRealContent();
            (double x, double z) = map.ComputeSection1StartingPoint();

            Assert.AreEqual(MapRegion.Section1, map.Layout.RegionAt(x, z));
        }

        [Test]
        public void SaveAndLoad_KeepsTheExactSameLayout()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules);
            var map = (MapModule)modules.First(m => m is MapModule);

            double centerXBefore = map.Layout.CenterX;
            double centerZBefore = map.Layout.CenterZ;
            MapRegion regionBefore = map.Layout.RegionAt(map.WorldWidthMeters - 100, 100);

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 0 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules);
            var loadedMap = (MapModule)loadedModules.First(m => m is MapModule);

            Assert.AreEqual(centerXBefore, loadedMap.Layout.CenterX);
            Assert.AreEqual(centerZBefore, loadedMap.Layout.CenterZ);
            Assert.AreEqual(regionBefore, loadedMap.Layout.RegionAt(map.WorldWidthMeters - 100, 100));
        }

        [Test]
        public void GetOrCreateChunk_PlacementsNeverOverlap()
        {
            MapModule map = BuildFromRealContent();

            // Several chunks, to exercise more than one random draw.
            foreach (ChunkCoord coord in new[] { new ChunkCoord(0, 0), new ChunkCoord(5, 9), new ChunkCoord(20, 3) })
            {
                ChunkData chunk = map.GetOrCreateChunk(coord);
                var occupied = new HashSet<CellCoord>();

                foreach (ChunkPlacement placement in chunk.Placements)
                {
                    int footprint = placement.Kind == PlacementKind.Stone ? 2 : 1;
                    for (int dx = 0; dx < footprint; dx++)
                    {
                        for (int dz = 0; dz < footprint; dz++)
                        {
                            var cell = new CellCoord(placement.Cell.X + dx, placement.Cell.Z + dz);
                            Assert.IsTrue(occupied.Add(cell), $"Cell {cell} in chunk {coord} is covered by more than one placement.");
                        }
                    }
                }
            }
        }
    }
}
