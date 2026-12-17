using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using TheEmptying.Core;
using TheEmptying.Core.Content;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Startup;
using TheEmptying.Modules.Fog;
using TheEmptying.Modules.Map;
using TheEmptying.Presentation;
using TheEmptying.Tests.EditMode.Startup;

namespace TheEmptying.Tests.EditMode.Modules
{
    /// <summary>R31: fog of war settings, the starting view, sight revealing and un-revealing (Explored, never back to Unexplored), the debug cheats, and the save/load round trip - all against the real shipped content.</summary>
    public class FogModuleTests
    {
        private static (Simulation Simulation, MapModule Map, FogModule Fog) BuildNewGame(TempCoreContentCopy core, ulong seed = 1)
        {
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(seed, new[] { core.FolderPath }, modules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            return (
                simulation,
                (MapModule)modules.First(m => m is MapModule),
                (FogModule)modules.First(m => m is FogModule));
        }

        /// <summary>A point guaranteed well away from the starting site - at least a quarter of the world's width from it, inset from the world's own edges.</summary>
        private static (double X, double Z) FarPointFrom(MapModule map, double startX, double startZ)
        {
            double x = startX < map.WorldWidthMeters / 2 ? map.WorldWidthMeters - 50 : 50;
            double z = startZ < map.WorldDepthMeters / 2 ? map.WorldDepthMeters - 50 : 50;

            double dx = x - startX;
            double dz = z - startZ;
            Assert.Greater(Math.Sqrt(dx * dx + dz * dz), map.WorldWidthMeters / 4, "Sanity check: the chosen far point should be well away from the starting site.");

            return (x, z);
        }

        [TestCase(FogModule.SquareSizeMetersSettingId, SettingValueType.Number, 8.0, 1.0, 64.0, "Fog")]
        [TestCase(FogModule.SightRadiusMetersSettingId, SettingValueType.Number, 30.0, 1.0, 500.0, "Fog")]
        [TestCase(FogModule.StartingRevealRadiusMetersSettingId, SettingValueType.Number, 100.0, 1.0, 2000.0, "Fog")]
        [TestCase(FogModule.UpdateIntervalTicksSettingId, SettingValueType.Integer, 10.0, 1.0, 600.0, "Fog")]
        public void Setting_LoadsFromRealContent_WithExpectedDefaultRangeAndCategory(
            string settingId, SettingValueType expectedType, double expectedDefault, double expectedMinimum, double expectedMaximum, string expectedCategory)
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, _, _) = BuildNewGame(core);

            Assert.IsTrue(simulation.Settings.TryGetDefinition(settingId, out SettingDefinition definition), $"Expected '{settingId}' to be declared.");
            Assert.AreEqual(expectedType, definition.ValueType);
            Assert.AreEqual(expectedDefault, definition.Default);
            Assert.AreEqual(expectedMinimum, definition.Minimum);
            Assert.AreEqual(expectedMaximum, definition.Maximum);
            Assert.AreEqual(expectedCategory, definition.Category);
            Assert.AreEqual(expectedDefault, simulation.Settings.Get(settingId), "The live value should start at the default.");
        }

