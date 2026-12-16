using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TheEmptying.Core;
using TheEmptying.Core.Entities;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Startup;
using TheEmptying.Core.Timekeeping;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.Jobs;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.People;
using TheEmptying.Modules.Resources;
using TheEmptying.Modules.Zones;
using TheEmptying.Presentation;
using TheEmptying.Tests.EditMode.Startup;

namespace TheEmptying.Tests.EditMode.Modules
{
    /// <summary>
    /// R27: crown jobs - availability, filling by qualification and likes,
    /// empty slots when nobody qualifies, lowering a count (most recently
    /// hired leave first, after finishing their carry), the Forager
    /// priority list and rank swapping, wages, debt and the game-over
    /// threshold, and the save/load round trip.
    /// </summary>
    public class JobsModuleTests
    {
        private static (Simulation Simulation, MapModule Map, BuildingsModule Buildings, PeopleModule People, ZonesModule Zones, ResourcesModule Resources, JobsModule Jobs) BuildNewGame(TempCoreContentCopy core, ulong seed = 1)
        {
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(seed, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            return (
                simulation,
                (MapModule)modules.First(m => m is MapModule),
                (BuildingsModule)modules.First(m => m is BuildingsModule),
                (PeopleModule)modules.First(m => m is PeopleModule),
                (ZonesModule)modules.First(m => m is ZonesModule),
                (ResourcesModule)modules.First(m => m is ResourcesModule),
                (JobsModule)modules.First(m => m is JobsModule));
        }

        private static HashSet<CellCoord> RectCells(MapModule map, double centerX, double centerZ, double sideA, double sideB)
        {
            double cellSize = map.CellSizeMeters;
            CellCoord center = map.WorldToCell(centerX, centerZ);
            int halfW = System.Math.Max(1, (int)System.Math.Round(sideA / cellSize / 2.0));
            int halfD = System.Math.Max(1, (int)System.Math.Round(sideB / cellSize / 2.0));

            var cells = new HashSet<CellCoord>();
            for (int dx = -halfW; dx < halfW; dx++)
            {
                for (int dz = -halfD; dz < halfD; dz++)
                {
                    cells.Add(new CellCoord(center.X + dx, center.Z + dz));
                }
            }

            return cells;
        }

        private static EntityId PlaceStockpile(ZonesModule zones, MapModule map, double centerX, double centerZ, double sideA, double sideB)
        {
            return zones.CreateZone(ZonesModule.StockpileTypeId, "Stockpile", "#808080", RectCells(map, centerX, centerZ, sideA, sideB), ZonesModule.LayoutUniformId);
        }

        private static EntityId FoundKingdom(MapModule map, BuildingsModule buildings, PeopleModule people)
        {
            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            EntityId keepId = buildings.PlaceBuilding(BuildingsModule.KeepContentId, centerX, centerZ, 12, 12);
            people.SpawnFoundersInside(keepId);
            return keepId;
        }

        [Test]
        public void IsAvailable_ScoutAlwaysTrue_ForagerOnlyAfterANoToolFind_HaulerOnlyAfterAStockpile()
        {
            using var core = new TempCoreContentCopy();
            (Simulation _, MapModule map, BuildingsModule _, PeopleModule _, ZonesModule zones, ResourcesModule resources, JobsModule jobs) = BuildNewGame(core);

            Assert.IsTrue(jobs.IsAvailable(JobKind.Scout));
            Assert.IsFalse(jobs.IsAvailable(JobKind.Forager), "Nothing's been found yet.");
            Assert.IsFalse(jobs.IsAvailable(JobKind.Hauler), "No stockpile exists yet.");

            resources.TryRecordFind("item.stick", "Mara", 0);
            Assert.IsTrue(jobs.IsAvailable(JobKind.Forager), "A no-tool item (sticks) has been found.");

            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceStockpile(zones, map, homeX, homeZ, 8, 8);
            Assert.IsTrue(jobs.IsAvailable(JobKind.Hauler), "A stockpile now exists.");
        }

        [Test]
        public void FillOpenSlots_LeavesSlotsEmpty_WhenNobodyQualifies()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people, ZonesModule zones, ResourcesModule _, JobsModule jobs) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceStockpile(zones, map, homeX, homeZ, 8, 8);

            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                if (!person.DislikedSkillIds.Contains(PeopleModule.HaulingSkillId))
                {
                    person.DislikedSkillIds.Add(PeopleModule.HaulingSkillId);
                }
            }

