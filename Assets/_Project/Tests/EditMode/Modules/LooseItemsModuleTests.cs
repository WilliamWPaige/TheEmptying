using System.IO;
using System.Linq;
using NUnit.Framework;
using TheEmptying.Core;
using TheEmptying.Core.Entities;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Startup;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.Ponds;
using TheEmptying.Modules.Zones;
using TheEmptying.Presentation;
using TheEmptying.Tests.EditMode.Startup;

namespace TheEmptying.Tests.EditMode.Modules
{
    /// <summary>R23/R24: loose item piles - dropping (merge-by-cell, never a pond, a building or inside a stockpile), picking up, and the save/load round trip.</summary>
    public class LooseItemsModuleTests
    {
        private static (Simulation Simulation, MapModule Map, BuildingsModule Buildings, PondsModule Ponds, ZonesModule Zones, LooseItemsModule LooseItems) BuildNewGame(TempCoreContentCopy core, ulong seed = 1)
        {
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(seed, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            return (
                simulation,
                (MapModule)modules.First(m => m is MapModule),
                (BuildingsModule)modules.First(m => m is BuildingsModule),
                (PondsModule)modules.First(m => m is PondsModule),
                (ZonesModule)modules.First(m => m is ZonesModule),
                (LooseItemsModule)modules.First(m => m is LooseItemsModule));
        }

        [Test]
        public void DropItem_PlacesANewPile_AtTheGivenCell_WhenItIsFree()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, _, _, _, LooseItemsModule looseItems) = BuildNewGame(core);

            CellCoord cell = map.WorldToCell(map.WorldWidthMeters * 0.1, map.WorldDepthMeters * 0.1);
            EntityId id = looseItems.DropItem("item.grub", 5, cell);

            Assert.IsTrue(looseItems.TryGetItem(id, out LooseItemState state));
            Assert.AreEqual("item.grub", state.ItemContentId);
            Assert.AreEqual(5, state.Amount);
            Assert.AreEqual(cell, state.Cell);
        }

