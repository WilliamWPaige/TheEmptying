using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using TheEmptying.Core.Rules;
using TheEmptying.Editor.Rules;
using TheEmptying.Editor.Rules.Editing;
using TheEmptying.Editor.Rules.Testing;
using TheEmptying.Editor.Rules.Testing.UI;
using TheEmptying.Tests.EditMode.Content;
using UnityEngine.UIElements;

namespace TheEmptying.Tests.EditMode.EditorTools
{
    /// <summary>
    /// Prompt 2.7b: hand-testing found that after firing a rule whose Ask
    /// Player ended the run "asking question 1", no question or choice
    /// buttons appeared. The cause was that the Fire and Fire Now button
    /// handlers refreshed the run view but never rebuilt the fire/waiting/
    /// asking controls host, so a question that only became pending as a
    /// result of that very fire was never shown. This exercises the real Test
    /// tab handlers (made internal so a test can call them directly, since a
    /// Button's click can only be simulated with a live panel) end to end.
    /// </summary>
    public class RuleTestPanelAnsweringTests
    {
        private static RuleFieldValueSource Lit(object value) => RuleFieldValueSource.FromLiteral(JToken.FromObject(value));

        private static void WriteRequiredContent(TempContentSource source)
        {
            // Every module ModuleCatalog.CreateModules() returns needs a manifest
            // entry for RuleTestSession.Build's real SimulationBuilder.Build call
            // to succeed. The same manifest also feeds EditorContext.Build below,
            // so both calls agree.
            source.WriteDataFile("map_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.map"", ""version"": 1, ""dependencies"": [], ""enabled"": true } ]
            }");
            source.WriteDataFile("buildings_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.buildings"", ""version"": 1, ""dependencies"": [""module.map""], ""enabled"": true } ]
            }");
            source.WriteDataFile("zones_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.zones"", ""version"": 1, ""dependencies"": [""module.map"", ""module.buildings"", ""module.ponds"", ""module.fog""], ""enabled"": true } ]
            }");
            source.WriteDataFile("ponds_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.ponds"", ""version"": 1, ""dependencies"": [""module.map""], ""enabled"": true } ]
            }");
            source.WriteDataFile("fog_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.fog"", ""version"": 1, ""dependencies"": [""module.map""], ""enabled"": true } ]
            }");
            source.WriteDataFile("loose_items_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.loose_items"", ""version"": 1, ""dependencies"": [""module.map"", ""module.buildings"", ""module.ponds"", ""module.zones""], ""enabled"": true } ]
            }");
            source.WriteDataFile("people_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.people"", ""version"": 1, ""dependencies"": [""module.map"", ""module.buildings"", ""module.zones"", ""module.ponds"", ""module.loose_items"", ""module.resources""], ""enabled"": true } ]
            }");
            source.WriteDataFile("discovery_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.discovery"", ""version"": 1, ""dependencies"": [], ""enabled"": true } ]
            }");
            source.WriteDataFile("resources_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.resources"", ""version"": 1, ""dependencies"": [], ""enabled"": true } ]
            }");
            source.WriteDataFile("construction_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.construction"", ""version"": 1, ""dependencies"": [""module.people"", ""module.buildings"", ""module.zones"", ""module.loose_items"", ""module.resources"", ""module.map""], ""enabled"": true } ]
            }");
            source.WriteDataFile("jobs_manifest.json", @"{
                ""type"": ""module_manifest"",
                ""items"": [ { ""id"": ""module.jobs"", ""version"": 1, ""dependencies"": [""module.people"", ""module.resources"", ""module.zones"", ""module.construction""], ""enabled"": true } ]
            }");
            source.WriteDataFile("events.json", @"{
                ""type"": ""event_definition"",
                ""items"": [ { ""id"": ""go"", ""visibility"": ""Public"", ""reportingScore"": 0, ""notabilityScore"": 0, ""description"": ""test event"" } ]
            }");
            source.WriteDataFile("settings.json", @"{
                ""type"": ""setting_definition"",
                ""items"": [
                    { ""id"": ""setting.rules.max_fires_per_tick"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 1000, ""minimum"": 1, ""maximum"": 1000000, ""category"": ""Rules"", ""description"": ""x"" },
                    { ""id"": ""setting.rules.questions_pause_game"", ""label"": ""x"", ""valueType"": ""Boolean"", ""default"": 1, ""minimum"": 0, ""maximum"": 1, ""category"": ""Rules"", ""description"": ""x"" },
                    { ""id"": ""setting.map.world_width_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 256, ""minimum"": 256, ""maximum"": 100000, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.world_depth_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 256, ""minimum"": 256, ""maximum"": 100000, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.cell_size_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1, ""minimum"": 0.1, ""maximum"": 100, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.chunk_size_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 256, ""minimum"": 8, ""maximum"": 4096, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.trees_per_chunk"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 0, ""minimum"": 0, ""maximum"": 500, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.stones_per_chunk"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 0, ""minimum"": 0, ""maximum"": 500, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.grub_mounds_per_chunk"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 0, ""minimum"": 0, ""maximum"": 500, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.section_cross_center_offset_fraction"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 0, ""minimum"": 0, ""maximum"": 0.5, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.section_arm_bend_count"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 1, ""minimum"": 1, ""maximum"": 10, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.section_arm_wander_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 0, ""minimum"": 0, ""maximum"": 2000, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.border_mountains_width_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1, ""minimum"": 1, ""maximum"": 500, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.border_river_width_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1, ""minimum"": 1, ""maximum"": 500, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.border_barrier_width_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1, ""minimum"": 1, ""maximum"": 500, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.map.border_cliff_width_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1, ""minimum"": 1, ""maximum"": 500, ""category"": ""Map"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.ponds_per_chunk"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 0, ""minimum"": 0, ""maximum"": 20, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.min_radius_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1.5, ""minimum"": 0.5, ""maximum"": 20, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.max_radius_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 4, ""minimum"": 0.5, ""maximum"": 20, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.max_drinks"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 20, ""minimum"": 1, ""maximum"": 1000, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.refill_drinks_per_hour"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 1, ""minimum"": 0, ""maximum"": 100, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.path_cost_multiplier"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 10, ""minimum"": 1, ""maximum"": 1000, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.starting_pond_min_distance_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 20, ""minimum"": 0, ""maximum"": 1000, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.starting_pond_max_distance_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 50, ""minimum"": 0, ""maximum"": 1000, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.ponds.clear_margin_cells"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 1, ""minimum"": 0, ""maximum"": 10, ""category"": ""Ponds"", ""description"": ""x"" },
                    { ""id"": ""setting.fog.square_size_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 8, ""minimum"": 1, ""maximum"": 64, ""category"": ""Fog"", ""description"": ""x"" },
                    { ""id"": ""setting.fog.sight_radius_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 30, ""minimum"": 1, ""maximum"": 500, ""category"": ""Fog"", ""description"": ""x"" },
                    { ""id"": ""setting.fog.starting_reveal_radius_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 100, ""minimum"": 1, ""maximum"": 2000, ""category"": ""Fog"", ""description"": ""x"" },
                    { ""id"": ""setting.fog.update_interval_ticks"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 10, ""minimum"": 1, ""maximum"": 600, ""category"": ""Fog"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_count"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 1, ""minimum"": 1, ""maximum"": 100, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.commoner_count"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 0, ""minimum"": 0, ""maximum"": 100, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_age_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 20, ""minimum"": 1, ""maximum"": 100, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_age_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 40, ""minimum"": 1, ""maximum"": 100, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_core_trade_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 14, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_core_trade_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 18, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_specialty_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 19, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_specialty_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 20, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_other_skill_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 5, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_other_skill_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 12, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_attribute_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 10, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.founder_attribute_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 16, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.monarch_age_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 25, ""minimum"": 1, ""maximum"": 100, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.monarch_age_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 50, ""minimum"": 1, ""maximum"": 100, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.monarch_leadership_speech_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 8, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.monarch_leadership_speech_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 14, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.monarch_other_skill_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 1, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.monarch_other_skill_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 6, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.monarch_attribute_min"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 6, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.monarch_attribute_max"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 14, ""minimum"": 1, ""maximum"": 20, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.walk_speed_mps"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1.4, ""minimum"": 0.1, ""maximum"": 10, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.pathfinding_max_distance_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 500, ""minimum"": 1, ""maximum"": 5000, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.idle_wait_min_seconds"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 5, ""minimum"": 0.1, ""maximum"": 300, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.idle_wait_max_seconds"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 20, ""minimum"": 0.1, ""maximum"": 300, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.idle_wander_radius_meters"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 8, ""minimum"": 1, ""maximum"": 100, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.action_history_count"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 10, ""minimum"": 1, ""maximum"": 100, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.keep_exit_interval_min_seconds"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 3, ""minimum"": 0.1, ""maximum"": 300, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.keep_exit_interval_max_seconds"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 5, ""minimum"": 0.1, ""maximum"": 300, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.people.crown_starting_treasury_copper"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 5000, ""minimum"": 0, ""maximum"": 1000000, ""category"": ""People"", ""description"": ""x"" },
                    { ""id"": ""setting.time.speed_1x_game_minutes_per_real_second"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1, ""minimum"": 0.1, ""maximum"": 1000, ""category"": ""Time"", ""description"": ""x"" },
                    { ""id"": ""setting.jobs.wage_copper_per_day"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 5, ""minimum"": 0, ""maximum"": 1000, ""category"": ""Jobs"", ""description"": ""x"" },
                    { ""id"": ""setting.jobs.debt_game_over_copper"", ""label"": ""x"", ""valueType"": ""Number"", ""default"": 1000, ""minimum"": 1, ""maximum"": 1000000, ""category"": ""Jobs"", ""description"": ""x"" },
                    { ""id"": ""setting.jobs.default_wanted_scout"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 1, ""minimum"": 0, ""maximum"": 100, ""category"": ""Jobs"", ""description"": ""x"" },
                    { ""id"": ""setting.jobs.default_wanted_forager"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 0, ""minimum"": 0, ""maximum"": 100, ""category"": ""Jobs"", ""description"": ""x"" },
                    { ""id"": ""setting.jobs.default_wanted_hauler"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 0, ""minimum"": 0, ""maximum"": 100, ""category"": ""Jobs"", ""description"": ""x"" },
                    { ""id"": ""setting.jobs.default_wanted_builder"", ""label"": ""x"", ""valueType"": ""Integer"", ""default"": 0, ""minimum"": 0, ""maximum"": 100, ""category"": ""Jobs"", ""description"": ""x"" }
                ]
            }");
        }

        private static bool AnyLabelContains(VisualElement root, string substring)
        {
            var labels = new List<Label>();
            root.Query<Label>().ToList(labels);
            return labels.Any(l => l.text != null && l.text.Contains(substring));
        }

        private static bool AnyButtonWithText(VisualElement root, string text)
        {
            var buttons = new List<Button>();
            root.Query<Button>().ToList(buttons);
            return buttons.Any(b => b.text == text);
        }

        [Test]
        public void WaitingForAnAnswer_ShowsQuestionAndChoiceButtons_AndAnsweringContinuesTheRun()
        {
            using var source = new TempContentSource("core");
            WriteRequiredContent(source);

            // Modules omitted (not Array.Empty<IModule>()) so this matches ModuleCatalog.CreateModules(),
            // the same real module list the "Build" button's RuleTestSession.Build uses.
            EditorContext context = EditorContext.Build(new[] { source.FolderPath });

            var rule = new RuleDefinition
            {
                Id = "rule.ask_ui_test", Name = "rule.ask_ui_test", Description = string.Empty, Enabled = true,
                Nodes = new List<RuleNode>
                {
                    new RuleNode { Id = "trigger", BlockTypeId = "block.trigger.on_event", Fields = new Dictionary<string, RuleFieldValueSource> { ["event"] = Lit("go") } },
                    new RuleNode { Id = "ask", BlockTypeId = "block.flow.ask_player", Fields = new Dictionary<string, RuleFieldValueSource> { ["title"] = Lit("Test 1"), ["choice1"] = Lit("A"), ["choice2"] = Lit("B") } },
                    new RuleNode { Id = "log", BlockTypeId = "block.action.write_log_line", Fields = new Dictionary<string, RuleFieldValueSource> { ["text"] = Lit("chose B") } }
                },
                Connections = new List<RuleConnection>
                {
                    new RuleConnection { FromNode = "trigger", FromPort = "then", ToNode = "ask", ToPort = "exec" },
                    new RuleConnection { FromNode = "ask", FromPort = "choice2", ToNode = "log", ToPort = "exec" }
                }
            };

            var model = new RuleEditorModel(rule, context);
            var panel = new RuleTestPanel(model);

            panel.OnBuildClicked();
            panel.OnFireEventClicked();

            Assert.IsTrue(AnyLabelContains(panel, "Test 1"), "the question's title must be shown once a run is waiting for an answer.");
            Assert.IsTrue(AnyButtonWithText(panel, "A"), "a button for each filled choice must be shown.");
            Assert.IsTrue(AnyButtonWithText(panel, "B"), "a button for each filled choice must be shown.");

            QuestionInfo question = panel.SessionForTests.PendingQuestionsForRule().Single();
            panel.OnAnswerChoiceClicked(question.QuestionId, 2);

            Assert.IsTrue(AnyLabelContains(panel, "chose B"), "answering must continue the run along the chosen output.");
        }
    }
}