            jobs.SetWanted(JobKind.Hauler, 5);
            simulation.Step();

            Assert.AreEqual(0, jobs.GetHolders(JobKind.Hauler).Count, "Nobody qualifies (everyone dislikes hauling), so every slot must stay empty.");
        }

        [Test]
        public void FillOpenSlots_OnlyHiresPeopleWhoDontDislikeTheWork()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people, ZonesModule zones, ResourcesModule _, JobsModule jobs) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceStockpile(zones, map, homeX, homeZ, 8, 8);
            jobs.SetWanted(JobKind.Scout, 0);

            List<EntityId> eligible = people.People.Where(r => r.Value.Role == PersonRole.Founder || r.Value.Role == PersonRole.Commoner).Select(r => r.Key).ToList();
            Assert.Greater(eligible.Count, 1, "Sanity check: need at least two eligible people for this test.");

            EntityId disqualifiedId = eligible[0];
            people.TryGetPerson(disqualifiedId, out PersonState disqualified);
            if (!disqualified.DislikedSkillIds.Contains(PeopleModule.HaulingSkillId))
            {
                disqualified.DislikedSkillIds.Add(PeopleModule.HaulingSkillId);
            }

            jobs.SetWanted(JobKind.Hauler, eligible.Count);
            simulation.Step();

            Assert.AreEqual(JobKind.Hauler, jobs.GetJobOf(eligible[1]), "An eligible person who doesn't dislike hauling should have been hired.");
            Assert.IsNull(jobs.GetJobOf(disqualifiedId), "Someone who dislikes hauling must never be hired as a Hauler.");
        }

        [Test]
        public void FillOpenSlots_PrefersSomeoneWhoLikesTheWork_OverAnEarlierNeutralCandidate()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people, ZonesModule zones, ResourcesModule _, JobsModule jobs) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceStockpile(zones, map, homeX, homeZ, 8, 8);
            jobs.SetWanted(JobKind.Scout, 0);

            List<EntityId> eligible = people.People
                .Where(r => r.Value.Role == PersonRole.Founder || r.Value.Role == PersonRole.Commoner)
                .OrderBy(r => r.Key.Index)
                .Select(r => r.Key)
                .ToList();
            Assert.Greater(eligible.Count, 1, "Sanity check: need at least two eligible people for this test.");

            EntityId earlierNeutralId = eligible[0];
            EntityId laterLikerId = eligible[1];

            people.TryGetPerson(earlierNeutralId, out PersonState earlierNeutral);
            earlierNeutral.DislikedSkillIds.Remove(PeopleModule.HaulingSkillId);
            earlierNeutral.LikedSkillIds.Remove(PeopleModule.HaulingSkillId);

            people.TryGetPerson(laterLikerId, out PersonState laterLiker);
            laterLiker.DislikedSkillIds.Remove(PeopleModule.HaulingSkillId);
            if (!laterLiker.LikedSkillIds.Contains(PeopleModule.HaulingSkillId))
            {
                laterLiker.LikedSkillIds.Add(PeopleModule.HaulingSkillId);
            }

            jobs.SetWanted(JobKind.Hauler, 1);
            simulation.Step();

            Assert.AreEqual(JobKind.Hauler, jobs.GetJobOf(laterLikerId), "Someone who likes hauling should win the one open slot over an earlier, merely-neutral candidate.");
            Assert.IsNull(jobs.GetJobOf(earlierNeutralId));
        }

        [Test]
        public void SetWanted_Lowering_RemovesTheMostRecentHire_OnlyAfterTheyFinishCarrying()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people, ZonesModule zones, ResourcesModule _, JobsModule jobs) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceStockpile(zones, map, homeX, homeZ, 8, 8);
            jobs.SetWanted(JobKind.Scout, 0);

            jobs.SetWanted(JobKind.Hauler, 2);
            simulation.Step();
            Assert.AreEqual(2, jobs.GetHolders(JobKind.Hauler).Count, "Sanity check: both slots should have filled.");

            EntityId mostRecentId = jobs.GetHolders(JobKind.Hauler)[1];
            people.TryGetPerson(mostRecentId, out PersonState mostRecent);
            mostRecent.AddCarried("item.stick", 1);

            jobs.SetWanted(JobKind.Hauler, 1);
            simulation.Step();

            Assert.AreEqual(2, jobs.GetHolders(JobKind.Hauler).Count, "Still carrying - the most recent hire must not leave mid-carry.");
            Assert.AreEqual(JobKind.Hauler, jobs.GetJobOf(mostRecentId));

            mostRecent.RemoveCarried("item.stick", 1);
            simulation.Step();

            Assert.AreEqual(1, jobs.GetHolders(JobKind.Hauler).Count, "No longer carrying anything - the most recent hire should now leave.");
            Assert.IsNull(jobs.GetJobOf(mostRecentId));
        }

        [Test]
        public void SetForagerRank_SwapsWithWhoeverHeldThatRank()
        {
            using var core = new TempCoreContentCopy();
            (Simulation _, MapModule _, BuildingsModule _, PeopleModule _, ZonesModule _, ResourcesModule resources, JobsModule jobs) = BuildNewGame(core);

            resources.TryRecordFind("item.stick", "Mara", 0);
            resources.TryRecordFind("item.rock", "Mara", 1);
            resources.TryRecordFind("item.grub", "Mara", 2);

            CollectionAssert.AreEqual(new[] { "item.stick", "item.rock", "item.grub" }, jobs.GetForagerPriorityList());

            jobs.SetForagerRank("item.grub", 1);

            CollectionAssert.AreEqual(new[] { "item.grub", "item.rock", "item.stick" }, jobs.GetForagerPriorityList());
        }

        [Test]
        public void PayWages_AtMidnight_PaysEveryHolder_FromTreasuryToWallet_WithAHistoryNote()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people, ZonesModule zones, ResourcesModule _, JobsModule jobs) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceStockpile(zones, map, homeX, homeZ, 8, 8);
            jobs.SetWanted(JobKind.Scout, 0);

            jobs.SetWanted(JobKind.Hauler, 1);
            simulation.Step();
            EntityId haulerId = jobs.GetHolders(JobKind.Hauler)[0];
            people.TryGetPerson(haulerId, out PersonState hauler);

            int wageTenthCopper = (int)System.Math.Round(jobs.WageCopperPerDay * 10.0);
            int treasuryBefore = people.TreasuryTenthCopper;
            int walletBefore = hauler.WalletTenthCopper;

            for (long i = 0; i < CalendarConstants.TicksPerDay; i++)
            {
                simulation.Step();
            }

            Assert.AreEqual(treasuryBefore - wageTenthCopper, people.TreasuryTenthCopper, "Exactly one day's wage should have left the treasury.");
            Assert.AreEqual(walletBefore + wageTenthCopper, hauler.WalletTenthCopper, "Exactly one day's wage should have reached the worker's wallet.");
            Assert.IsTrue(hauler.Notes.Any(n => n.Text.StartsWith("Wage:")), "A history note should record the wage payment.");
        }

        [Test]
        public void PayWages_WhenTheTreasuryCannotPay_BecomesDebt_AndIsRepaidFirstOnceFundsReturn()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people, ZonesModule zones, ResourcesModule _, JobsModule jobs) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceStockpile(zones, map, homeX, homeZ, 8, 8);
            jobs.SetWanted(JobKind.Scout, 0);

            jobs.SetWanted(JobKind.Hauler, 1);
            simulation.Step();
            EntityId haulerId = jobs.GetHolders(JobKind.Hauler)[0];
            people.TryGetPerson(haulerId, out PersonState hauler);

            int wageTenthCopper = (int)System.Math.Round(jobs.WageCopperPerDay * 10.0);
            people.SetTreasuryTenthCopper(0);
            int walletBefore = hauler.WalletTenthCopper;

            for (long i = 0; i < CalendarConstants.TicksPerDay; i++)
            {
                simulation.Step();
            }

            Assert.AreEqual(wageTenthCopper, jobs.TotalDebtTenthCopper, "An unpaid wage must become crown debt.");
            Assert.AreEqual(walletBefore, hauler.WalletTenthCopper, "Nobody is paid while it's only a debt.");
            Assert.AreEqual(0, people.TreasuryTenthCopper);

            // Funds return - the old debt should be repaid before today's new wage.
            people.SetTreasuryTenthCopper(wageTenthCopper * 10);

            for (long i = 0; i < CalendarConstants.TicksPerDay; i++)
            {
                simulation.Step();
            }

            Assert.AreEqual(0, jobs.TotalDebtTenthCopper, "The old debt should have been repaid.");
            Assert.AreEqual(walletBefore + wageTenthCopper * 2, hauler.WalletTenthCopper, "The repaid debt plus the new day's wage should both have reached the wallet.");
        }

        [Test]
        public void CheatAddDebt_FiresGameOverExactlyOnce_AtTheConfiguredThreshold()
        {
            using var core = new TempCoreContentCopy();
            (Simulation _, MapModule _, BuildingsModule _, PeopleModule _, ZonesModule _, ResourcesModule _, JobsModule jobs) = BuildNewGame(core);

            int fireCount = 0;
            jobs.GameOverDebtReached += () => fireCount++;

            jobs.CheatAddDebt(9990);
            Assert.IsFalse(jobs.IsGameOver);
            Assert.AreEqual(0, fireCount);

            jobs.CheatAddDebt(10);
            Assert.IsTrue(jobs.IsGameOver);
            Assert.AreEqual(1, fireCount);

            jobs.CheatAddDebt(100);
            Assert.AreEqual(1, fireCount, "Game over must only ever fire once.");
        }

        [Test]
        public void SaveAndLoad_JobsState_SurvivesTheRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people, ZonesModule zones, ResourcesModule resources, JobsModule jobs) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceStockpile(zones, map, homeX, homeZ, 8, 8);

            resources.TryRecordFind("item.stick", "Mara", 0);
            resources.TryRecordFind("item.grub", "Mara", 1);
            jobs.SetForagerRank("item.grub", 1);

            jobs.SetWanted(JobKind.Hauler, 1);
            simulation.Step();
            EntityId haulerId = jobs.GetHolders(JobKind.Hauler)[0];
            jobs.CheatAddDebt(250);

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 0 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var jobsAfter = (JobsModule)loadedModules.First(m => m is JobsModule);

            Assert.AreEqual(1, jobsAfter.GetWanted(JobKind.Hauler));
            Assert.AreEqual(JobKind.Hauler, jobsAfter.GetJobOf(haulerId));
            CollectionAssert.AreEqual(new[] { "item.grub", "item.stick" }, jobsAfter.GetForagerPriorityList());
            Assert.AreEqual(250, jobsAfter.TotalDebtTenthCopper);
        }

        /// <summary>R27: an old save never wrote a Jobs section at all, so Read is never called for it - Initialize's own defaults (Scout wanted from its setting, others 0, no debt) are exactly what such a save ends up with, and the Forager list is still built from whatever Resources already had found.</summary>
        [Test]
        public void OldSaveWithNoJobsSectionAtAll_StartsWithDefaults()
        {
            using var core = new TempCoreContentCopy();
            (Simulation _, MapModule _, BuildingsModule _, PeopleModule _, ZonesModule _, ResourcesModule resources, JobsModule jobs) = BuildNewGame(core);

            // Simulates what an old save's Resources section would restore, before Jobs is ever asked anything - Initialize already ran with Resources still empty, so this proves the Forager list is still built correctly after the fact.
            resources.TryRecordFind("item.stick", "Mara", 0);

            Assert.AreEqual(1, jobs.GetWanted(JobKind.Scout));
            Assert.AreEqual(0, jobs.GetWanted(JobKind.Forager));
            Assert.AreEqual(0, jobs.GetWanted(JobKind.Hauler));
            Assert.AreEqual(0, jobs.TotalDebtTenthCopper);
            Assert.IsFalse(jobs.IsGameOver);
            CollectionAssert.AreEqual(new[] { "item.stick" }, jobs.GetForagerPriorityList());
        }
    }
}
