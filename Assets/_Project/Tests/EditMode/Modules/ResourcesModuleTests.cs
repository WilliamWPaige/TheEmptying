using System.IO;
using System.Linq;
using NUnit.Framework;
using TheEmptying.Core;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Startup;
using TheEmptying.Modules.Resources;
using TheEmptying.Presentation;
using TheEmptying.Tests.EditMode.Startup;

namespace TheEmptying.Tests.EditMode.Modules
{
    /// <summary>R26: the found-items ledger itself - starts empty (the crown buys nothing), a find's Harvest toggle starts off, water's toggle can never be switched on, and the whole ledger survives a save and load round trip.</summary>
    public class ResourcesModuleTests
    {
        [Test]
        public void NewModule_StartsWithNothingFound_AndBuysNothing()
        {
            var resources = new ResourcesModule();

            Assert.IsEmpty(resources.FoundItems);
            Assert.IsFalse(resources.IsFound("item.stick"));
            Assert.IsFalse(resources.IsHarvestOn("item.stick"));
        }

        [Test]
        public void TryRecordFind_RecordsTheFinderAndTick_WithHarvestStartingOff_AndNeverRecordsTheSameItemTwice()
        {
            var resources = new ResourcesModule();

            Assert.IsTrue(resources.TryRecordFind("item.stick", "Mara", 100));
            Assert.IsTrue(resources.IsFound("item.stick"));
            Assert.IsTrue(resources.TryGetFound("item.stick", out FoundResourceEntry entry));
            Assert.AreEqual("Mara", entry.FinderName);
            Assert.AreEqual(100, entry.FoundTick);
            Assert.IsFalse(entry.HarvestOn, "The crown buys nothing until the player turns harvest on.");

            Assert.IsFalse(resources.TryRecordFind("item.stick", "Someone Else", 200), "The same item can only ever be found once.");
            Assert.IsTrue(resources.TryGetFound("item.stick", out FoundResourceEntry unchanged));
            Assert.AreEqual("Mara", unchanged.FinderName, "A later find must never overwrite who found it first.");
        }

        [Test]
        public void SetHarvestOn_TurnsItOnAndOff_ForAFoundItem_ButIsANoOpForOneNeverFound()
        {
            var resources = new ResourcesModule();
            resources.TryRecordFind("item.rock", "Mara", 1);

            resources.SetHarvestOn("item.rock", true);
            Assert.IsTrue(resources.IsHarvestOn("item.rock"));

            resources.SetHarvestOn("item.rock", false);
            Assert.IsFalse(resources.IsHarvestOn("item.rock"));

            resources.SetHarvestOn("item.flint", true);
            Assert.IsFalse(resources.IsHarvestOn("item.flint"), "An item that's never been found can't be toggled on.");
        }

        [Test]
        public void SetHarvestOn_NeverTurnsOnForWater_EvenOnceFound()
        {
            var resources = new ResourcesModule();
            resources.TryRecordFind(ResourcesModule.WaterItemId, "Mara", 1);

            resources.SetHarvestOn(ResourcesModule.WaterItemId, true);

            Assert.IsFalse(resources.IsHarvestOn(ResourcesModule.WaterItemId), "Water's Harvest toggle can never be switched on - nobody carries it yet.");
        }

        [Test]
        public void SaveAndLoad_FoundResourcesAndTheirToggles_SurviveTheRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var resourcesBefore = (ResourcesModule)modules.First(m => m is ResourcesModule);

            resourcesBefore.TryRecordFind("item.stick", "Mara", 500);
            resourcesBefore.TryRecordFind("item.rock", "Pell", 900);
            resourcesBefore.TryRecordFind("item.flint", "Pell", 900);
            resourcesBefore.SetHarvestOn("item.stick", true);

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 0 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var resourcesAfter = (ResourcesModule)loadedModules.First(m => m is ResourcesModule);

            foreach (string itemId in new[] { "item.stick", "item.rock", "item.flint" })
            {
                Assert.IsTrue(resourcesAfter.TryGetFound(itemId, out FoundResourceEntry afterEntry), $"'{itemId}' did not survive the round trip.");
                Assert.IsTrue(resourcesBefore.TryGetFound(itemId, out FoundResourceEntry beforeEntry));
                Assert.AreEqual(beforeEntry.FinderName, afterEntry.FinderName);
                Assert.AreEqual(beforeEntry.FoundTick, afterEntry.FoundTick);
                Assert.AreEqual(beforeEntry.HarvestOn, afterEntry.HarvestOn);
            }
        }
    }
}
