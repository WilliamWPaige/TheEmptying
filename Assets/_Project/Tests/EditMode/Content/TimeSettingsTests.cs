using NUnit.Framework;
using TheEmptying.Core;
using TheEmptying.Core.Content;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Startup;
using TheEmptying.Presentation;
using TheEmptying.Tests.EditMode.Startup;

namespace TheEmptying.Tests.EditMode.Content
{
    /// <summary>R29: the shipped speed and frame-budget settings (time_settings.json) load with the right defaults, ranges and category.</summary>
    public class TimeSettingsTests
    {
        private const string Speed1SettingId = "setting.time.speed_1x_game_minutes_per_real_second";
        private const string Speed2SettingId = "setting.time.speed_2x_game_minutes_per_real_second";
        private const string Speed3SettingId = "setting.time.speed_3x_game_minutes_per_real_second";
        private const string FrameTimeBudgetMsSettingId = "setting.time.frame_time_budget_ms";

        [Test]
        public void SpeedSettings_LoadFromRealContent_WithExpectedDefaultsAndCategory()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules);

            AssertSetting(simulation, Speed1SettingId, 1.0, "1x: 1 game minute per real second.");
            AssertSetting(simulation, Speed2SettingId, 15.0, "2x: 15 game minutes per real second.");
            AssertSetting(simulation, Speed3SettingId, 30.0, "3x: 30 game minutes per real second.");
        }

        [Test]
        public void FrameTimeBudgetMs_LoadsFromRealContent_WithExpectedDefaultRangeAndCategory()
        {
            using var core = new TempCoreContentCopy();
            IModule[] modules = ModuleCatalog.CreateModules();
            (Simulation simulation, StartupReport _) = SimulationBuilder.Build(1, new[] { core.FolderPath }, modules);

            Assert.IsTrue(simulation.Settings.TryGetDefinition(FrameTimeBudgetMsSettingId, out SettingDefinition definition));
            Assert.AreEqual(SettingValueType.Number, definition.ValueType);
            Assert.AreEqual(12.0, definition.Default);
            Assert.AreEqual(1.0, definition.Minimum);
            Assert.AreEqual(100.0, definition.Maximum);
            Assert.AreEqual("Time", definition.Category);
            Assert.AreEqual(12.0, simulation.Settings.Get(FrameTimeBudgetMsSettingId));
        }

        private static void AssertSetting(Simulation simulation, string settingId, double expectedDefault, string message)
        {
            Assert.IsTrue(simulation.Settings.TryGetDefinition(settingId, out SettingDefinition definition));
            Assert.AreEqual(SettingValueType.Number, definition.ValueType);
            Assert.AreEqual(expectedDefault, definition.Default, message);
            Assert.AreEqual("Time", definition.Category);
            Assert.AreEqual(expectedDefault, simulation.Settings.Get(settingId), message);
        }
    }
}