        [Test]
        public void NewGame_StartingReveal_IsVisibleNearTheSite_AndUnexploredFarAway()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, FogModule fog) = BuildNewGame(core);

            (double startX, double startZ) = map.ComputeSection1StartingPoint();
            Assert.AreEqual(FogVisibility.Visible, fog.StateAt(startX, startZ));

            (double farX, double farZ) = FarPointFrom(map, startX, startZ);
            Assert.AreEqual(FogVisibility.Unexplored, fog.StateAt(farX, farZ));
        }

        [Test]
        public void Sight_RevealsASquare_WhichBecomesExploredOnceLeft_AndNeverReturnsToUnexplored()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, FogModule fog) = BuildNewGame(core);

            (double startX, double startZ) = map.ComputeSection1StartingPoint();
            (double farX, double farZ) = FarPointFrom(map, startX, startZ);

            fog.SightSourceProvider = () => new[] { (farX, farZ) };
            fog.RecomputeVisibility();
            Assert.AreEqual(FogVisibility.Visible, fog.StateAt(farX, farZ), "In sight, it should be Visible.");

            fog.SightSourceProvider = () => Array.Empty<(double, double)>();
            fog.RecomputeVisibility();
            Assert.AreEqual(FogVisibility.Explored, fog.StateAt(farX, farZ), "Left alone, it should fall back to Explored, not Unexplored.");

            for (int i = 0; i < 5; i++)
            {
                fog.RecomputeVisibility();
                Assert.AreEqual(FogVisibility.Explored, fog.StateAt(farX, farZ), "Explored must never revert to Unexplored.");
            }
        }

        [Test]
        public void SaveAndLoad_ExploredState_SurvivesTheRoundTrip()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, FogModule fogBefore) = BuildNewGame(core);

            (double startX, double startZ) = map.ComputeSection1StartingPoint();
            (double exploredX, double exploredZ) = FarPointFrom(map, startX, startZ);
            double neverSeenX = map.WorldWidthMeters / 2;
            double neverSeenZ = map.WorldDepthMeters / 2;

            fogBefore.SightSourceProvider = () => new[] { (exploredX, exploredZ) };
            fogBefore.RecomputeVisibility();
            fogBefore.SightSourceProvider = () => Array.Empty<(double, double)>();
            fogBefore.RecomputeVisibility();

            Assert.AreEqual(FogVisibility.Explored, fogBefore.StateAt(exploredX, exploredZ));

            using var stream = new MemoryStream();
            GameSave.Save(simulation, new SaveHeaderInfo { KingdomName = "K", Population = 0 }, stream);
            stream.Position = 0;

            IModule[] loadedModules = ModuleCatalog.CreateModules();
            GameSave.Load(stream, new[] { core.FolderPath }, loadedModules, contentAssets: TempCoreContentCopy.LoadRealContentAssets());
            var fogAfter = (FogModule)loadedModules.First(m => m is FogModule);

            Assert.AreEqual(FogVisibility.Explored, fogAfter.StateAt(exploredX, exploredZ), "An explored square must survive a save and load.");
            Assert.AreEqual(FogVisibility.Explored, fogAfter.StateAt(startX, startZ), "The starting reveal must survive a save and load.");

            if (Math.Abs(neverSeenX - exploredX) > 200 || Math.Abs(neverSeenZ - exploredZ) > 200)
            {
                Assert.AreEqual(FogVisibility.Unexplored, fogAfter.StateAt(neverSeenX, neverSeenZ), "A square nobody ever saw must stay Unexplored.");
            }
        }

        [Test]
        public void DebugRevealEverythingExplored_MarksEverythingExplored_ButNotVisible()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, FogModule fog) = BuildNewGame(core);

            (double startX, double startZ) = map.ComputeSection1StartingPoint();
            (double farX, double farZ) = FarPointFrom(map, startX, startZ);

            Assert.AreEqual(FogVisibility.Unexplored, fog.StateAt(farX, farZ));

            fog.DebugRevealEverythingExplored();

            Assert.AreEqual(FogVisibility.Explored, fog.StateAt(farX, farZ));
        }

        [Test]
        public void DebugShowAllVisible_ShowsEverythingAsVisible_UntilTurnedOff()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, FogModule fog) = BuildNewGame(core);

            (double startX, double startZ) = map.ComputeSection1StartingPoint();
            (double farX, double farZ) = FarPointFrom(map, startX, startZ);

            Assert.AreEqual(FogVisibility.Unexplored, fog.StateAt(farX, farZ));

            fog.DebugShowAllVisible = true;
            Assert.AreEqual(FogVisibility.Visible, fog.StateAt(farX, farZ));

            fog.DebugShowAllVisible = false;
            Assert.AreEqual(FogVisibility.Unexplored, fog.StateAt(farX, farZ));
        }

        [Test]
        public void DebugResetFog_KeepsOnlyTheStartingViewAndCurrentSight()
        {
            using var core = new TempCoreContentCopy();
            (Simulation simulation, MapModule map, FogModule fog) = BuildNewGame(core);

            (double startX, double startZ) = map.ComputeSection1StartingPoint();
            (double leftBehindX, double leftBehindZ) = FarPointFrom(map, startX, startZ);
            double stillWatchedX = Math.Min(startX, leftBehindX) + Math.Abs(startX - leftBehindX) / 2;
            double stillWatchedZ = Math.Min(startZ, leftBehindZ) + Math.Abs(startZ - leftBehindZ) / 2;

            // Explore (and leave) one square, and keep a sight source actively watching a different one.
            fog.SightSourceProvider = () => new[] { (leftBehindX, leftBehindZ) };
            fog.RecomputeVisibility();
            fog.SightSourceProvider = () => Array.Empty<(double, double)>();
            fog.RecomputeVisibility();
            Assert.AreEqual(FogVisibility.Explored, fog.StateAt(leftBehindX, leftBehindZ), "Sanity check before reset.");

            fog.SightSourceProvider = () => new[] { (stillWatchedX, stillWatchedZ) };

            fog.DebugResetFog();

            Assert.AreEqual(FogVisibility.Explored, fog.StateAt(startX, startZ), "The starting view should still be there after a reset.");
            Assert.AreEqual(FogVisibility.Visible, fog.StateAt(stillWatchedX, stillWatchedZ), "Whatever's in sight right now should still be Visible after a reset.");
            Assert.AreEqual(FogVisibility.Unexplored, fog.StateAt(leftBehindX, leftBehindZ), "A square only explored before the reset, not part of the starting view or current sight, should be forgotten.");
        }
    }
}
