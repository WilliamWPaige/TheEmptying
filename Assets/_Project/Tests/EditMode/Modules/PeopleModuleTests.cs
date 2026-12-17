using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TheEmptying.Core;
using TheEmptying.Core.Content;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Entities;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Startup;
using TheEmptying.Core.Timekeeping;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.Jobs;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.People;
using TheEmptying.Modules.Ponds;
using TheEmptying.Modules.Resources;
using TheEmptying.Modules.Zones;
using TheEmptying.Presentation;
using TheEmptying.Tests.EditMode.Startup;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Tests.EditMode.Modules
{
    /// <summary>
    /// R7/R11: founder placement (now inside the keep, one at a time out
    /// the door, instead of spread on the map at new-game time). R8:
    /// identity and stats - deterministic by world seed, in range per
    /// role, exactly one Monarch and one Advisor, and the save/load round
    /// trip. R10: the action/movement settings' defaults, that the same
    /// seed gives the same action choices, and that action state
    /// (including history) survives a save and load round trip - all
    /// against the real shipped content.
    /// </summary>
    public class PeopleModuleTests
    {
        private static readonly string[] CoreTradeSkillIds =
        {
            "skill.logging", "skill.quarrying", "skill.farming", "skill.foraging", "skill.hauling", "skill.construction"
        };

        private static (Simulation Simulation, MapModule Map, BuildingsModule Buildings, PeopleModule People) BuildNewGame(TempCoreContentCopy core, ulong seed = 1)
        {
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(seed, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            return (
                simulation,
                (MapModule)modules.First(m => m is MapModule),
                (BuildingsModule)modules.First(m => m is BuildingsModule),
                (PeopleModule)modules.First(m => m is PeopleModule));
        }

        /// <summary>R18b: a simple rectangular blob of cells, for tests that just need a working zone of roughly this size - not testing zone shape itself.</summary>
        private static HashSet<CellCoord> RectCells(MapModule map, double centerX, double centerZ, double sideA, double sideB)
        {
            double cellSize = map.CellSizeMeters;
            CellCoord center = map.WorldToCell(centerX, centerZ);
            int halfW = Math.Max(1, (int)Math.Round(sideA / cellSize / 2.0));
            int halfD = Math.Max(1, (int)Math.Round(sideB / cellSize / 2.0));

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

        private static EntityId PlaceZone(ZonesModule zones, MapModule map, string zoneTypeId, double centerX, double centerZ, double sideA, double sideB)
        {
            // Uniform, not the default Natural: a plain grid gives these tests a predictable, non-random stack spot layout.
            return zones.CreateZone(zoneTypeId, zoneTypeId + " Zone", "#808080", RectCells(map, centerX, centerZ, sideA, sideB), ZonesModule.LayoutUniformId);
        }

        /// <summary>Places the keep at section 1's own deep point and spawns the starting group (Monarch and founders waiting inside, Commoners appearing outside) - the same sequence the founding popup's Yes triggers.</summary>
        private static EntityId FoundKingdom(MapModule map, BuildingsModule buildings, PeopleModule people)
        {
            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            EntityId keepId = buildings.PlaceBuilding(BuildingsModule.KeepContentId, centerX, centerZ, 12, 12);
            people.SpawnFoundersInside(keepId);
            return keepId;
        }

        /// <summary>Steps the simulation until nobody is left waiting inside a building, or maxTicks is reached.</summary>
        private static void RunUntilEveryoneHasLeftTheKeep(Simulation simulation, PeopleModule people, int maxTicks = 5000)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                if (people.People.All(r => r.Value.CurrentAction.Kind != ActionKind.InsideBuilding))
                {
                    return;
                }

                simulation.Step();
            }

            Assert.Fail("Not everyone left the keep within the tick budget.");
        }

        [Test]
        public void NewGame_StartsWithNoPeople()
        {
            using var core = new TempCoreContentCopy();
            (_, _, _, PeopleModule people) = BuildNewGame(core);

            Assert.AreEqual(0, people.People.Count());
        }

        /// <summary>R16: the Monarch and founders (Advisor included) wait inside the keep; the Commoners appear outside, already Idle, at the same moment.</summary>
        [Test]
        public void Founding_SpawnsTheConfiguredGroup_FoundersWaitInside_CommonersAppearOutside()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            EntityId keepId = FoundKingdom(map, buildings, people);

            Assert.AreEqual(9, people.People.Count());

            List<PersonState> all = people.People.Select(r => r.Value).ToList();
            List<PersonState> insideGroup = all.Where(p => p.Role != PersonRole.Commoner).ToList();
            List<PersonState> commoners = all.Where(p => p.Role == PersonRole.Commoner).ToList();

            Assert.AreEqual(5, insideGroup.Count, "Monarch + 4 founders (one the Advisor) = 5.");
            Assert.AreEqual(4, commoners.Count);

            foreach (PersonState person in insideGroup)
            {
                Assert.AreEqual(ActionKind.InsideBuilding, person.CurrentAction.Kind);
                Assert.AreEqual(keepId, person.CurrentAction.BuildingId);
                Assert.AreEqual("Waiting to head out.", person.CurrentAction.Thought);
            }

            Assert.AreEqual(5, people.GetPeopleInside(keepId).Count());

            foreach (PersonState commoner in commoners)
            {
                Assert.AreNotEqual(ActionKind.InsideBuilding, commoner.CurrentAction.Kind, "Commoners appear already outside, not waiting in the keep.");
                Assert.IsFalse(commoner.HomeBuildingId.HasValue, "Commoners have no home.");
            }
        }

        [Test]
        public void AfterEveryoneLeavesTheKeep_EveryFounder_IsOnAFreeCell()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            foreach (KeyValuePair<EntityId, PersonState> row in people.People)
            {
                CellCoord cell = map.WorldToCell(row.Value.WorldX, row.Value.WorldZ);
                Assert.IsTrue(map.IsCellFree(cell), $"Founder at {cell} is not on a free cell (a tree, stone or mound covers it).");
            }
        }

        /// <summary>
        /// Checked against ReservedCell, not instantaneous WorldX/WorldZ -
        /// "walking people may pass through each other" (R10) means two
        /// people's exact positions can coincide for a moment while one is
        /// mid-step and the other has just arrived or just set off; the
        /// real "no stacking" guarantee is that no two people ever hold
        /// the same reservation at once.
        /// </summary>
        [Test]
        public void AfterEveryoneLeavesTheKeep_NoTwoPeopleEverHoldTheSameReservedCell()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            for (int i = 0; i < 500; i++)
            {
                simulation.Step();

                // R26a: a home sleeper nominally "reserves" their home's door cell while asleep inside, same as InsideBuilding - several can share that value without it being a real collision, so both are excluded here.
                List<CellCoord> reserved = people.People
                    .Where(row => row.Value.CurrentAction.Kind != ActionKind.InsideBuilding && row.Value.CurrentAction.Kind != ActionKind.SleepingInside)
                    .Select(row => row.Value.ReservedCell).ToList();
                for (int a = 0; a < reserved.Count; a++)
                {
                    for (int b = a + 1; b < reserved.Count; b++)
                    {
                        Assert.AreNotEqual(reserved[a], reserved[b], $"tick {i}: two people both reserve {reserved[a]}.");
                    }
                }
            }
        }

        /// <summary>R16: founding makes exactly 1 Monarch, 1 Advisor, 3 other Founders and 4 Commoners.</summary>
        [Test]
        public void Founding_HasExactlyOneMonarchOneAdvisorThreeFoundersAndFourCommoners()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            List<PersonState> all = people.People.Select(r => r.Value).ToList();

            Assert.AreEqual(1, all.Count(p => p.Role == PersonRole.Monarch));
            Assert.AreEqual(1, all.Count(p => p.Role == PersonRole.Advisor));
            Assert.AreEqual(3, all.Count(p => p.Role == PersonRole.Founder));
            Assert.AreEqual(4, all.Count(p => p.Role == PersonRole.Commoner));
        }

        [Test]
        public void Founding_EveryRoll_IsInsideItsRoleRange()
        {
            using var core = new TempCoreContentCopy();
            (_, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                bool isMonarch = person.Role == PersonRole.Monarch;
                bool isCommoner = person.Role == PersonRole.Commoner;

                if (isCommoner)
                {
                    Assert.That(person.AgeYears, Is.InRange(18, 45), "Commoner age out of range.");
                }
                else
                {
                    Assert.That(person.AgeYears, isMonarch ? Is.InRange(25, 50) : Is.InRange(20, 40), $"{person.Role} age out of range.");
                }

                foreach (KeyValuePair<string, int> kvp in person.Attributes)
                {
                    (int Lower, int Upper) expected = isMonarch || isCommoner ? (6, 14) : (10, 16);
                    Assert.That(kvp.Value, Is.InRange(expected.Lower, expected.Upper), $"{person.Role} attribute {kvp.Key} out of range.");
                }

                if (isMonarch)
                {
                    foreach (KeyValuePair<string, int> kvp in person.Skills)
                    {
                        bool isLeadershipOrSpeech = kvp.Key == "skill.leadership" || kvp.Key == "skill.speech";
                        Assert.That(kvp.Value, isLeadershipOrSpeech ? Is.InRange(8, 14) : Is.InRange(1, 6), $"Monarch skill {kvp.Key} out of range.");
                    }

                    Assert.IsEmpty(person.SpecialtySkillId);
                }
                else if (isCommoner)
                {
                    Assert.IsNotEmpty(person.SpecialtySkillId, "A Commoner's trade skill must be set.");

                    foreach (KeyValuePair<string, int> kvp in person.Skills)
                    {
                        Assert.That(kvp.Value, kvp.Key == person.SpecialtySkillId ? Is.InRange(11, 15) : Is.InRange(3, 10), $"Commoner skill {kvp.Key} out of range.");
                    }

                    Assert.That(person.WalletTenthCopper, Is.InRange(200, 1000), "Commoner wallet (in tenth-copper) out of the 20-100 copper range.");
                    Assert.IsFalse(person.HomeBuildingId.HasValue, "Commoners have no home.");
                }
                else
                {
                    Assert.IsNotEmpty(person.SpecialtySkillId);
                    Assert.IsFalse(CoreTradeSkillIds.Contains(person.SpecialtySkillId), "The specialty must not be a core trade.");

                    foreach (KeyValuePair<string, int> kvp in person.Skills)
                    {
                        if (CoreTradeSkillIds.Contains(kvp.Key))
                        {
                            Assert.That(kvp.Value, Is.InRange(14, 18), $"{person.Role} core trade {kvp.Key} out of range.");
                        }
                        else if (kvp.Key == person.SpecialtySkillId)
                        {
                            Assert.That(kvp.Value, Is.InRange(19, 20), $"{person.Role} specialty {kvp.Key} out of range.");
                        }
                        else
                        {
                            Assert.That(kvp.Value, Is.InRange(5, 12), $"{person.Role} other skill {kvp.Key} out of range.");
                        }
                    }
                }
            }
        }

        [Test]
        public void Founding_SameSeed_GivesTheSamePeopleAndStats()
        {
            using var coreA = new TempCoreContentCopy();
            using var coreB = new TempCoreContentCopy();

            (_, MapModule mapA, BuildingsModule buildingsA, PeopleModule peopleA) = BuildNewGame(coreA, 42);
            (_, MapModule mapB, BuildingsModule buildingsB, PeopleModule peopleB) = BuildNewGame(coreB, 42);
            FoundKingdom(mapA, buildingsA, peopleA);
            FoundKingdom(mapB, buildingsB, peopleB);

            List<PersonState> listA = peopleA.People.Select(r => r.Value).ToList();
            List<PersonState> listB = peopleB.People.Select(r => r.Value).ToList();

            Assert.AreEqual(listA.Count, listB.Count);
            for (int i = 0; i < listA.Count; i++)
            {
                AssertSameState(listA[i], listB[i]);
            }
        }

        [Test]
        public void Founding_SameSeed_GivesTheSameFirstActionChoices()
        {
            using var coreA = new TempCoreContentCopy();
            using var coreB = new TempCoreContentCopy();

            (Simulation simA, MapModule mapA, BuildingsModule buildingsA, PeopleModule peopleA) = BuildNewGame(coreA, 7);
            (Simulation simB, MapModule mapB, BuildingsModule buildingsB, PeopleModule peopleB) = BuildNewGame(coreB, 7);
            FoundKingdom(mapA, buildingsA, peopleA);
            FoundKingdom(mapB, buildingsB, peopleB);

            for (int i = 0; i < 2000; i++)
            {
                simA.Step();
                simB.Step();
            }

            List<PersonState> listA = peopleA.People.Select(r => r.Value).ToList();
            List<PersonState> listB = peopleB.People.Select(r => r.Value).ToList();

            Assert.AreEqual(listA.Count, listB.Count);
            Assert.Greater(listA.Count, 0);

            for (int i = 0; i < listA.Count; i++)
            {
                AssertSameActionState(listA[i], listB[i]);
            }
        }

        /// <summary>R13: nobody likes and dislikes the same skill, and placeholder counts (2 liked, 1 disliked) are rolled for everyone.</summary>
        [Test]
        public void Founding_LikesAndDislikes_NeverOverlap_AndMatchThePlaceholderCounts()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            int likedCount = (int)simulation.Settings.Get(PeopleModule.LikedWorkCountSettingId);
            int dislikedCount = (int)simulation.Settings.Get(PeopleModule.DislikedWorkCountSettingId);

            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                Assert.AreEqual(likedCount, person.LikedSkillIds.Count);
                Assert.AreEqual(dislikedCount, person.DislikedSkillIds.Count);
                CollectionAssert.IsNotSubsetOf(person.LikedSkillIds, person.DislikedSkillIds);
                Assert.IsEmpty(person.LikedSkillIds.Intersect(person.DislikedSkillIds));
            }
        }

        /// <summary>R13: likes and dislikes are rolled from the world seed, so founding the same seed twice gives everyone the same ones.</summary>
        [Test]
        public void Founding_SameSeed_GivesTheSameLikesAndDislikes()
        {
            using var coreA = new TempCoreContentCopy();
            using var coreB = new TempCoreContentCopy();

            (Simulation _, MapModule mapA, BuildingsModule buildingsA, PeopleModule peopleA) = BuildNewGame(coreA, 11);
            (Simulation _, MapModule mapB, BuildingsModule buildingsB, PeopleModule peopleB) = BuildNewGame(coreB, 11);
            FoundKingdom(mapA, buildingsA, peopleA);
            FoundKingdom(mapB, buildingsB, peopleB);

            List<PersonState> listA = peopleA.People.Select(r => r.Value).ToList();
            List<PersonState> listB = peopleB.People.Select(r => r.Value).ToList();

            Assert.AreEqual(listA.Count, listB.Count);
            Assert.Greater(listA.Count, 0);

            for (int i = 0; i < listA.Count; i++)
            {
                CollectionAssert.AreEqual(listA[i].LikedSkillIds, listB[i].LikedSkillIds);
                CollectionAssert.AreEqual(listA[i].DislikedSkillIds, listB[i].DislikedSkillIds);
            }
        }

        [TestCase(PeopleModule.WalkSpeedMpsSettingId, SettingValueType.Number, 1.4, 0.1, 10.0, "People")]
        [TestCase(PeopleModule.PathfindingMaxDistanceMetersSettingId, SettingValueType.Number, 500.0, 1.0, 5000.0, "People")]
        [TestCase(PeopleModule.IdleWaitMinSecondsSettingId, SettingValueType.Number, 5.0, 0.1, 300.0, "People")]
        [TestCase(PeopleModule.IdleWaitMaxSecondsSettingId, SettingValueType.Number, 20.0, 0.1, 300.0, "People")]
        [TestCase(PeopleModule.IdleWanderRadiusMetersSettingId, SettingValueType.Number, 8.0, 1.0, 100.0, "People")]
        [TestCase(PeopleModule.ActionHistoryCountSettingId, SettingValueType.Integer, 10.0, 1.0, 100.0, "People")]
        [TestCase(PeopleModule.KeepExitIntervalMinSecondsSettingId, SettingValueType.Number, 3.0, 0.1, 300.0, "People")]
        [TestCase(PeopleModule.KeepExitIntervalMaxSecondsSettingId, SettingValueType.Number, 5.0, 0.1, 300.0, "People")]
        [TestCase(PeopleModule.HungerDrainDaysSettingId, SettingValueType.Number, 1.0, 0.1, 30.0, "People")]
        [TestCase(PeopleModule.HungerEatThresholdSettingId, SettingValueType.Number, 50.0, 0.0, 99.0, "People")]
        [TestCase(PeopleModule.EatingDurationMinutesSettingId, SettingValueType.Number, 5.0, 0.1, 120.0, "People")]
        [TestCase(PeopleModule.HomeStashMinimumGrubsSettingId, SettingValueType.Integer, 5.0, 0.0, 1000.0, "People")]
        [TestCase(PeopleModule.SkillYearsToMasterSettingId, SettingValueType.Number, 10.0, 0.1, 200.0, "People")]
        [TestCase(PeopleModule.SkillWorkHoursPerDaySettingId, SettingValueType.Number, 8.0, 1.0, 24.0, "People")]
        [TestCase(PeopleModule.SkillLevelGrowthFactorSettingId, SettingValueType.Number, 1.25, 1.01, 5.0, "People")]
        [TestCase(PeopleModule.LikedWorkCountSettingId, SettingValueType.Integer, 2.0, 0.0, 10.0, "People")]
        [TestCase(PeopleModule.DislikedWorkCountSettingId, SettingValueType.Integer, 1.0, 0.0, 10.0, "People")]
        [TestCase(PeopleModule.LikedWorkChoiceWeightSettingId, SettingValueType.Number, 2.0, 0.1, 10.0, "People")]
        [TestCase(PeopleModule.DislikedWorkChoiceWeightSettingId, SettingValueType.Number, 0.5, 0.01, 10.0, "People")]
        [TestCase(PeopleModule.LikedWorkExperienceBonusSettingId, SettingValueType.Number, 0.25, 0.0, 5.0, "People")]
        [TestCase(PeopleModule.SpotWaitMinSecondsSettingId, SettingValueType.Number, 10.0, 0.1, 300.0, "People")]
        [TestCase(PeopleModule.SpotWaitMaxSecondsSettingId, SettingValueType.Number, 30.0, 0.1, 300.0, "People")]
        [TestCase(PeopleModule.LogDecisionsSettingId, SettingValueType.Boolean, 0.0, 0.0, 1.0, "People")]
        [TestCase(PeopleModule.CrownStartingTreasuryCopperSettingId, SettingValueType.Integer, 5000.0, 0.0, 1000000.0, "People")]
        [TestCase(PeopleModule.ThirstDrainDaysSettingId, SettingValueType.Number, 2.0, 0.1, 30.0, "People")]
        [TestCase(PeopleModule.ThirstDrinkThresholdSettingId, SettingValueType.Number, 50.0, 0.0, 99.0, "People")]
        [TestCase(PeopleModule.DrinkingDurationMinutesSettingId, SettingValueType.Number, 5.0, 0.1, 120.0, "People")]
        [TestCase(PeopleModule.MakeEveryoneThirstyMeterSettingId, SettingValueType.Number, 40.0, 0.0, 100.0, "People")]
        public void Setting_LoadsFromRealContent_WithExpectedDefaultRangeAndCategory(
            string settingId, SettingValueType expectedType, double expectedDefault, double expectedMinimum, double expectedMaximum, string expectedCategory)
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, _, _, _) = BuildNewGame(core);

            Assert.IsTrue(simulation.Settings.TryGetDefinition(settingId, out SettingDefinition definition), $"Expected '{settingId}' to be declared.");
            Assert.AreEqual(expectedType, definition.ValueType);
            Assert.AreEqual(expectedDefault, definition.Default);
            Assert.AreEqual(expectedMinimum, definition.Minimum);
            Assert.AreEqual(expectedMaximum, definition.Maximum);
            Assert.AreEqual(expectedCategory, definition.Category);
            Assert.AreEqual(expectedDefault, simulation.Settings.Get(settingId), "The live value should start at the default.");
        }

        [Test]
        public void SaveAndLoad_StatsSurviveTheRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule peopleBefore) = BuildNewGame(core);
            FoundKingdom(map, buildings, peopleBefore);

            List<(EntityId Id, PersonState State)> before = peopleBefore.People.Select(r => (r.Key, r.Value)).ToList();
            Assert.Greater(before.Count, 0);

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = before.Count }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            (Simulation loaded, LoadReport _) = GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            List<(EntityId Id, PersonState State)> after = peopleAfter.People.Select(r => (r.Key, r.Value)).ToList();

            Assert.AreEqual(before.Count, after.Count);
            for (int i = 0; i < before.Count; i++)
            {
                Assert.AreEqual(before[i].Id, after[i].Id);
                AssertSameState(before[i].State, after[i].State);
            }
        }

        /// <summary>R13: hunger, carried goods, a home stash, the current goal/target, likes/dislikes and skill experience all survive a save and load round trip - with every one of those fields set to a non-default value first, so the round trip is actually exercised.</summary>
        [Test]
        public void SaveAndLoad_HungerCarryingStashExperienceLikesAndDislikes_SurviveTheRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule peopleBefore) = BuildNewGame(core);
            FoundKingdom(map, buildings, peopleBefore);

            EntityId firstId = peopleBefore.People.First().Key;
            peopleBefore.TryGetPerson(firstId, out PersonState firstPerson);

            firstPerson.Hunger = 37.5;
            firstPerson.Thirst = 62.5;
            firstPerson.AddCarried("item.grub", 4);
            firstPerson.ForagingItemId = "item.grub";
            firstPerson.EatingFromCarried = false;
            firstPerson.WalletTenthCopper = 13;
            Assert.IsTrue(firstPerson.HomeBuildingId.HasValue);
            peopleBefore.DepositIntoHomeStash(firstPerson.HomeBuildingId.Value, "item.grub", 6);
            firstPerson.Goal = PersonGoal.ForagingForStockpile;
            firstPerson.TargetIsHome = true;
            firstPerson.TargetIsMound = false;
            firstPerson.LastAteFromMound = true;
            firstPerson.SkillExperienceHours["skill.foraging"] = 12.5;
            firstPerson.SetSkillLevel("skill.foraging", 9);

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 1 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            Assert.IsTrue(peopleAfter.TryGetPerson(firstId, out PersonState loadedPerson));
            AssertSameState(firstPerson, loadedPerson);

            Assert.IsTrue(loadedPerson.HomeBuildingId.HasValue);
            CollectionAssert.AreEquivalent(peopleBefore.GetHomeStash(firstPerson.HomeBuildingId.Value), peopleAfter.GetHomeStash(loadedPerson.HomeBuildingId.Value));
        }

        /// <summary>R25: energy, comfort, time preference, home want, own/rent preference and rough sleeper all survive a save and load round trip.</summary>
        [Test]
        public void SaveAndLoad_EnergyComfortAndHomePreferences_SurviveTheRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule peopleBefore) = BuildNewGame(core);
            FoundKingdom(map, buildings, peopleBefore);

            EntityId firstId = peopleBefore.People.First().Key;
            peopleBefore.TryGetPerson(firstId, out PersonState firstPerson);

            firstPerson.Energy = 42.5;
            firstPerson.Comfort = 18.5;
            firstPerson.TimePreference = TimePreference.NightOwl;
            firstPerson.HomeWant = 73;
            firstPerson.OwnOrRent = OwnOrRent.Rent;
            firstPerson.RoughSleeper = true;

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 1 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            Assert.IsTrue(peopleAfter.TryGetPerson(firstId, out PersonState loadedPerson));
            AssertSameState(firstPerson, loadedPerson);
        }

        /// <summary>R25: a person read from a save made before these fields existed (SectionVersion 10) rolls time preference, home want, own/rent preference and rough sleeper from the world seed, in range, and gets a starting energy and comfort - rather than erroring or staying at some default zero.</summary>
        [Test]
        public void Read_OldSaveWithNoHomePreferenceFields_RollsThemFromTheWorldSeed()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, _, _, PeopleModule people) = BuildNewGame(core);

            EntityId id = simulation.Entities.Create(EntityKind.Person);

            using var stream = new MemoryStream();
            var writer = new SaveWriter(stream);
            writer.WriteLong(0); // _nextExitTick
            writer.WriteInt(0); // _treasuryTenthCopper
            writer.WriteInt(1); // person count

            writer.WriteEntityId(id);
            writer.WriteString("unit.person");
            writer.WriteDouble(0);
            writer.WriteDouble(0);
            writer.WriteString("Old Timer");
            writer.WriteInt((int)PersonSex.Male);
            writer.WriteInt(30);
            writer.WriteInt((int)PersonRole.Commoner);
            writer.WriteString(string.Empty);
            writer.WriteInt(0); // skills map count
            writer.WriteInt(0); // attributes map count

            writer.WriteInt(0); // ReservedCell.X
            writer.WriteInt(0); // ReservedCell.Z

            // WriteAction: a minimal Idle action.
            writer.WriteInt((int)ActionKind.Idle);
            writer.WriteString(string.Empty);
            writer.WriteLong(0);
            writer.WriteLong(0);
            writer.WriteInt(0);
            writer.WriteInt(0);
            writer.WriteInt(0); // path count
            writer.WriteInt(0);
            writer.WriteDouble(0);
            writer.WriteDouble(0);
            writer.WriteEntityId(EntityId.None);
            writer.WriteString(string.Empty);
            writer.WriteString(string.Empty);
            writer.WriteString(string.Empty);
            writer.WriteDouble(0);
            writer.WriteString(string.Empty);

            writer.WriteInt(0); // history count
            writer.WriteInt(0); // notes count

            writer.WriteDouble(100); // Hunger
            writer.WriteDouble(100); // Thirst
            writer.WriteInt(0); // CarriedItems map count
            writer.WriteString(string.Empty); // ForagingItemId
            writer.WriteBool(false); // EatingFromCarried
            writer.WriteInt(0); // WalletTenthCopper
            writer.WriteEntityId(EntityId.None); // HomeBuildingId
            writer.WriteInt((int)PersonGoal.None); // Goal
            writer.WriteEntityId(EntityId.None); // TargetZoneId
            writer.WriteEntityId(EntityId.None); // ForagingDeliveryZoneId
            writer.WriteBool(false); // TargetIsHome
            writer.WriteBool(false); // TargetIsMound
            writer.WriteEntityId(EntityId.None); // TargetPondId
            writer.WriteEntityId(EntityId.None); // TargetLooseItemId (v9)
            writer.WriteEntityId(EntityId.None); // HaulingLooseItemId (v9)
            writer.WriteEntityId(EntityId.None); // MoveOrderSourceZoneId (v10)
            writer.WriteBool(false); // LastAteFromMound
            // No Energy/Comfort/TimePreference/HomeWant/OwnOrRent/RoughSleeper - these did not exist at SectionVersion 10.
            writer.WriteStringList(new List<string>()); // LikedSkillIds
            writer.WriteStringList(new List<string>()); // DislikedSkillIds
            writer.WriteInt(0); // SkillExperienceHours map count

            writer.WriteInt(0); // home stashes count

            stream.Position = 0;
            var reader = new SaveReader(stream);
            people.Read(reader, savedVersion: 10);

            Assert.IsTrue(people.TryGetPerson(id, out PersonState loaded));
            Assert.That(loaded.HomeWant, Is.InRange(0.0, 100.0));
            Assert.That(loaded.Energy, Is.InRange(0.0, 100.0));
            Assert.That(loaded.Comfort, Is.InRange(0.0, 100.0));
        }

        /// <summary>R26: a person read from a save made before the adventure ambition and the Scouting skill existed (SectionVersion 11) rolls both from the world seed - the ambition in range of a plain true/false, the skill level in range - rather than staying unrolled.</summary>
        [Test]
        public void Read_OldSaveWithNoAdventureAmbitionOrScoutingSkill_RollsThemFromTheWorldSeed()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, _, _, PeopleModule people) = BuildNewGame(core);

            EntityId id = simulation.Entities.Create(EntityKind.Person);

            using var stream = new MemoryStream();
            var writer = new SaveWriter(stream);
            writer.WriteLong(0); // _nextExitTick
            writer.WriteInt(0); // _treasuryTenthCopper
            writer.WriteInt(1); // person count

            writer.WriteEntityId(id);
            writer.WriteString("unit.person");
            writer.WriteDouble(0);
            writer.WriteDouble(0);
            writer.WriteString("Old Timer");
            writer.WriteInt((int)PersonSex.Male);
            writer.WriteInt(30);
            writer.WriteInt((int)PersonRole.Commoner);
            writer.WriteString(string.Empty);
            writer.WriteInt(0); // skills map count - never included Scouting, since it didn't exist yet
            writer.WriteInt(0); // attributes map count

            writer.WriteInt(0); // ReservedCell.X
            writer.WriteInt(0); // ReservedCell.Z

            // WriteAction: a minimal Idle action.
            writer.WriteInt((int)ActionKind.Idle);
            writer.WriteString(string.Empty);
            writer.WriteLong(0);
            writer.WriteLong(0);
            writer.WriteInt(0);
            writer.WriteInt(0);
            writer.WriteInt(0); // path count
            writer.WriteInt(0);
            writer.WriteDouble(0);
            writer.WriteDouble(0);
            writer.WriteEntityId(EntityId.None);
            writer.WriteString(string.Empty);
            writer.WriteString(string.Empty);
            writer.WriteString(string.Empty);
            writer.WriteDouble(0);
            writer.WriteString(string.Empty);

            writer.WriteInt(0); // history count
            writer.WriteInt(0); // notes count

            writer.WriteDouble(100); // Hunger
            writer.WriteDouble(100); // Thirst
            writer.WriteInt(0); // CarriedItems map count
            writer.WriteString(string.Empty); // ForagingItemId
            writer.WriteBool(false); // EatingFromCarried
            writer.WriteInt(0); // WalletTenthCopper
            writer.WriteEntityId(EntityId.None); // HomeBuildingId
            writer.WriteInt((int)PersonGoal.None); // Goal
            writer.WriteEntityId(EntityId.None); // TargetZoneId
            writer.WriteEntityId(EntityId.None); // ForagingDeliveryZoneId
            writer.WriteBool(false); // TargetIsHome
            writer.WriteBool(false); // TargetIsMound
            writer.WriteEntityId(EntityId.None); // TargetPondId
            writer.WriteEntityId(EntityId.None); // TargetLooseItemId (v9)
            writer.WriteEntityId(EntityId.None); // HaulingLooseItemId (v9)
            writer.WriteEntityId(EntityId.None); // MoveOrderSourceZoneId (v10)
            writer.WriteBool(false); // LastAteFromMound
            // R25 fields (present at SectionVersion 11, the version being simulated here).
            writer.WriteDouble(80); // Energy
            writer.WriteDouble(70); // Comfort
            writer.WriteInt((int)TimePreference.Day);
            writer.WriteDouble(50); // HomeWant
            writer.WriteInt((int)OwnOrRent.Rent);
            writer.WriteBool(false); // RoughSleeper
            // No AdventureAmbition/ScoutLoopRadiusMeters/ScoutLoopAngleDegrees - these did not exist at SectionVersion 11.
            writer.WriteStringList(new List<string>()); // LikedSkillIds
            writer.WriteStringList(new List<string>()); // DislikedSkillIds
            writer.WriteInt(0); // SkillExperienceHours map count

            writer.WriteInt(0); // home stashes count

            stream.Position = 0;
            var reader = new SaveReader(stream);
            people.Read(reader, savedVersion: 11);

            Assert.IsTrue(people.TryGetPerson(id, out PersonState loaded));
            Assert.That(loaded.Skills.TryGetValue("skill.scouting", out int scoutingLevel) ? scoutingLevel : 0, Is.InRange(1, 20), "The Scouting skill should have been rolled in, not left missing.");
        }

        /// <summary>R10/R11: a founded game, with people still waiting inside the keep, survives a save and load round trip exactly (action state, history and the keep-exit timer alike), and continuing the loaded game afterward matches continuing the original unbroken.</summary>
        [Test]
        public void SaveAndLoad_AFoundedGameWithPeopleStillInside_SurvivesTheRoundTripAndKeepsMatchingAfterward()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule peopleBefore) = BuildNewGame(core);
            FoundKingdom(map, buildings, peopleBefore);

            for (int i = 0; i < 10; i++)
            {
                simulation.Step();
            }

            List<(EntityId Id, PersonState State)> before = peopleBefore.People.Select(r => (r.Key, r.Value)).ToList();
            Assert.Greater(before.Count, 0);
            Assert.IsTrue(before.Any(p => p.State.CurrentAction.Kind == ActionKind.InsideBuilding), "Sanity check: someone should still be inside this early.");

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = before.Count }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            (Simulation loaded, LoadReport _) = GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            List<(EntityId Id, PersonState State)> after = peopleAfter.People.Select(r => (r.Key, r.Value)).ToList();

            Assert.AreEqual(before.Count, after.Count);
            for (int i = 0; i < before.Count; i++)
            {
                AssertSameActionState(before[i].State, after[i].State);
            }

            // Continuing the loaded game (through the rest of everyone leaving the keep) must match continuing the original, unbroken.
            for (int i = 0; i < 2000; i++)
            {
                simulation.Step();
                loaded.Step();
            }

            Assert.AreEqual(simulation.ComputeStateHash(), loaded.ComputeStateHash());
        }

        private static void AssertSameActionState(PersonState a, PersonState b)
        {
            Assert.AreEqual(a.WorldX, b.WorldX);
            Assert.AreEqual(a.WorldZ, b.WorldZ);
            Assert.AreEqual(a.ReservedCell, b.ReservedCell);

            PersonAction x = a.CurrentAction;
            PersonAction y = b.CurrentAction;
            Assert.AreEqual(x.Kind, y.Kind);
            Assert.AreEqual(x.Thought, y.Thought);
            Assert.AreEqual(x.StartTick, y.StartTick);
            Assert.AreEqual(x.DurationTicks, y.DurationTicks);
            Assert.AreEqual(x.TargetCell, y.TargetCell);
            Assert.AreEqual(x.BuildingId, y.BuildingId);
            Assert.AreEqual(x.SkillId, y.SkillId);
            CollectionAssert.AreEqual(x.Path, y.Path);
            Assert.AreEqual(x.NextPathIndex, y.NextPathIndex);
            Assert.AreEqual(x.DistanceTraveledMeters, y.DistanceTraveledMeters);
            Assert.AreEqual(x.TotalDistanceMeters, y.TotalDistanceMeters);

            Assert.AreEqual(a.History.Count, b.History.Count);
            for (int h = 0; h < a.History.Count; h++)
            {
                Assert.AreEqual(a.History[h].Kind, b.History[h].Kind);
                Assert.AreEqual(a.History[h].Thought, b.History[h].Thought);
                Assert.AreEqual(a.History[h].StartTick, b.History[h].StartTick);
                Assert.AreEqual(a.History[h].DurationTicks, b.History[h].DurationTicks);
            }
        }

        private static void AssertSameState(PersonState a, PersonState b)
        {
            Assert.AreEqual(a.UnitContentId, b.UnitContentId);
            Assert.AreEqual(a.WorldX, b.WorldX);
            Assert.AreEqual(a.WorldZ, b.WorldZ);
            Assert.AreEqual(a.Name, b.Name);
            Assert.AreEqual(a.Sex, b.Sex);
            Assert.AreEqual(a.AgeYears, b.AgeYears);
            Assert.AreEqual(a.Role, b.Role);
            Assert.AreEqual(a.SpecialtySkillId, b.SpecialtySkillId);
            CollectionAssert.AreEquivalent(a.Skills, b.Skills);
            CollectionAssert.AreEquivalent(a.Attributes, b.Attributes);

            Assert.AreEqual(a.Hunger, b.Hunger);
            Assert.AreEqual(a.Thirst, b.Thirst);
            CollectionAssert.AreEquivalent(a.CarriedItems, b.CarriedItems);
            Assert.AreEqual(a.ForagingItemId, b.ForagingItemId);
            Assert.AreEqual(a.EatingFromCarried, b.EatingFromCarried);
            Assert.AreEqual(a.WalletTenthCopper, b.WalletTenthCopper);
            Assert.AreEqual(a.HomeBuildingId, b.HomeBuildingId);
            Assert.AreEqual(a.Goal, b.Goal);
            Assert.AreEqual(a.TargetZoneId, b.TargetZoneId);
            Assert.AreEqual(a.TargetPondId, b.TargetPondId);
            Assert.AreEqual(a.TargetLooseItemId, b.TargetLooseItemId);
            Assert.AreEqual(a.HaulingLooseItemId, b.HaulingLooseItemId);
            Assert.AreEqual(a.MoveOrderSourceZoneId, b.MoveOrderSourceZoneId);
            Assert.AreEqual(a.ForagingDeliveryZoneId, b.ForagingDeliveryZoneId);
            Assert.AreEqual(a.TargetIsHome, b.TargetIsHome);
            Assert.AreEqual(a.TargetIsMound, b.TargetIsMound);
            Assert.AreEqual(a.LastAteFromMound, b.LastAteFromMound);
            Assert.AreEqual(a.Energy, b.Energy);
            Assert.AreEqual(a.Comfort, b.Comfort);
            Assert.AreEqual(a.TimePreference, b.TimePreference);
            Assert.AreEqual(a.HomeWant, b.HomeWant);
            Assert.AreEqual(a.OwnOrRent, b.OwnOrRent);
            Assert.AreEqual(a.RoughSleeper, b.RoughSleeper);
            CollectionAssert.AreEquivalent(a.LikedSkillIds, b.LikedSkillIds);
            CollectionAssert.AreEquivalent(a.DislikedSkillIds, b.DislikedSkillIds);
            CollectionAssert.AreEquivalent(a.SkillExperienceHours, b.SkillExperienceHours);
        }

        /// <summary>R13b: a mound never has more than its own max-workers limit of people reserving one of its neighbor cells at once, and no two people ever hold the same reserved cell - the fix for the "one worker only" / endless "someone is already there" bugs.</summary>
        [Test]
        public void ForagingNearMounds_NeverExceedsAMoundsMaxWorkers_AndNeverDoubleReservesACell()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            FoundKingdom(map, buildings, people);

            // So foraging-for-the-stockpile is actually chosen as work, not just eating at a mound when hungry.
            PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + 20, centerZ, 10, 10);

            Assert.IsTrue(simulation.Content.TryGet(BuiltInContentTypes.ResourceTypeName, "resource.grub_mound", out ContentEntry entry));
            var moundResource = (ResourceContent)entry.Definition;
            int maxWorkers = moundResource.MaxWorkers;
            Assert.Greater(maxWorkers, 0);

            var moundCells = new HashSet<CellCoord>();
            ChunkCoord centerChunk = map.WorldToChunk(centerX, centerZ);
            for (int dx = -3; dx <= 3; dx++)
            {
                for (int dz = -3; dz <= 3; dz++)
                {
                    ChunkData chunk = map.GetOrCreateChunk(new ChunkCoord(centerChunk.X + dx, centerChunk.Z + dz));
                    foreach (ChunkPlacement placement in chunk.Placements)
                    {
                        if (placement.Kind == PlacementKind.GrubMound)
                        {
                            moundCells.Add(placement.Cell);
                        }
                    }
                }
            }

            Assert.Greater(moundCells.Count, 0, "Sanity check: expected grub mounds near the keep.");

            for (int tick = 0; tick < 20000; tick++)
            {
                simulation.Step();

                List<CellCoord> reservedCells = people.People
                    .Select(r => r.Value)
                    .Where(p => p.CurrentAction.Kind != ActionKind.InsideBuilding && p.CurrentAction.Kind != ActionKind.SleepingInside)
                    .Select(p => p.ReservedCell)
                    .ToList();

                CollectionAssert.AllItemsAreUnique(reservedCells, $"Two people held the same reserved cell at tick {tick}.");

                foreach (CellCoord moundCell in moundCells)
                {
                    int workers = reservedCells.Count(c => IsAdjacentOrSame(c, moundCell));
                    Assert.LessOrEqual(workers, maxWorkers, $"Mound at {moundCell} had {workers} workers at tick {tick}, more than its limit of {maxWorkers}.");
                }
            }
        }

        /// <summary>
        /// R31a: a person's held cell must always be exactly where they
        /// are whenever they're not actively Walking there - this is the
        /// exact path that let a mound exceed its worker limit. A Walk
        /// abandoned before arriving (a critical need, the R27a
        /// stuck-walk watchdog, a scouting find) used to leave its
        /// unreached target held indefinitely, over-crowding whatever
        /// resource happened to be next to it, by a worker nobody could
        /// see standing there. Same seed and setup as
        /// ForagingNearMounds..., so this would have caught that
        /// regression directly, long before its specific 3-at-a-2-limit
        /// mound coincidence at tick 14222.
        /// </summary>
        [Test]
        public void ReservedCell_NeverStaysOnAnAbandonedWalkTarget_AfterAWalkIsInterrupted()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            FoundKingdom(map, buildings, people);
            PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + 20, centerZ, 10, 10);

            for (int tick = 0; tick < 20000; tick++)
            {
                simulation.Step();

                foreach (KeyValuePair<EntityId, PersonState> row in people.People)
                {
                    PersonState person = row.Value;
                    ActionKind kind = person.CurrentAction.Kind;
                    if (kind == ActionKind.Walk || kind == ActionKind.InsideBuilding || kind == ActionKind.SleepingInside)
                    {
                        continue;
                    }

                    CellCoord actualCell = map.WorldToCell(person.WorldX, person.WorldZ);
                    Assert.AreEqual(actualCell, person.ReservedCell,
                        $"{person.Name} is holding {person.ReservedCell} while actually standing at {actualCell} (doing {kind}) at tick {tick} - a stale reservation left over from an abandoned walk.");
                }
            }
        }

        private static bool IsAdjacentOrSame(CellCoord a, CellCoord b)
        {
            return Math.Abs(a.X - b.X) <= 1 && Math.Abs(a.Z - b.Z) <= 1;
        }

        /// <summary>R13b/R16: stockpiles are drop-off and pick-up only - nobody's idle target (their standing cell while Idle) is ever inside one, over a long run with several stockpiles (the single central check in ProcessPersonAction, not a per-path patch).</summary>
        [Test]
        public void IdlePeople_AreNeverStandingInsideAStockpile()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            FoundKingdom(map, buildings, people);

            // R23: several tiny (two-spot), close stockpiles - with no keep-on-hand limit (R22a removed it), only a small physical capacity still forces constant delivery and eating traffic through them.
            var stockpiles = new List<ZoneState>();
            foreach ((double offsetX, double offsetZ) in new[] { (15.0, 0.0), (-15.0, 0.0), (0.0, 15.0) })
            {
                EntityId stockpileId = PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + offsetX, centerZ + offsetZ, 2, 4);
                Assert.IsTrue(zones.TryGetZone(stockpileId, out ZoneState stockpile));
                stockpiles.Add(stockpile);
            }

            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            for (int tick = 0; tick < 15000; tick++)
            {
                simulation.Step();

                foreach (PersonState person in people.People.Select(r => r.Value))
                {
                    if (person.CurrentAction.Kind != ActionKind.Idle)
                    {
                        continue;
                    }

                    foreach (ZoneState stockpile in stockpiles)
                    {
                        Assert.IsFalse(stockpile.Cells.Contains(person.ReservedCell), $"{person.Name} was idling inside a stockpile at tick {tick} (thought: '{person.CurrentAction.Thought}').");
                    }
                }
            }
        }

        /// <summary>R16: a person loaded from a save while already idling inside a stockpile (the exact reported bug, forced here) steps out on the very first tick after load - caught by the same central check as every other path, not a load-time special case.</summary>
        [Test]
        public void APersonIdlingInsideAStockpile_StepsOutAfterBeingLoadedFromASave()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            FoundKingdom(map, buildings, people);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            EntityId stockpileId = PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + 15, centerZ, 8, 8);
            Assert.IsTrue(zones.TryGetZone(stockpileId, out ZoneState stockpile));

            EntityId firstId = people.People.First().Key;
            people.TryGetPerson(firstId, out PersonState person);

            // Force the exact reported bug directly: an Idle action, standing inside the stockpile, with plenty of duration left.
            person.WorldX = stockpile.CenterX;
            person.WorldZ = stockpile.CenterZ;
            long tick = simulation.Clock.CurrentTick;
            person.CurrentAction = new PersonAction { Kind = ActionKind.Idle, Thought = "Stuck inside the stockpile.", StartTick = tick, DurationTicks = 1000, CurrentTickForProgress = tick };

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 9 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            (Simulation loaded, LoadReport _) = GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            Assert.IsTrue(peopleAfter.TryGetPerson(firstId, out PersonState loadedPerson));
            Assert.AreEqual(ActionKind.Idle, loadedPerson.CurrentAction.Kind, "Sanity check: the save really did capture them idling.");

            loaded.Step();

            Assert.AreEqual(ActionKind.Walk, loadedPerson.CurrentAction.Kind, "A single tick after load should already have started stepping them out.");

            Assert.IsFalse(stockpile.Cells.Contains(loadedPerson.ReservedCell), "The cell they're now walking toward must not be inside the stockpile.");
        }

        /// <summary>R13b/R23: goods never vanish - when a stockpile can't take everything being delivered and no other stockpile will either, only what fit is removed from what's carried; the rest is dropped as a loose item rather than lost (R23 replaces the old "stays carried forever" behavior).</summary>
        [Test]
        public void DeliveringMoreThanAStockpileCanHold_DropsTheLeftoverAsALooseItem()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);
            var looseItems = (LooseItemsModule)modules.First(m => m is LooseItemsModule);

            FoundKingdom(map, buildings, people);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            // R22a: no keep-on-hand limit exists any more, so the zone is pre-filled to within 2 of its real capacity (16 spots x 100 each = 1600) to leave exactly the same amount of room the old limit used to.
            EntityId stockpileId = PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + 20, centerZ, 8, 8);
            zones.TryAddItemToStockpile(stockpileId, "item.grub", 1598);

            Assert.IsTrue(zones.TryGetZone(stockpileId, out ZoneState stockpile));

            EntityId firstId = people.People.First().Key;
            people.TryGetPerson(firstId, out PersonState person);

            // Full needs, so nothing (R25's sleep included) overrides the Goal this test is forcing below.
            person.Hunger = 100.0;
            person.Thirst = 100.0;
            person.Energy = 100.0;

            person.WorldX = stockpile.CenterX;
            person.WorldZ = stockpile.CenterZ;
            person.AddCarried("item.grub", 10);
            person.ForagingItemId = "item.grub";
            person.Goal = PersonGoal.ForagingForStockpile;
            person.ForagingDeliveryZoneId = stockpileId;

            // A Walk that's already "arrived" (TotalDistanceMeters 0), not an Idle one - R16's central stockpile-exit check would otherwise immediately walk them back out before this decision ever runs, since nobody's Idle action is ever allowed to stand inside a stockpile.
            long tick = simulation.Clock.CurrentTick;
            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Walk,
                StartTick = tick,
                TotalDistanceMeters = 0,
                CurrentTickForProgress = tick
            };

            simulation.Step();

            (int amountInStockpile, _, _) = zones.GetStockpileItemInfo(stockpileId, "item.grub");
            Assert.AreEqual(1600, amountInStockpile, "Only the room actually available should have been added.");
            Assert.AreEqual(0, person.CarriedAmountOf("item.grub"), "With nowhere left to take it, the leftover should be dropped, not kept carried forever.");
            Assert.IsTrue(looseItems.Items.Any(row => row.Value.ItemContentId == "item.grub" && row.Value.Amount == 8), "The 8 that didn't fit must survive as a loose item, not vanish.");
        }

        /// <summary>R15/R16: a new game's crown treasury starts at exactly 5,000 copper (the placeholder setting's default); every founder's wallet starts empty, and every Commoner's starts somewhere in their 20-100 copper placeholder range.</summary>
        [Test]
        public void NewGame_TreasuryStartsAt5000Copper_AndFoundersStartWithEmptyWallets()
        {
            using var core = new TempCoreContentCopy();
            (Simulation _, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            Assert.AreEqual(50000, people.TreasuryTenthCopper);
            Assert.AreEqual("5000 copper", PeopleModule.FormatTenthCopper(people.TreasuryTenthCopper));

            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                if (person.Role == PersonRole.Commoner)
                {
                    Assert.That(person.WalletTenthCopper, Is.InRange(200, 1000));
                }
                else
                {
                    Assert.AreEqual(0, person.WalletTenthCopper);
                }
            }
        }

        /// <summary>R27: crown work is paid by wages now, not by delivery - dropping 5 sticks in a crown stockpile moves them in but never touches the treasury or the carrier's wallet.</summary>
        [Test]
        public void DeliveringGoods_NeverTouchesTreasuryOrWallet()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            FoundKingdom(map, buildings, people);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            EntityId stockpileId = PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + 20, centerZ, 8, 8);
            Assert.IsTrue(zones.TryGetZone(stockpileId, out ZoneState stockpile));

            EntityId firstId = people.People.First().Key;
            people.TryGetPerson(firstId, out PersonState person);

            int treasuryBefore = people.TreasuryTenthCopper;
            int walletBefore = person.WalletTenthCopper;

            // Full needs, so nothing (R25's sleep included) overrides the Goal this test is forcing below.
            person.Hunger = 100.0;
            person.Thirst = 100.0;
            person.Energy = 100.0;

            person.WorldX = stockpile.CenterX;
            person.WorldZ = stockpile.CenterZ;
            person.AddCarried("item.stick", 5);
            person.ForagingItemId = "item.stick";
            person.Goal = PersonGoal.ForagingForStockpile;
            person.ForagingDeliveryZoneId = stockpileId;

            // A Walk that's already "arrived" (TotalDistanceMeters 0), not an Idle one - see the comment in DeliveringMoreThanAStockpileCanHold_DropsTheLeftoverAsALooseItem.
            long tick = simulation.Clock.CurrentTick;
            person.CurrentAction = new PersonAction { Kind = ActionKind.Walk, StartTick = tick, TotalDistanceMeters = 0, CurrentTickForProgress = tick };

            simulation.Step();

            (int amountInStockpile, _, _) = zones.GetStockpileItemInfo(stockpileId, "item.stick");
            Assert.AreEqual(5, amountInStockpile, "All 5 sticks should have fit and been accepted.");
            Assert.AreEqual(0, person.CarriedAmountOf("item.stick"), "Everything delivered should no longer be carried.");
            Assert.AreEqual(treasuryBefore, people.TreasuryTenthCopper, "Delivery is unpaid now - the treasury must be untouched.");
            Assert.AreEqual(walletBefore, person.WalletTenthCopper, "Delivery is unpaid now - the wallet must be untouched.");
        }

        /// <summary>R27: delivery no longer depends on the treasury being able to afford it - goods are accepted purely based on stockpile room, even with an empty treasury.</summary>
        [Test]
        public void DeliveringGoods_SucceedsEvenWhenTheTreasuryIsEmpty()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            EntityId keepId = FoundKingdom(map, buildings, people);
            Assert.IsTrue(buildings.TryGetBuilding(keepId, out BuildingState keep));

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            EntityId stockpileId = PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + 20, centerZ, 8, 8);

            people.SetTreasuryTenthCopper(0);

            EntityId firstId = people.People.First().Key;
            people.TryGetPerson(firstId, out PersonState person);
            Assert.IsTrue(person.HomeBuildingId.HasValue);

            // Full needs, so nothing (R25's sleep included) overrides the Goal this test is forcing below.
            person.Hunger = 100.0;
            person.Thirst = 100.0;
            person.Energy = 100.0;

            double cellSize = map.CellSizeMeters;
            person.WorldX = (keep.DoorCell.X + 0.5) * cellSize;
            person.WorldZ = (keep.DoorCell.Z + 0.5) * cellSize;
            person.AddCarried("item.stick", 5);
            person.ForagingItemId = "item.stick";
            person.Goal = PersonGoal.ForagingForStockpile;
            person.ForagingDeliveryZoneId = stockpileId;

            long tick = simulation.Clock.CurrentTick;
            person.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 1, CurrentTickForProgress = tick };

            for (int i = 0; i < 2000 && person.CarriedAmountOf("item.stick") > 0; i++)
            {
                simulation.Step();
            }

            (int amountInStockpile, _, _) = zones.GetStockpileItemInfo(stockpileId, "item.stick");
            Assert.AreEqual(5, amountInStockpile, "Goods must still be accepted into the stockpile - delivery no longer depends on the treasury.");
            Assert.AreEqual(0, person.CarriedAmountOf("item.stick"));
            Assert.AreEqual(0, people.TreasuryTenthCopper, "An empty treasury must stay untouched - delivery is unpaid now.");
            Assert.AreEqual(0, person.WalletTenthCopper, "Delivery is unpaid now.");
        }

        /// <summary>R15: the crown treasury and every person's wallet survive a save and load round trip exactly.</summary>
        [Test]
        public void TreasuryAndWallets_SurviveASaveAndLoadRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule peopleBefore) = BuildNewGame(core);
            FoundKingdom(map, buildings, peopleBefore);

            peopleBefore.SetTreasuryTenthCopper(4321);

            EntityId firstId = peopleBefore.People.First().Key;
            peopleBefore.TryGetPerson(firstId, out PersonState firstPerson);
            firstPerson.WalletTenthCopper = 99;

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = peopleBefore.People.Count() }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            Assert.AreEqual(4321, peopleAfter.TreasuryTenthCopper);
            Assert.IsTrue(peopleAfter.TryGetPerson(firstId, out PersonState loadedPerson));
            Assert.AreEqual(99, loadedPerson.WalletTenthCopper);
        }

        /// <summary>R13b: a home building's shared stash (not any one person's) survives a save and load round trip.</summary>
        [Test]
        public void SharedHomeStash_SurvivesASaveAndLoadRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule peopleBefore) = BuildNewGame(core);
            EntityId keepId = FoundKingdom(map, buildings, peopleBefore);

            peopleBefore.DepositIntoHomeStash(keepId, "item.grub", 11);

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 9 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            CollectionAssert.AreEquivalent(peopleBefore.GetHomeStash(keepId), peopleAfter.GetHomeStash(keepId));
            Assert.AreEqual(11, peopleAfter.GetHomeStash(keepId)["item.grub"]);
        }

        /// <summary>R17: thirst drains by exactly FullThirst / (drainDays * ticksPerDay) each tick a person isn't inside a building - the same math as hunger, on its own setting.</summary>
        [Test]
        public void ThirstDrain_ReducesAtTheRateImpliedByTheSetting()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            EntityId firstId = people.People.First().Key;
            people.TryGetPerson(firstId, out PersonState person);
            person.Thirst = 100.0;

            double drainDays = simulation.Settings.Get(PeopleModule.ThirstDrainDaysSettingId);
            double expectedDrainPerTick = 100.0 / (drainDays * CalendarConstants.TicksPerDay);

            simulation.Step();

            Assert.AreEqual(100.0 - expectedDrainPerTick, person.Thirst, 1e-6);
        }

        /// <summary>R17: whichever meter is lower is served first, whether that's hunger or thirst.</summary>
        [Test]
        public void WhenBothHungerAndThirstAreBelowThreshold_TheLowerMeterIsServedFirst()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            EntityId firstId = people.People.First().Key;
            people.TryGetPerson(firstId, out PersonState person);

            long tick = simulation.Clock.CurrentTick;
            person.Hunger = 30;
            person.Thirst = 20;
            person.Goal = PersonGoal.None;
            person.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick - 1000, DurationTicks = 1, CurrentTickForProgress = tick };
            simulation.Step();
            Assert.AreEqual(PersonGoal.SeekingWater, person.Goal, "Thirst (20) is lower than Hunger (30), so water should be served first.");

            tick = simulation.Clock.CurrentTick;
            person.Hunger = 20;
            person.Thirst = 30;
            person.Goal = PersonGoal.None;
            person.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick - 1000, DurationTicks = 1, CurrentTickForProgress = tick };
            simulation.Step();
            Assert.AreEqual(PersonGoal.SeekingFood, person.Goal, "Hunger (20) is lower than Thirst (30), so food should be served first.");
        }

        /// <summary>R17: walking to a pond's edge and drinking fills thirst to exactly full and takes exactly 1 drink from the pond drunk from.</summary>
        [Test]
        public void WhenThirsty_PersonWalksToAPondAndDrinksToFull_TakingExactlyOneDrinkFromIt()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var ponds = (PondsModule)modules.First(m => m is PondsModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            EntityId firstId = people.People.First().Key;
            people.TryGetPerson(firstId, out PersonState person);
            person.Thirst = 5;

            EntityId? targetPondId = null;
            int drinksWhenStarted = 0;

            for (int tick = 0; tick < 50000; tick++)
            {
                simulation.Step();

                if (targetPondId == null && person.CurrentAction.Kind == ActionKind.Drinking)
                {
                    targetPondId = person.TargetPondId;
                    Assert.IsTrue(targetPondId.HasValue);
                    Assert.IsTrue(ponds.TryGetPond(targetPondId.Value, out PondState pondAtStart));
                    drinksWhenStarted = pondAtStart.DrinksCurrent;
                }

                if (targetPondId.HasValue && person.Thirst >= 100.0)
                {
                    break;
                }
            }

            Assert.IsTrue(targetPondId.HasValue, "The thirsty person should have started drinking within the tick budget.");
            Assert.AreEqual(100.0, person.Thirst);
            Assert.IsTrue(ponds.TryGetPond(targetPondId.Value, out PondState pondAfter));
            Assert.AreEqual(drinksWhenStarted - 1, pondAfter.DrinksCurrent);
        }

        /// <summary>R17: a dry pond (0 drinks) is never targeted for drinking - a thirsty person finds a different, non-dry pond instead.</summary>
        [Test]
        public void WhenTheNearestPondIsDry_PersonNeverDrinksFromIt()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var ponds = (PondsModule)modules.First(m => m is PondsModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            EntityId dryPondId = ponds.Ponds.First().Key;
            ponds.SetDrinks(dryPondId, 0);
            Assert.IsTrue(ponds.TryGetPond(dryPondId, out PondState dryPond));
            Assert.IsTrue(dryPond.IsDry);

            EntityId firstId = people.People.First().Key;
            people.TryGetPerson(firstId, out PersonState person);

            // A fresh, already-ended Idle action, so the very next tick re-decides cleanly now that the pond is dry - rather than possibly finishing a drink already in progress at the very pond this test just dried out from under them. Full hunger and energy keep this about thirst only - otherwise a home sleep could delay the water-seeking decision long enough for the "dry" pond to refill in the meantime, which isn't what this test means to check.
            long resetTick = simulation.Clock.CurrentTick;
            person.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = resetTick, DurationTicks = 0, CurrentTickForProgress = resetTick };
            person.TargetPondId = null;
            person.Hunger = 100.0;
            person.Energy = 100.0;
            person.Thirst = 5;

            bool drankFromTheDryPond = false;
            bool drankAtAll = false;

            for (int tick = 0; tick < 50000; tick++)
            {
                simulation.Step();

                if (person.CurrentAction.Kind == ActionKind.Drinking)
                {
                    drankAtAll = true;
                    if (person.TargetPondId == dryPondId)
                    {
                        drankFromTheDryPond = true;
                    }
                }

                if (drankAtAll && person.Thirst >= 100.0)
                {
                    break;
                }
            }

            Assert.IsFalse(drankFromTheDryPond, "A dry pond must never be targeted for drinking.");
            Assert.IsTrue(drankAtAll, "A reachable, non-dry pond should still have been found and used.");
        }

        /// <summary>R17: the "Make everyone thirsty" cheat sets every current person's thirst to the placeholder meter value, immediately.</summary>
        [Test]
        public void MakeEveryoneThirsty_SetsEveryonesThirstToThePlaceholderMeter()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                person.Thirst = 100.0;
            }

            people.MakeEveryoneThirsty();

            double expectedMeter = simulation.Settings.Get(PeopleModule.MakeEveryoneThirstyMeterSettingId);
            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                Assert.AreEqual(expectedMeter, person.Thirst);
            }
        }

        #region R25: time of day, energy/sleep and comfort

        /// <summary>R25: the "Make everyone tired" cheat sets every current person's energy to the placeholder meter value, immediately.</summary>
        [Test]
        public void MakeEveryoneTired_SetsEveryonesEnergyToThePlaceholderMeter()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                person.Energy = 100.0;
            }

            people.MakeEveryoneTired();

            double expectedMeter = simulation.Settings.Get(PeopleModule.MakeEveryoneTiredMeterSettingId);
            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                Assert.AreEqual(expectedMeter, person.Energy);
            }
        }

        /// <summary>R25: the "Set everyone's comfort to 20" cheat sets every current person's comfort to the placeholder meter value, immediately.</summary>
        [Test]
        public void MakeEveryoneLowComfort_SetsEveryonesComfortToThePlaceholderMeter()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                person.Comfort = 100.0;
            }

            people.MakeEveryoneLowComfort();

            double expectedMeter = simulation.Settings.Get(PeopleModule.MakeEveryoneLowComfortMeterSettingId);
            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                Assert.AreEqual(expectedMeter, person.Comfort);
            }
        }

        /// <summary>R25: every founder, the Monarch and every Commoner rolls a home want in range, and the same world seed gives every one of them the exact same rolls (time preference, home want, own/rent, rough sleeper).</summary>
        [Test]
        public void HomeAndSleepTraits_StayInRange_AndComeFromTheSeed()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulationA, MapModule mapA, BuildingsModule buildingsA, PeopleModule peopleA) = BuildNewGame(core, seed: 777);
            FoundKingdom(mapA, buildingsA, peopleA);

            List<PersonState> peopleListA = peopleA.People.Select(r => r.Value).ToList();
            Assert.Greater(peopleListA.Count, 0);
            foreach (PersonState person in peopleListA)
            {
                Assert.That(person.HomeWant, Is.InRange(0.0, 100.0));
            }

            using var coreB = new TempCoreContentCopy();
            (Simulation simulationB, MapModule mapB, BuildingsModule buildingsB, PeopleModule peopleB) = BuildNewGame(coreB, seed: 777);
            FoundKingdom(mapB, buildingsB, peopleB);

            List<PersonState> peopleListB = peopleB.People.Select(r => r.Value).ToList();
            Assert.AreEqual(peopleListA.Count, peopleListB.Count);

            for (int i = 0; i < peopleListA.Count; i++)
            {
                Assert.AreEqual(peopleListA[i].TimePreference, peopleListB[i].TimePreference);
                Assert.AreEqual(peopleListA[i].HomeWant, peopleListB[i].HomeWant);
                Assert.AreEqual(peopleListA[i].OwnOrRent, peopleListB[i].OwnOrRent);
                Assert.AreEqual(peopleListA[i].RoughSleeper, peopleListB[i].RoughSleeper);
            }
        }

        /// <summary>R26: the adventure ambition (never for the Monarch) and the Scouting skill level both roll in range, and the same world seed gives every person the exact same rolls of each.</summary>
        [Test]
        public void AdventureAmbitionAndScoutingSkill_StayInRange_AndComeFromTheSeed()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulationA, MapModule mapA, BuildingsModule buildingsA, PeopleModule peopleA) = BuildNewGame(core, seed: 321);
            FoundKingdom(mapA, buildingsA, peopleA);

            List<PersonState> peopleListA = peopleA.People.Select(r => r.Value).ToList();
            Assert.Greater(peopleListA.Count, 0);
            foreach (PersonState person in peopleListA)
            {
                Assert.That(person.Skills.TryGetValue("skill.scouting", out int level) ? level : 0, Is.InRange(1, 20));
                if (person.Role == PersonRole.Monarch)
                {
                    Assert.IsFalse(person.AdventureAmbition, "The Monarch never has the adventure ambition.");
                }
            }

            using var coreB = new TempCoreContentCopy();
            (Simulation simulationB, MapModule mapB, BuildingsModule buildingsB, PeopleModule peopleB) = BuildNewGame(coreB, seed: 321);
            FoundKingdom(mapB, buildingsB, peopleB);

            List<PersonState> peopleListB = peopleB.People.Select(r => r.Value).ToList();
            Assert.AreEqual(peopleListA.Count, peopleListB.Count);

            for (int i = 0; i < peopleListA.Count; i++)
            {
                Assert.AreEqual(peopleListA[i].AdventureAmbition, peopleListB[i].AdventureAmbition);
                Assert.AreEqual(peopleListA[i].Skills["skill.scouting"], peopleListB[i].Skills["skill.scouting"]);
            }
        }

        /// <summary>R25: starting energy follows the time preference - a night owl founded while inside their own sleep hours (10:00-18:00) starts sleepy (below the in-sleep-hours threshold), as if they'd woken at 18:00 the day before and been awake ever since.</summary>
        [Test]
        public void StartingEnergy_ForANightOwl_FoundedDuringTheirSleepHours_StartsBelowTheInHoursThreshold()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);

            simulation.Settings.Set(PeopleModule.NightOwlChanceSettingId, 1.0);

            // A new game already starts at noon (SimulationBuilder.NewGameStartingTick) - inside a Night owl's 10:00-18:00 sleep window - so founding right away needs no extra stepping.
            GameDate dateAtFounding = GameDate.FromTick(simulation.Clock.CurrentTick);
            Assert.AreEqual(12, dateAtFounding.Hour, "Sanity check: a new game should already start at noon.");

            FoundKingdom(map, buildings, people);

            double inHoursThreshold = simulation.Settings.Get(PeopleModule.EnergySleepThresholdInHoursSettingId);
            List<PersonState> founded = people.People.Select(r => r.Value).ToList();
            Assert.Greater(founded.Count, 0);

            foreach (PersonState person in founded)
            {
                Assert.AreEqual(TimePreference.NightOwl, person.TimePreference);
                Assert.Less(person.Energy, inHoursThreshold);
            }
        }

        /// <summary>R25: a sleeping action's duration is computed from the energy gap and the restore rate - ground sleep takes exactly twice as long as home sleep, for the same starting energy, since it restores at half speed.</summary>
        [Test]
        public void SleepDuration_ForTheSameEnergyGap_IsTwiceAsLongOnTheGround_AsAtHome()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            EntityId keepId = FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            EntityId founderId = people.People.First(r => r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(founderId, out PersonState founder);
            EntityId commonerId = people.People.First(r => !r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(commonerId, out PersonState commoner);

            // Pin both exactly where expected - the founder at home's door cell, the commoner a few cells from the keep (well within the ground-sleep radius) - rather than wherever R12's own idle wandering happened to leave them.
            Assert.IsTrue(buildings.TryGetBuilding(founder.HomeBuildingId.Value, out BuildingState home));
            Assert.IsTrue(buildings.TryGetBuilding(keepId, out BuildingState keep));
            double cellSize = map.CellSizeMeters;
            founder.WorldX = (home.DoorCell.X + 0.5) * cellSize;
            founder.WorldZ = (home.DoorCell.Z + 0.5) * cellSize;
            commoner.WorldX = (keep.DoorCell.X + 0.5) * cellSize;
            commoner.WorldZ = (keep.DoorCell.Z - 2.5) * cellSize; // south of the door - the door sits on the footprint's south edge, so this clears the building immediately

            // A fresh, already-ended Idle action, so the very next tick re-decides cleanly from exactly this pinned position - rather than possibly still mid-walk on a stale path toward wherever R12's own wandering was taking them.
            long tick = simulation.Clock.CurrentTick;
            founder.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };
            commoner.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };

            // Force both straight into Sleeping right where they stand, same as the "at zero energy" rule, so no walking or pathfinding is involved - only the computed duration is being checked.
            founder.Energy = 0.0;
            commoner.Energy = 0.0;
            founder.Goal = PersonGoal.Sleeping;
            commoner.Goal = PersonGoal.Sleeping;

            RunUntilAllKindsChange(simulation, people, new List<EntityId> { founderId, commonerId }, ActionKind.Idle);

            Assert.AreEqual(ActionKind.SleepingInside, founder.CurrentAction.Kind, "A founder sleeping at home should go inside, not sit on the door.");
            Assert.AreEqual(ActionKind.Sleeping, commoner.CurrentAction.Kind);

            long founderDuration = founder.CurrentAction.DurationTicks;
            long commonerDuration = commoner.CurrentAction.DurationTicks;

            Assert.Greater(founderDuration, 0);
            Assert.AreEqual(founderDuration * 2, commonerDuration, 1, "Ground sleep should take exactly twice as long as home sleep, for the same energy gap.");
        }

        /// <summary>R25: comfort drains while homeless, scaling with home want - over the same stretch of time, a home want of 100 drains comfort twice as fast as a home want of 50.</summary>
        [Test]
        public void ComfortDrain_WhileHomeless_ScalesWithHomeWant()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            List<EntityId> commonerIds = people.People.Where(r => !r.Value.HomeBuildingId.HasValue).Select(r => r.Key).Take(2).ToList();
            Assert.AreEqual(2, commonerIds.Count, "Sanity check: at least two homeless Commoners are needed.");

            people.TryGetPerson(commonerIds[0], out PersonState wantsHomeALot);
            people.TryGetPerson(commonerIds[1], out PersonState wantsHomeHalfAsMuch);
            wantsHomeALot.HomeWant = 100.0;
            wantsHomeHalfAsMuch.HomeWant = 50.0;
            wantsHomeALot.Comfort = 100.0;
            wantsHomeHalfAsMuch.Comfort = 100.0;

            // Keep both well out of every other need's way, so only the comfort drain is in play.
            wantsHomeALot.Hunger = 100.0;
            wantsHomeALot.Thirst = 100.0;
            wantsHomeALot.Energy = 100.0;
            wantsHomeHalfAsMuch.Hunger = 100.0;
            wantsHomeHalfAsMuch.Thirst = 100.0;
            wantsHomeHalfAsMuch.Energy = 100.0;

            for (int i = 0; i < 500; i++)
            {
                simulation.Step();
            }

            double dropForHomeWant100 = 100.0 - wantsHomeALot.Comfort;
            double dropForHomeWant50 = 100.0 - wantsHomeHalfAsMuch.Comfort;

            Assert.Greater(dropForHomeWant100, 0.0, "Sanity check: comfort should actually have drained some.");
            Assert.AreEqual(dropForHomeWant100, dropForHomeWant50 * 2.0, 0.001, "A home want of 100 should drain comfort twice as fast as a home want of 50.");
        }

        /// <summary>R25: a completed sleep changes comfort by the placeholder amount - up at home, down on the ground unless the sleeper is a rough sleeper.</summary>
        [Test]
        public void CompletedSleep_ChangesComfort_UpAtHome_DownOnTheGround_UnlessARoughSleeper()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            EntityId keepId = FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            EntityId founderId = people.People.First(r => r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(founderId, out PersonState founder);
            List<EntityId> commonerIds = people.People.Where(r => !r.Value.HomeBuildingId.HasValue).Select(r => r.Key).Take(2).ToList();
            people.TryGetPerson(commonerIds[0], out PersonState groundSleeper);
            people.TryGetPerson(commonerIds[1], out PersonState roughSleeper);
            groundSleeper.RoughSleeper = false; // forced regardless of this commoner's own roll, since the test means to check the non-rough-sleeper ground cost specifically
            roughSleeper.RoughSleeper = true;

            // Pin everyone's position deterministically - the founder exactly on their home's door cell (definitely "at home"), the two Commoners a few cells from the keep (definitely within the ground-sleep radius, and not inside any stockpile, since none exists here) - rather than wherever R12's own idle wandering happened to leave them.
            Assert.IsTrue(buildings.TryGetBuilding(founder.HomeBuildingId.Value, out BuildingState home));
            Assert.IsTrue(buildings.TryGetBuilding(keepId, out BuildingState keep));
            double cellSize = map.CellSizeMeters;
            founder.WorldX = (home.DoorCell.X + 0.5) * cellSize;
            founder.WorldZ = (home.DoorCell.Z + 0.5) * cellSize;
            // South of the door for both - the door sits on the footprint's south edge, so this clears the building immediately; offset in X keeps the two Commoners from sharing a cell.
            groundSleeper.WorldX = (keep.DoorCell.X + 0.5) * cellSize;
            groundSleeper.WorldZ = (keep.DoorCell.Z - 2.5) * cellSize;
            roughSleeper.WorldX = (keep.DoorCell.X + 1.5) * cellSize;
            roughSleeper.WorldZ = (keep.DoorCell.Z - 2.5) * cellSize;

            // A fresh, already-ended Idle action for all three, so the very next tick re-decides cleanly from exactly these pinned positions.
            long tick = simulation.Clock.CurrentTick;
            founder.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };
            groundSleeper.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };
            roughSleeper.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };

            // Nearly full energy, so the sleep completes within a handful of ticks - only the comfort delta on completion is being checked here, not how long sleep itself takes.
            founder.Energy = 99.9;
            groundSleeper.Energy = 99.9;
            roughSleeper.Energy = 99.9;
            founder.Comfort = 50.0;
            groundSleeper.Comfort = 50.0;
            roughSleeper.Comfort = 50.0;
            founder.Goal = PersonGoal.Sleeping;
            groundSleeper.Goal = PersonGoal.Sleeping;
            roughSleeper.Goal = PersonGoal.Sleeping;

            // One combined wait for all three, not sequential ones - all three are processed every tick, so waiting on them one at a time risks letting an earlier one's whole (short) sleep complete before a later one is ever checked as having started.
            RunUntilAllKindsChange(simulation, people, new List<EntityId> { founderId, commonerIds[0], commonerIds[1] }, ActionKind.Idle);

            double homeGain = simulation.Settings.Get(PeopleModule.HomeSleepComfortGainSettingId);
            double groundCost = simulation.Settings.Get(PeopleModule.GroundSleepComfortCostSettingId);

            RunUntilSleepCompletes(simulation, founder, 5000);
            RunUntilSleepCompletes(simulation, groundSleeper, 5000);
            RunUntilSleepCompletes(simulation, roughSleeper, 5000);

            Assert.AreEqual(50.0 + homeGain, founder.Comfort, 0.01, "Sleeping at home should raise comfort by the placeholder amount.");
            Assert.AreEqual(50.0 - groundCost, groundSleeper.Comfort, 0.01, "Sleeping on the ground should cost comfort, unless the sleeper is a rough sleeper.");
            Assert.AreEqual(50.0, roughSleeper.Comfort, 0.01, "A rough sleeper should pay no comfort cost for sleeping on the ground.");
        }

        /// <summary>R25: whichever of hunger, thirst and energy is lowest is served first - three otherwise-idle Commoners, each with a different need the lowest, each end up with the matching goal.</summary>
        [Test]
        public void WhicheverNeedIsLowest_IsServedFirst()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            List<EntityId> commonerIds = people.People.Where(r => !r.Value.HomeBuildingId.HasValue).Select(r => r.Key).Take(3).ToList();
            Assert.AreEqual(3, commonerIds.Count, "Sanity check: at least three homeless Commoners are needed.");

            people.TryGetPerson(commonerIds[0], out PersonState hungriest);
            people.TryGetPerson(commonerIds[1], out PersonState thirstiest);
            people.TryGetPerson(commonerIds[2], out PersonState sleepiest);

            // Within every person's own sleep hours by default (founding starts at tick 0, hour 0, inside the Day preference's 22:00-06:00 window) so the (higher) in-hours sleep threshold of 75 is the one in play.
            hungriest.Hunger = 10.0;
            hungriest.Thirst = 40.0;
            hungriest.Energy = 70.0;

            thirstiest.Hunger = 40.0;
            thirstiest.Thirst = 10.0;
            thirstiest.Energy = 70.0;

            sleepiest.Hunger = 40.0;
            sleepiest.Thirst = 40.0;
            sleepiest.Energy = 10.0;

            // One combined wait, not three sequential ones - all three are processed every tick regardless of which one a helper is "watching", so waiting on them one at a time would let an earlier one finish its whole round trip (seek, arrive, satisfy, re-decide again) before its goal is ever actually checked.
            RunUntilAllGoalsChange(simulation, people, commonerIds, PersonGoal.None);

            Assert.AreEqual(PersonGoal.SeekingFood, hungriest.Goal);
            Assert.AreEqual(PersonGoal.SeekingWater, thirstiest.Goal);
            Assert.AreEqual(PersonGoal.Sleeping, sleepiest.Goal);
        }

        /// <summary>R25: a sleeper wakes early only if hunger or thirst reaches zero - thirst merely dropping below its own soft threshold never interrupts a sleep in progress.</summary>
        [Test]
        public void Sleeper_WakesEarly_OnlyWhenHungerOrThirstReachesZero()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            EntityId commonerId = people.People.First(r => !r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(commonerId, out PersonState person);

            person.Energy = 10.0;
            person.Goal = PersonGoal.Sleeping;

            // R27a: a Commoner spawns right next to the keep door, which a ground sleeper may no longer use - so this may take an extra Walk leg before actually lying down, not necessarily the very first decision.
            for (int i = 0; i < 2000 && person.CurrentAction.Kind != ActionKind.Sleeping; i++)
            {
                simulation.Step();
            }

            Assert.AreEqual(ActionKind.Sleeping, person.CurrentAction.Kind, "Sanity check: should actually be sleeping now.");

            person.Thirst = 5.0; // below the soft drink threshold, but not zero
            for (int i = 0; i < 20; i++)
            {
                simulation.Step();
            }

            Assert.AreEqual(PersonGoal.Sleeping, person.Goal, "A soft (non-zero) thirst must never wake a sleeper early.");
            Assert.AreEqual(ActionKind.Sleeping, person.CurrentAction.Kind);

            person.Thirst = 0.0;
            simulation.Step();

            Assert.AreEqual(PersonGoal.SeekingWater, person.Goal, "Thirst reaching zero must wake a sleeper immediately.");
        }

        /// <summary>R25: a homeless sleeper's ground cell is always within the placeholder radius of the keep, and never inside a stockpile - even when a stockpile covers the cells nearest the keep's own door.</summary>
        [Test]
        public void HomelessSleeper_PicksAGroundCell_WithinRadiusOfTheKeep_NeverInsideAStockpile()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            EntityId keepId = buildings.PlaceBuilding(BuildingsModule.KeepContentId, centerX, centerZ, 12, 12);
            Assert.IsTrue(buildings.TryGetBuilding(keepId, out BuildingState keep));

            // Covers the keep's own door cell neighborhood, so the nearest free cells to the keep are deliberately unusable for ground sleep - the search must skip past it.
            PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX, centerZ, 8, 8);

            people.SpawnFoundersInside(keepId);

            EntityId commonerId = people.People.First(r => !r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(commonerId, out PersonState person);

            person.Energy = 10.0;
            RunOneDecisionCycle(simulation, people, commonerId);

            double radiusMeters = simulation.Settings.Get(PeopleModule.GroundSleepRadiusMetersSettingId);
            CellCoord keepDoor = keep.DoorCell;

            CellCoord targetCell = person.CurrentAction.Kind == ActionKind.Sleeping
                ? map.WorldToCell(person.WorldX, person.WorldZ)
                : person.CurrentAction.TargetCell;

            Assert.IsFalse(zones.Zones.Any(z => z.Value.Cells.Contains(targetCell)), "The chosen ground sleep cell must never be inside a stockpile.");

            double cellSize = map.CellSizeMeters;
            double dx = (targetCell.X - keepDoor.X) * cellSize;
            double dz = (targetCell.Z - keepDoor.Z) * cellSize;
            double distance = System.Math.Sqrt(dx * dx + dz * dz);

            Assert.LessOrEqual(distance, radiusMeters + cellSize, "The chosen ground sleep cell should be within the placeholder radius of the keep.");
        }

        /// <summary>R26: a scout coming within the found radius of a stone records both items a stone gives (rocks and flint, found together) - the right finder and the right in-game tick for each - and the matching Resources discovery entry; a resource nobody's come near (here, trees) stays unfound.</summary>
        [Test]
        public void Scouting_FindingAStone_RecordsTheFinderAndTick_ForBothRocksAndFlint()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);
            var resources = (ResourcesModule)modules.First(m => m is ResourcesModule);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            FoundKingdom(map, buildings, people);

            CellCoord? stoneCell = null;
            ChunkCoord centerChunk = map.WorldToChunk(centerX, centerZ);
            for (int dx = -3; dx <= 3 && !stoneCell.HasValue; dx++)
            {
                for (int dz = -3; dz <= 3 && !stoneCell.HasValue; dz++)
                {
                    ChunkData chunk = map.GetOrCreateChunk(new ChunkCoord(centerChunk.X + dx, centerChunk.Z + dz));
                    foreach (ChunkPlacement placement in chunk.Placements)
                    {
                        if (placement.Kind == PlacementKind.Stone)
                        {
                            stoneCell = placement.Cell;
                            break;
                        }
                    }
                }
            }

            Assert.IsTrue(stoneCell.HasValue, "Sanity check: expected a stone near the keep.");

            EntityId scoutId = people.People.First(r => !r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(scoutId, out PersonState scout);

            double cellSize = map.CellSizeMeters;
            scout.WorldX = (stoneCell.Value.X + 0.5) * cellSize;
            scout.WorldZ = (stoneCell.Value.Z + 0.5) * cellSize;
            scout.Goal = PersonGoal.Scouting;

            simulation.Step();
            long tickOfFind = simulation.Clock.CurrentTick;

            Assert.IsTrue(resources.TryGetFound("item.rock", out FoundResourceEntry rockEntry));
            Assert.AreEqual(scout.Name, rockEntry.FinderName);
            Assert.AreEqual(tickOfFind, rockEntry.FoundTick);

            Assert.IsTrue(resources.TryGetFound("item.flint", out FoundResourceEntry flintEntry));
            Assert.AreEqual(scout.Name, flintEntry.FinderName);
            Assert.AreEqual(tickOfFind, flintEntry.FoundTick);

            Assert.IsFalse(resources.IsFound("item.stick"), "Nothing near a tree happened here - sticks must still be unfound.");
        }

        /// <summary>R27: a homeless Commoner, with nothing more urgent to do, only goes to gather for the stockpile once hired as a Forager - but still delivers whatever's already carried even without the job.</summary>
        [Test]
        public void Commoner_OnlyForagesForTheStockpile_OnceHiredAsAForager()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var resources = (ResourcesModule)modules.First(m => m is ResourcesModule);
            var jobs = (JobsModule)modules.First(m => m is JobsModule);

            // Nobody should scout or haul in this test - it's about the Forager job specifically.
            simulation.Settings.Set(PeopleModule.AdventureAmbitionChanceSettingId, 0.0);
            jobs.SetWanted(JobKind.Scout, 0);

            FoundKingdom(map, buildings, people);
            (double homeX, double homeZ) = map.ComputeSection1StartingPoint();
            PlaceZone(zones, map, ZonesModule.StockpileTypeId, homeX + 20, homeZ, 10, 10);

            resources.TryRecordFind("item.grub", "Setup", 0);

            EntityId commonerId = people.People.First(r => !r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(commonerId, out PersonState commoner);
            commoner.Hunger = 100.0;
            commoner.Thirst = 100.0;
            commoner.Energy = 100.0;
            commoner.Comfort = 100.0;
            commoner.DislikedSkillIds.Remove(PeopleModule.ForagingSkillId);

            for (int i = 0; i < 2000; i++)
            {
                simulation.Step();
            }

            Assert.AreNotEqual(PersonGoal.ForagingForStockpile, commoner.Goal, "Without the Forager job, nobody should go gather for the stockpile on their own.");

            // Already carrying some, regardless of employment - delivering it must still work.
            commoner.AddCarried("item.grub", 5);
            commoner.Goal = PersonGoal.None;

            for (int i = 0; i < 2000 && commoner.CarriedAmountOf("item.grub") > 0; i++)
            {
                simulation.Step();
            }

            Assert.AreEqual(0, commoner.CarriedAmountOf("item.grub"), "A carrier must still deliver what they're already holding, job or no job.");

            // Hire enough Foragers that this Commoner (who no longer dislikes foraging) gets the job too.
            jobs.SetWanted(JobKind.Forager, 100);
            commoner.Goal = PersonGoal.None;

            for (int i = 0; i < 5000 && commoner.Goal != PersonGoal.ForagingForStockpile; i++)
            {
                simulation.Step();
            }

            Assert.AreEqual(JobKind.Forager, jobs.GetJobOf(commonerId), "This Commoner should have been hired as a Forager.");
            Assert.AreEqual(PersonGoal.ForagingForStockpile, commoner.Goal, "Once hired, gathering more should be chosen as work.");
        }

        /// <summary>R26: with nobody alive actually holding the adventure ambition (as if every real adventurer had been removed), exactly one non-Monarch person quietly stands in as an acting scout, so there's always at least one.</summary>
        [Test]
        public void WithNoAdventurer_OneNonMonarchPersonStandsIn_AsAnActingScout()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            simulation.Settings.Set(PeopleModule.AdventureAmbitionChanceSettingId, 0.0);

            FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            // Full needs and a fresh, already-ended Idle action for everyone - so nobody is still mid-way through a long home sleep (locked in before this override) when the search below starts.
            long tick = simulation.Clock.CurrentTick;
            foreach (PersonState person in people.People.Select(r => r.Value))
            {
                Assert.IsFalse(person.AdventureAmbition, "Sanity check: nobody should have rolled the real ambition.");
                person.Hunger = 100.0;
                person.Thirst = 100.0;
                person.Energy = 100.0;
                person.Goal = PersonGoal.None;
                person.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };
            }

            List<PersonState> scouts = new List<PersonState>();
            for (int i = 0; i < 3000; i++)
            {
                simulation.Step();
                scouts = people.People.Select(r => r.Value).Where(p => p.Goal == PersonGoal.Scouting).ToList();
                if (scouts.Count > 0)
                {
                    break;
                }
            }

            Assert.AreEqual(1, scouts.Count, "Exactly one quiet stand-in should be scouting.");
            Assert.AreNotEqual(PersonRole.Monarch, scouts[0].Role, "The Monarch never stands in as the acting scout.");
        }

        /// <summary>R26a: even when a founder is already sleepy enough to need sleep the moment they're released from founding, everyone still waiting inside the keep leaves within the original (5000-tick) budget - home sleep no longer parks anyone on the door, so it can no longer stall the queue behind them.</summary>
        [Test]
        public void EveryoneStillInsideAtFounding_LeavesWithinTheOriginalBudget_EvenWhenAFounderIsAlreadySleepy()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            PersonState sleepyFounder = people.People.Select(r => r.Value).First(p => p.HomeBuildingId.HasValue && p.Role != PersonRole.Monarch);
            sleepyFounder.Energy = 5.0;

            // Default (5000-tick) budget - Assert.Fail inside the helper if it's not enough.
            RunUntilEveryoneHasLeftTheKeep(simulation, people);
        }

        /// <summary>R26a: a founder sleeping at home goes inside the keep (not drawn, holding no cell) rather than sitting on the door - and the door stays free the whole time, so a second person who also needs to sleep at the same keep can still walk right up to it.</summary>
        [Test]
        public void HomeSleeper_GoesInside_AndTheDoorCellStaysFreeForTheNextSleeper()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            EntityId keepId = FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            Assert.IsTrue(buildings.TryGetBuilding(keepId, out BuildingState keep));
            double cellSize = map.CellSizeMeters;

            List<EntityId> homedIds = people.People.Where(r => r.Value.HomeBuildingId.HasValue).Select(r => r.Key).Take(2).ToList();
            Assert.AreEqual(2, homedIds.Count, "Sanity check: at least two homed people (Monarch + a founder) are needed.");
            people.TryGetPerson(homedIds[0], out PersonState first);
            people.TryGetPerson(homedIds[1], out PersonState second);

            long tick = simulation.Clock.CurrentTick;
            first.WorldX = (keep.DoorCell.X + 0.5) * cellSize;
            first.WorldZ = (keep.DoorCell.Z + 0.5) * cellSize;
            first.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };
            first.Energy = 0.0;
            first.Hunger = 100.0;
            first.Thirst = 100.0;
            first.Goal = PersonGoal.Sleeping;

            RunUntilAllKindsChange(simulation, people, new List<EntityId> { homedIds[0] }, ActionKind.Idle);
            Assert.AreEqual(ActionKind.SleepingInside, first.CurrentAction.Kind, "Sanity check: the first sleeper should be asleep inside now.");

            // The second person, a few cells away (not yet at the door), now also needs to sleep at the same keep - while the first is still asleep inside.
            second.WorldX = (keep.DoorCell.X + 0.5) * cellSize;
            second.WorldZ = (keep.DoorCell.Z - 2.5) * cellSize;
            second.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };
            second.Energy = 10.0;
            second.Hunger = 100.0;
            second.Thirst = 100.0;
            second.Goal = PersonGoal.Sleeping;

            RunUntilAllKindsChange(simulation, people, new List<EntityId> { homedIds[1] }, ActionKind.Idle);

            Assert.AreEqual(ActionKind.SleepingInside, first.CurrentAction.Kind, "Sanity check: the first sleeper should still be asleep inside.");
            Assert.AreEqual(ActionKind.Walk, second.CurrentAction.Kind, "The second sleeper should be walking home - the door must still be reachable.");
            Assert.AreEqual(keep.DoorCell, second.CurrentAction.TargetCell);
            Assert.AreNotEqual("Someone - or something - is already there.", second.CurrentAction.Thought, "The door must stay free even while someone else sleeps inside.");
        }

        /// <summary>R26a: a home sleeper wakes once energy is restored and comes back out exactly through the door, rather than appearing somewhere else.</summary>
        [Test]
        public void HomeSleeper_WakesAndComesBackOutThroughTheDoor()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            EntityId keepId = FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            Assert.IsTrue(buildings.TryGetBuilding(keepId, out BuildingState keep));
            double cellSize = map.CellSizeMeters;

            EntityId founderId = people.People.First(r => r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(founderId, out PersonState founder);

            long tick = simulation.Clock.CurrentTick;
            founder.WorldX = (keep.DoorCell.X + 0.5) * cellSize;
            founder.WorldZ = (keep.DoorCell.Z + 0.5) * cellSize;
            founder.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };
            founder.Energy = 99.9; // nearly full, so sleep completes within a handful of ticks
            founder.Hunger = 100.0;
            founder.Thirst = 100.0;
            founder.Goal = PersonGoal.Sleeping;

            RunUntilAllKindsChange(simulation, people, new List<EntityId> { founderId }, ActionKind.Idle);
            Assert.AreEqual(ActionKind.SleepingInside, founder.CurrentAction.Kind, "Sanity check: should be asleep inside now.");

            RunUntilAllKindsChange(simulation, people, new List<EntityId> { founderId }, ActionKind.SleepingInside);

            Assert.AreEqual(100.0, founder.Energy, 0.01, "Waking should restore full energy.");
            Assert.AreEqual(keep.DoorCell, map.WorldToCell(founder.WorldX, founder.WorldZ), "Waking should bring the founder back out exactly through the door.");
        }

        /// <summary>R26a: a founder saved and loaded mid-sleep inside the keep comes back exactly as they were, and continuing afterward (through waking and coming back out the door) still matches continuing the original, unbroken.</summary>
        [Test]
        public void SaveAndLoad_WhileSleepingInsideTheKeep_SurvivesTheRoundTripAndKeepsMatchingAfterward()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            EntityId keepId = FoundKingdom(map, buildings, people);
            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            Assert.IsTrue(buildings.TryGetBuilding(keepId, out BuildingState keep));
            double cellSize = map.CellSizeMeters;

            EntityId founderId = people.People.First(r => r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(founderId, out PersonState founder);

            long tick = simulation.Clock.CurrentTick;
            founder.WorldX = (keep.DoorCell.X + 0.5) * cellSize;
            founder.WorldZ = (keep.DoorCell.Z + 0.5) * cellSize;
            founder.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };
            founder.Energy = 10.0;
            founder.Hunger = 100.0;
            founder.Thirst = 100.0;
            founder.Goal = PersonGoal.Sleeping;

            RunUntilAllKindsChange(simulation, people, new List<EntityId> { founderId }, ActionKind.Idle);
            Assert.AreEqual(ActionKind.SleepingInside, founder.CurrentAction.Kind, "Sanity check: should be asleep inside now.");

            List<(EntityId Id, PersonState State)> before = people.People.Select(r => (r.Key, r.Value)).ToList();

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = before.Count }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            (Simulation loaded, LoadReport _) = GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            List<(EntityId Id, PersonState State)> after = peopleAfter.People.Select(r => (r.Key, r.Value)).ToList();
            Assert.AreEqual(before.Count, after.Count);
            for (int i = 0; i < before.Count; i++)
            {
                AssertSameActionState(before[i].State, after[i].State);
            }

            for (int i = 0; i < 2000; i++)
            {
                simulation.Step();
                loaded.Step();
            }

            Assert.AreEqual(simulation.ComputeStateHash(), loaded.ComputeStateHash());
        }

        /// <summary>R27a: a homeless person's ground sleep cell keeps clear of the stockpile buffer (not just the stockpile itself) and of the keep's own door - the two gaps a sleeper could otherwise camp in for hours, blocking a delivery's stand cell or the keep's own doorway.</summary>
        [Test]
        public void HomelessSleeper_NeverPicksACellNearAStockpile_OrNextToABuildingDoor()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            EntityId keepId = buildings.PlaceBuilding(BuildingsModule.KeepContentId, centerX, centerZ, 12, 12);
            Assert.IsTrue(buildings.TryGetBuilding(keepId, out BuildingState keep));

            EntityId stockpileId = PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + 10, centerZ, 4, 4);
            Assert.IsTrue(zones.TryGetZone(stockpileId, out ZoneState stockpile));

            people.SpawnFoundersInside(keepId);

            EntityId commonerId = people.People.First(r => !r.Value.HomeBuildingId.HasValue).Key;
            people.TryGetPerson(commonerId, out PersonState person);

            person.Energy = 10.0;
            RunOneDecisionCycle(simulation, people, commonerId);

            CellCoord targetCell = person.CurrentAction.Kind == ActionKind.Sleeping
                ? map.WorldToCell(person.WorldX, person.WorldZ)
                : person.CurrentAction.TargetCell;

            int bufferCells = (int)simulation.Settings.Get(PeopleModule.GroundSleepStockpileBufferCellsSettingId);
            foreach (CellCoord stockpileCell in stockpile.Cells)
            {
                int chebyshev = Math.Max(Math.Abs(targetCell.X - stockpileCell.X), Math.Abs(targetCell.Z - stockpileCell.Z));
                Assert.Greater(chebyshev, bufferCells, "The chosen ground sleep cell must keep clear of the stockpile buffer.");
            }

            int doorChebyshev = Math.Max(Math.Abs(targetCell.X - keep.DoorCell.X), Math.Abs(targetCell.Z - keep.DoorCell.Z));
            Assert.Greater(doorChebyshev, 1, "The chosen ground sleep cell must not be on or next to a building's door.");
        }

        /// <summary>R27a: the exact reported bug, forced directly - a hauler's only free loose item sits on a cell another person already occupies and never leaves. Before this fix, StartWalk failed instantly every tick with "someone - or something - is already there," freezing the hauler in place forever; now they wait for a spot to free up (R13b) instead of spinning on the same failed walk every tick, so the "List stuck people" cheat never flags them even though the item stays permanently out of reach.</summary>
        [Test]
        public void HaulerPermanentlyBlockedOnTheLooseItemCell_NeverEndsUpStuck()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var looseItems = (LooseItemsModule)modules.First(m => m is LooseItemsModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            FoundKingdom(map, buildings, people);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            CellCoord nearCell = map.WorldToCell(centerX + 10, centerZ);
            EntityId looseItemId = looseItems.DropItem("item.grub", 3, nearCell);
            Assert.IsTrue(looseItems.TryGetItem(looseItemId, out LooseItemState looseItem));

            List<EntityId> ids = people.People.Select(r => r.Key).ToList();
            EntityId haulerId = ids[0];
            EntityId blockerId = ids[1];
            people.TryGetPerson(haulerId, out PersonState hauler);
            people.TryGetPerson(blockerId, out PersonState blocker);

            double cellSize = map.CellSizeMeters;
            long tick = simulation.Clock.CurrentTick;

            // The blocker plants themselves exactly on the loose item's cell and never moves.
            blocker.WorldX = (looseItem.Cell.X + 0.5) * cellSize;
            blocker.WorldZ = (looseItem.Cell.Z + 0.5) * cellSize;
            blocker.ReservedCell = looseItem.Cell;
            blocker.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 100000, CurrentTickForProgress = tick };

            hauler.Goal = PersonGoal.HaulingLooseItem;
            hauler.HaulingLooseItemId = looseItemId;
            hauler.CurrentAction = new PersonAction { Kind = ActionKind.Idle, StartTick = tick, DurationTicks = 0, CurrentTickForProgress = tick };

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 9 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            (Simulation loaded, LoadReport _) = GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);
            Assert.IsTrue(peopleAfter.TryGetPerson(haulerId, out PersonState loadedHauler));

            for (int i = 0; i < 2000; i++)
            {
                loaded.Step();
                Assert.AreEqual("Nobody is stuck.", peopleAfter.ListStuckPeopleReport(), $"The hauler must never be left standing still on the blocked walk at tick {i}.");
            }
        }

        /// <summary>R27a: the general safety net, tested directly - a Walk already recorded as having made no progress for the full stuck threshold drops itself on the very next tick, rather than ever being left standing still indefinitely (whatever the original cause).</summary>
        [Test]
        public void WalkMakingNoProgressPastTheStuckThreshold_DropsItselfOnTheNextTick()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var map = (MapModule)modules.First(m => m is MapModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            FoundKingdom(map, buildings, people);

            EntityId personId = people.People.First().Key;
            people.TryGetPerson(personId, out PersonState person);

            double stuckSeconds = simulation.Settings.Get(PeopleModule.WalkStuckSecondsSettingId);
            double gameMinutesPerRealSecondAt1x = simulation.Settings.Get("setting.time.speed_1x_game_minutes_per_real_second");
            long ticksPerSecondAt1x = (long)Math.Round(gameMinutesPerRealSecondAt1x * CalendarConstants.TicksPerMinute);
            long thresholdTicks = Math.Max(1, (long)Math.Round(stuckSeconds * ticksPerSecondAt1x));

            long tick = simulation.Clock.CurrentTick;
            person.Goal = PersonGoal.None;
            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Walk,
                Thought = "Someone - or something - is already there.",
                StartTick = tick - thresholdTicks,
                TotalDistanceMeters = 0,
                CurrentTickForProgress = tick
            };

            // Already recorded as stuck in place since before the threshold - the next tick should cross it.
            person.WalkStuckSinceTick = tick - thresholdTicks;
            person.WalkStuckAtWorldX = person.WorldX;
            person.WalkStuckAtWorldZ = person.WorldZ;

            simulation.Step();

            Assert.AreNotEqual(ActionKind.Walk, person.CurrentAction.Kind, "A walk making no progress for longer than the stuck threshold must drop itself rather than keep standing still.");
        }

        /// <summary>R27a: an integration-level check of the whole fix - a long run with several people, several small stockpiles, and real night sleeping (ground and, for founders, at home) ends with the "List stuck people" cheat reporting nobody, the same cheat William uses by hand.</summary>
        [Test]
        public void LongRunWithManyPeopleAndStockpilesAndNightSleeping_EndsWithNobodyStuck()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var map = (MapModule)modules.First(m => m is MapModule);
            var buildings = (BuildingsModule)modules.First(m => m is BuildingsModule);
            var zones = (ZonesModule)modules.First(m => m is ZonesModule);
            var people = (PeopleModule)modules.First(m => m is PeopleModule);

            (double centerX, double centerZ) = map.ComputeSection1StartingPoint();
            FoundKingdom(map, buildings, people);

            foreach ((double offsetX, double offsetZ) in new[] { (15.0, 0.0), (-15.0, 0.0), (0.0, 15.0), (0.0, -15.0) })
            {
                PlaceZone(zones, map, ZonesModule.StockpileTypeId, centerX + offsetX, centerZ + offsetZ, 2, 4);
            }

            RunUntilEveryoneHasLeftTheKeep(simulation, people);

            for (int tick = 0; tick < 30000; tick++)
            {
                simulation.Step();
            }

            Assert.AreEqual("Nobody is stuck.", people.ListStuckPeopleReport());
        }

        /// <summary>R27a: a person saved and loaded while partway (not yet past the threshold) into being recorded as stuck on a Walk comes back exactly as they were, and continuing afterward still matches continuing the original, unbroken - the stuck-walk safety net must drop at the same tick either way.</summary>
        [Test]
        public void SaveAndLoad_MidWalkStuckTracking_SurvivesTheRoundTripAndKeepsMatchingAfterward()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, BuildingsModule buildings, PeopleModule people) = BuildNewGame(core);
            FoundKingdom(map, buildings, people);

            EntityId personId = people.People.First().Key;
            people.TryGetPerson(personId, out PersonState person);

            long tick = simulation.Clock.CurrentTick;
            CellCoord here = map.WorldToCell(person.WorldX, person.WorldZ);

            person.Goal = PersonGoal.None;
            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Walk,
                Thought = "Someone - or something - is already there.",
                StartTick = tick,
                TargetCell = here,
                TotalDistanceMeters = 0,
                CurrentTickForProgress = tick
            };

            // Partway into being stuck - well short of the threshold, so the round trip itself must not be what resolves it.
            person.WalkStuckSinceTick = tick - 3;
            person.WalkStuckAtWorldX = person.WorldX;
            person.WalkStuckAtWorldZ = person.WorldZ;

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 9 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            (Simulation loaded, LoadReport _) = GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var peopleAfter = (PeopleModule)loadedModules.First(m => m is PeopleModule);

            Assert.IsTrue(peopleAfter.TryGetPerson(personId, out PersonState loadedPerson));
            Assert.AreEqual(person.WalkStuckSinceTick, loadedPerson.WalkStuckSinceTick, "WalkStuckSinceTick must survive the round trip exactly, or an interrupted run would drop the stuck walk at a different tick than an unbroken one.");
            Assert.AreEqual(person.WalkStuckAtWorldX, loadedPerson.WalkStuckAtWorldX);
            Assert.AreEqual(person.WalkStuckAtWorldZ, loadedPerson.WalkStuckAtWorldZ);

            for (int i = 0; i < 500; i++)
            {
                simulation.Step();
                loaded.Step();
            }

            Assert.AreEqual(simulation.ComputeStateHash(), loaded.ComputeStateHash());
        }

        /// <summary>Advances the simulation one tick at a time, up to a generous bound, until the given person's current action changes kind (the one decision cycle that follows their current Idle/Walk ending) - without relying on any particular Idle wait length.</summary>
        private static void RunOneDecisionCycle(Simulation simulation, PeopleModule people, EntityId id)
        {
            people.TryGetPerson(id, out PersonState person);
            ActionKind startingKind = person.CurrentAction?.Kind ?? ActionKind.Idle;
            PersonGoal startingGoal = person.Goal;

            for (int i = 0; i < 2000; i++)
            {
                simulation.Step();
                if (person.CurrentAction.Kind != startingKind || person.Goal != startingGoal)
                {
                    return;
                }
            }

            Assert.Fail("The person's action/goal never changed within the tick budget.");
        }

        /// <summary>Advances the simulation one tick at a time, up to a generous bound, until every one of the given people's current action Kind has moved away from startingKind - checking all of them together on every tick, for the same reason as RunUntilAllGoalsChange.</summary>
        private static void RunUntilAllKindsChange(Simulation simulation, PeopleModule people, List<EntityId> ids, ActionKind startingKind)
        {
            for (int i = 0; i < 2000; i++)
            {
                simulation.Step();

                bool allChanged = true;
                foreach (EntityId id in ids)
                {
                    people.TryGetPerson(id, out PersonState person);
                    if (person.CurrentAction.Kind == startingKind)
                    {
                        allChanged = false;
                        break;
                    }
                }

                if (allChanged)
                {
                    return;
                }
            }

            Assert.Fail("Not everyone's action kind changed within the tick budget.");
        }

        /// <summary>Advances the simulation one tick at a time, up to a generous bound, until every one of the given people's Goal has moved away from startingGoal - checking all of them together on every tick, so none of them can run its whole round trip (and re-decide again) before the others are even checked.</summary>
        private static void RunUntilAllGoalsChange(Simulation simulation, PeopleModule people, List<EntityId> ids, PersonGoal startingGoal)
        {
            for (int i = 0; i < 2000; i++)
            {
                simulation.Step();

                bool allChanged = true;
                foreach (EntityId id in ids)
                {
                    people.TryGetPerson(id, out PersonState person);
                    if (person.Goal == startingGoal)
                    {
                        allChanged = false;
                        break;
                    }
                }

                if (allChanged)
                {
                    return;
                }
            }

            Assert.Fail("Not everyone's goal changed within the tick budget.");
        }

        /// <summary>Advances the simulation until the given person's sleep (ground Sleeping, or home SleepingInside) has completed and they've moved on to something else, up to maxTicks.</summary>
        private static void RunUntilSleepCompletes(Simulation simulation, PersonState person, int maxTicks)
        {
            for (int i = 0; i < maxTicks; i++)
            {
                if (person.CurrentAction.Kind != ActionKind.Sleeping && person.CurrentAction.Kind != ActionKind.SleepingInside)
                {
                    return;
                }

                simulation.Step();
            }

            Assert.Fail("The person's sleep never completed within the tick budget.");
        }

        #endregion
    }
}