        [Test]
        public void DropItem_OfTheSameItem_AtTheSameCell_MergesIntoOnePile()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, _, _, _, LooseItemsModule looseItems) = BuildNewGame(core);

            CellCoord cell = map.WorldToCell(map.WorldWidthMeters * 0.1, map.WorldDepthMeters * 0.1);
            EntityId first = looseItems.DropItem("item.grub", 5, cell);
            EntityId second = looseItems.DropItem("item.grub", 3, cell);

            Assert.AreEqual(first, second, "The second drop should merge into the first pile, not create a new one.");
            Assert.AreEqual(1, looseItems.Items.Count());
            Assert.IsTrue(looseItems.TryGetItem(first, out LooseItemState state));
            Assert.AreEqual(8, state.Amount);
        }

        [Test]
        public void DropItem_OfADifferentItem_AtAnOccupiedCell_UsesANeighboringFreeCellInstead()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, _, _, _, LooseItemsModule looseItems) = BuildNewGame(core);

            CellCoord cell = map.WorldToCell(map.WorldWidthMeters * 0.1, map.WorldDepthMeters * 0.1);
            EntityId grubId = looseItems.DropItem("item.grub", 5, cell);
            EntityId stickId = looseItems.DropItem("item.stick", 2, cell);

            Assert.AreNotEqual(grubId, stickId);
            Assert.IsTrue(looseItems.TryGetItem(grubId, out LooseItemState grubState));
            Assert.AreEqual(cell, grubState.Cell);
            Assert.AreEqual(5, grubState.Amount, "The existing pile must be untouched by a different item's drop.");

            Assert.IsTrue(looseItems.TryGetItem(stickId, out LooseItemState stickState));
            Assert.AreNotEqual(cell, stickState.Cell, "A different item must never land on a cell another item already occupies.");

            int distance = System.Math.Max(System.Math.Abs(stickState.Cell.X - cell.X), System.Math.Abs(stickState.Cell.Z - cell.Z));
            Assert.AreEqual(1, distance, "The nearest free cell from an occupied one should be an immediate neighbor.");
        }

        [Test]
        public void DropItem_NeverLandsInsideAStockpile_EvenWhenAskedToDropThere()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, _, _, ZonesModule zones, LooseItemsModule looseItems) = BuildNewGame(core);

            double centerX = map.WorldWidthMeters * 0.5;
            double centerZ = map.WorldDepthMeters * 0.5;
            CellCoord center = map.WorldToCell(centerX, centerZ);

            var stockpileCells = new System.Collections.Generic.HashSet<CellCoord>();
            for (int dx = 0; dx < 4; dx++)
            {
                for (int dz = 0; dz < 4; dz++)
                {
                    stockpileCells.Add(new CellCoord(center.X + dx, center.Z + dz));
                }
            }

            zones.CreateZone(ZonesModule.StockpileTypeId, "Stockpile Zone", "#3DA5D9", stockpileCells, ZonesModule.LayoutUniformId);

            CellCoord deepInsideStockpile = new CellCoord(center.X + 1, center.Z + 1);
            Assert.IsTrue(stockpileCells.Contains(deepInsideStockpile), "Sanity check: the drop point is inside the stockpile's painted cells.");

            EntityId id = looseItems.DropItem("item.grub", 4, deepInsideStockpile);

            Assert.IsTrue(looseItems.TryGetItem(id, out LooseItemState state));
            Assert.IsFalse(stockpileCells.Contains(state.Cell), "A dropped pile must never land inside a stockpile's painted cells.");
        }

        [Test]
        public void DropItem_NeverLandsInPondWaterOrInsideABuilding_EvenWhenAskedToDropThere()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, BuildingsModule buildings, PondsModule ponds, _, LooseItemsModule looseItems) = BuildNewGame(core);

            PondState pond = ponds.Ponds.First().Value;
            CellCoord pondCenterCell = map.WorldToCell(pond.CenterX, pond.CenterZ);
            EntityId grubId = looseItems.DropItem("item.grub", 4, pondCenterCell);
            Assert.IsTrue(looseItems.TryGetItem(grubId, out LooseItemState grubState));
            Assert.AreNotEqual(pondCenterCell, grubState.Cell, "A dropped pile must never land in pond water.");

            double keepCenterX = map.WorldWidthMeters * 0.5;
            double keepCenterZ = map.WorldDepthMeters * 0.5;
            buildings.PlaceBuilding(BuildingsModule.KeepContentId, keepCenterX, keepCenterZ, 12, 12);
            CellCoord insideKeep = map.WorldToCell(keepCenterX, keepCenterZ);
            EntityId stickId = looseItems.DropItem("item.stick", 2, insideKeep);
            Assert.IsTrue(looseItems.TryGetItem(stickId, out LooseItemState stickState));
            Assert.AreNotEqual(insideKeep, stickState.Cell, "A dropped pile must never land inside a building.");
        }

        [Test]
        public void RemoveAmount_RemovesUpToWhatIsThere_AndDestroysTheEntityOnceEmptied()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, _, _, _, LooseItemsModule looseItems) = BuildNewGame(core);

            CellCoord cell = map.WorldToCell(map.WorldWidthMeters * 0.1, map.WorldDepthMeters * 0.1);
            EntityId id = looseItems.DropItem("item.grub", 10, cell);

            int removed = looseItems.RemoveAmount(id, 4);
            Assert.AreEqual(4, removed);
            Assert.IsTrue(looseItems.TryGetItem(id, out LooseItemState state));
            Assert.AreEqual(6, state.Amount);

            int removedAll = looseItems.RemoveAmount(id, 100);
            Assert.AreEqual(6, removedAll, "Never removes more than what's actually stored.");
            Assert.IsFalse(looseItems.TryGetItem(id, out _), "An emptied pile should disappear entirely.");
        }

        [Test]
        public void SaveAndLoad_LooseItemsSurviveTheRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, _, _, _, LooseItemsModule looseItems) = BuildNewGame(core);

            CellCoord cellA = map.WorldToCell(map.WorldWidthMeters * 0.1, map.WorldDepthMeters * 0.1);
            CellCoord cellB = map.WorldToCell(map.WorldWidthMeters * 0.2, map.WorldDepthMeters * 0.2);
            looseItems.DropItem("item.grub", 7, cellA);
            looseItems.DropItem("item.stick", 3, cellB);

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 0 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var loadedLooseItems = (LooseItemsModule)loadedModules.First(m => m is LooseItemsModule);

            Assert.AreEqual(2, loadedLooseItems.Items.Count());
            Assert.IsTrue(loadedLooseItems.Items.Any(row => row.Value.ItemContentId == "item.grub" && row.Value.Amount == 7 && row.Value.Cell.Equals(cellA)));
            Assert.IsTrue(loadedLooseItems.Items.Any(row => row.Value.ItemContentId == "item.stick" && row.Value.Amount == 3 && row.Value.Cell.Equals(cellB)));
        }
    }
}
