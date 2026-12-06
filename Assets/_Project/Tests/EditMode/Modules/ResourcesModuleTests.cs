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
    /// <summary>R26: the found-items ledger itself - starts empty, and survives a save and load round trip. R27: the per-item Harvest toggle this module used to carry is retired; an old (version 1) save's toggle bool is read and discarded.</summary>
    public class ResourcesModuleTests
    {
        [Test]
        public void NewModule_StartsWithNothingFound()
        {
            var resources = new ResourcesModule();

            Assert.IsEmpty(resources.FoundItems);
            Assert.IsFalse(resources.IsFound("item.stick"));
        }

        [Test]
        public void TryRecordFind_RecordsTheFinderAndTick_AndNeverRecordsTheSameItemTwice()
        {
            var resources = new ResourcesModule();

            Assert.IsTrue(resources.TryRecordFind("item.stick", "Mara", 100));
            Assert.IsTrue(resources.IsFound("item.stick"));
            Assert.IsTrue(resources.TryGetFound("item.stick", out FoundResourceEntry entry));
            Assert.AreEqual("Mara", entry.FinderName);
            Assert.AreEqual(100, entry.FoundTick);

            Assert.IsFalse(resources.TryRecordFind("item.stick", "Someone Else", 200), "The same item can only ever be found once.");
            Assert.IsTrue(resources.TryGetFound("item.stick", out FoundResourceEntry unchanged));
            Assert.AreEqual("Mara", unchanged.FinderName, "A later find must never overwrite who found it first.");
        }

        [Test]
        public void SaveAndLoad_FoundResources_SurviveTheRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var resourcesBefore = (ResourcesModule)modules.First(m => m is ResourcesModule);

            resourcesBefore.TryRecordFind("item.stick", "Mara", 500);
            resourcesBefore.TryRecordFind("item.rock", "Pell", 900);
            resourcesBefore.TryRecordFind("item.flint", "Pell", 900);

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
            }
        }

        /// <summary>R27: a save written before the Harvest toggle was retired (section version 1) still loads - its extra per-item bool is read and discarded.</summary>
        [Test]
        public void Read_OldSaveAtVersion1WithTheRetiredHarvestToggleBool_StillLoads()
        {
            var resources = new ResourcesModule();

            using var stream = new MemoryStream();
            var writer = new SaveWriter(stream);
            writer.WriteInt(1); // one found item
            writer.WriteString("item.stick");
            writer.WriteString("Mara");
            writer.WriteLong(500);
            writer.WriteBool(true); // the old Harvest toggle - must be read and discarded, never surfacing anywhere.

            stream.Position = 0;
            resources.Read(new SaveReader(stream), savedVersion: 1);

            Assert.IsTrue(resources.TryGetFound("item.stick", out FoundResourceEntry entry));
            Assert.AreEqual("Mara", entry.FinderName);
            Assert.AreEqual(500, entry.FoundTick);
        }
    }
}
