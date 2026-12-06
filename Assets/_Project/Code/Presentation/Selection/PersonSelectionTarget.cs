using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Core.Timekeeping;
using TheEmptying.Modules.Jobs;
using TheEmptying.Modules.People;
using UnityEngine;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.Selection
{
    /// <summary>R8: an info window selection for one person - name, role/sex/age, specialty (highlighted), attributes, then skills grouped. R27: also their crown job, if any.</summary>
    public sealed class PersonSelectionTarget : ISelectionTarget
    {
        private readonly PeopleModule _peopleModule;
        private readonly JobsModule _jobsModule;
        private readonly ContentDatabase _content;
        private readonly EntityId _id;

        public PersonSelectionTarget(PeopleModule peopleModule, JobsModule jobsModule, ContentDatabase content, EntityId id)
        {
            _peopleModule = peopleModule;
            _jobsModule = jobsModule;
            _content = content;
            _id = id;
        }

        public EntityId Id => _id;

        public Vector2 Footprint => Vector2.one;

        public bool TryGetWorldPosition(out Vector3 worldPosition)
        {
            if (_peopleModule.TryGetPerson(_id, out PersonState person))
            {
                worldPosition = new Vector3((float)person.WorldX, 0f, (float)person.WorldZ);
                return true;
            }

            worldPosition = default;
            return false;
        }

        public void BuildContent(VisualElement container)
        {
            if (!_peopleModule.TryGetPerson(_id, out PersonState person))
            {
                return;
            }

            container.Add(new Label(person.Name)
            {
                style = { color = Color.white, fontSize = 20, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 4 }
            });
            container.Add(new Label($"{person.Role} · {person.Sex} · {person.AgeYears} years")
            {
                style = { color = new Color(0.8f, 0.8f, 0.8f), marginBottom = 4 }
            });
            container.Add(new Label($"Job: {JobLabel()}")
            {
                style = { color = new Color(0.8f, 0.8f, 0.8f), marginBottom = 10 }
            });

            if (!string.IsNullOrEmpty(person.SpecialtySkillId))
            {
                string specialtyLabel = person.Role == PersonRole.Commoner ? "Trade" : "Specialty";
                container.Add(new Label($"{specialtyLabel}: {DisplayNameForSkill(person.SpecialtySkillId)}")
                {
                    style = { color = new Color(1f, 0.85f, 0.3f), unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 10 }
                });
            }

            BuildHungerSection(container, person);
            BuildThirstSection(container, person);
            BuildEnergySection(container, person);
            BuildComfortSection(container, person);
            BuildHomePreferencesSection(container, person);
            BuildActionSection(container, person);
            BuildCarryingAndStashSection(container, person);
            BuildWalletSection(container, person);
            BuildLikesAndDislikesSection(container, person);
            BuildHistorySection(container, person);
            BuildNotesSection(container, person);

            container.Add(SectionHeading("Attributes"));
            foreach (AttributeDefinition attribute in BuiltInContentTypes.OrderedAttributes(_content))
            {
                int value = person.Attributes.TryGetValue(attribute.Id, out int v) ? v : 0;
                container.Add(StatRow(attribute.DisplayName, value, false));
            }

            container.Add(SectionHeading("Skills"));
            foreach (System.Linq.IGrouping<string, SkillDefinition> group in BuiltInContentTypes.OrderedSkills(_content).GroupBy(s => s.Group))
            {
                container.Add(GroupHeading(group.Key));
                foreach (SkillDefinition skill in group)
                {
                    int value = person.Skills.TryGetValue(skill.Id, out int v) ? v : 0;
                    container.Add(StatRow(skill.DisplayName, value, skill.Id == person.SpecialtySkillId));
                    container.Add(BuildSkillProgressBar(person, skill.Id));
                }
            }
        }

        /// <summary>R13: 100 (full) to 0 (starving), a simple bar - green while fed, red once below the eat threshold.</summary>
        private void BuildHungerSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Hunger"));

            double fraction = System.Math.Clamp(person.Hunger / 100.0, 0.0, 1.0);
            bool hungry = person.Hunger < _peopleModule.HungerEatThreshold;

            var outer = new VisualElement
            {
                style = { height = 10, marginLeft = 8, marginBottom = 4, backgroundColor = new Color(1f, 1f, 1f, 0.15f) }
            };
            outer.Add(new VisualElement
            {
                style =
                {
                    height = 10,
                    width = Length.Percent((float)(fraction * 100.0)),
                    backgroundColor = hungry ? new Color(0.85f, 0.25f, 0.25f) : new Color(0.4f, 0.8f, 0.3f)
                }
            });
            container.Add(outer);
            container.Add(new Label($"{person.Hunger:0} / 100") { style = { color = new Color(0.8f, 0.8f, 0.8f), marginLeft = 8, marginBottom = 10 } });
        }

        /// <summary>R17: 100 (full) to 0 (parched), the same bar as Hunger - green while watered, red once below the drink threshold.</summary>
        private void BuildThirstSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Thirst"));

            double fraction = System.Math.Clamp(person.Thirst / 100.0, 0.0, 1.0);
            bool thirsty = person.Thirst < _peopleModule.ThirstDrinkThreshold;

            var outer = new VisualElement
            {
                style = { height = 10, marginLeft = 8, marginBottom = 4, backgroundColor = new Color(1f, 1f, 1f, 0.15f) }
            };
            outer.Add(new VisualElement
            {
                style =
                {
                    height = 10,
                    width = Length.Percent((float)(fraction * 100.0)),
                    backgroundColor = thirsty ? new Color(0.85f, 0.25f, 0.25f) : new Color(0.3f, 0.6f, 0.85f)
                }
            });
            container.Add(outer);
            container.Add(new Label($"{person.Thirst:0} / 100") { style = { color = new Color(0.8f, 0.8f, 0.8f), marginLeft = 8, marginBottom = 10 } });
        }

        /// <summary>R25: 100 (well rested) to 0 (exhausted), the same bar as Hunger/Thirst - green while rested, red once below the (outside-sleep-hours) sleep threshold.</summary>
        private void BuildEnergySection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Energy"));

            double fraction = System.Math.Clamp(person.Energy / 100.0, 0.0, 1.0);
            bool tired = person.Energy < _peopleModule.EnergySleepThresholdOutHours;

            var outer = new VisualElement
            {
                style = { height = 10, marginLeft = 8, marginBottom = 4, backgroundColor = new Color(1f, 1f, 1f, 0.15f) }
            };
            outer.Add(new VisualElement
            {
                style =
                {
                    height = 10,
                    width = Length.Percent((float)(fraction * 100.0)),
                    backgroundColor = tired ? new Color(0.85f, 0.25f, 0.25f) : new Color(0.75f, 0.6f, 0.95f)
                }
            });
            container.Add(outer);
            container.Add(new Label($"{person.Energy:0} / 100") { style = { color = new Color(0.8f, 0.8f, 0.8f), marginLeft = 8, marginBottom = 10 } });
        }

        /// <summary>R25: 100 to 0, the same bar as Hunger/Thirst - green while comfortable, red once below the work-slowdown threshold.</summary>
        private void BuildComfortSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Comfort"));

            double fraction = System.Math.Clamp(person.Comfort / 100.0, 0.0, 1.0);
            bool low = person.Comfort < _peopleModule.ComfortWorkSlowdownThreshold;

            var outer = new VisualElement
            {
                style = { height = 10, marginLeft = 8, marginBottom = 4, backgroundColor = new Color(1f, 1f, 1f, 0.15f) }
            };
            outer.Add(new VisualElement
            {
                style =
                {
                    height = 10,
                    width = Length.Percent((float)(fraction * 100.0)),
                    backgroundColor = low ? new Color(0.85f, 0.25f, 0.25f) : new Color(0.9f, 0.75f, 0.4f)
                }
            });
            container.Add(outer);
            container.Add(new Label($"{person.Comfort:0} / 100") { style = { color = new Color(0.8f, 0.8f, 0.8f), marginLeft = 8, marginBottom = 10 } });
        }

        /// <summary>R25: the facts behind sleep and (later) housing - rolled once at creation from the world seed.</summary>
        private static void BuildHomePreferencesSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Home"));

            string timePreference = person.TimePreference == TimePreference.NightOwl ? "Night owl" : "Day";
            container.Add(new Label($"Time preference: {timePreference}") { style = { color = new Color(0.85f, 0.85f, 0.85f), marginLeft = 8 } });
            container.Add(new Label($"Home want: {person.HomeWant:0} / 100") { style = { color = new Color(0.85f, 0.85f, 0.85f), marginLeft = 8 } });
            container.Add(new Label($"Would rather: {(person.OwnOrRent == OwnOrRent.Own ? "Own" : "Rent")}") { style = { color = new Color(0.85f, 0.85f, 0.85f), marginLeft = 8 } });
            container.Add(new Label($"Rough sleeper: {(person.RoughSleeper ? "Yes" : "No")}") { style = { color = new Color(0.85f, 0.85f, 0.85f), marginLeft = 8, marginBottom = 10 } });
        }

        /// <summary>R13: what they're currently carrying (foraged for the stockpile, or an incidental bonus pickup like flint), and what's in their home stash.</summary>
        private void BuildCarryingAndStashSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Carrying"));
            if (!person.IsCarryingAnything)
            {
                container.Add(new Label("(nothing)") { style = { color = new Color(0.85f, 0.85f, 0.85f), marginLeft = 8, marginBottom = 10 } });
            }
            else
            {
                foreach (System.Collections.Generic.KeyValuePair<string, int> carried in person.CarriedItems)
                {
                    container.Add(new Label($"Carrying {carried.Value} {DisplayNameForItem(carried.Key)}")
                    {
                        style = { color = new Color(0.85f, 0.85f, 0.85f), marginLeft = 8, marginBottom = 2 }
                    });
                }

                container.Add(new VisualElement { style = { marginBottom = 8 } });
            }

            container.Add(SectionHeading("Home stash"));
            System.Collections.Generic.IReadOnlyDictionary<string, int> homeStash = person.HomeBuildingId.HasValue
                ? _peopleModule.GetHomeStash(person.HomeBuildingId.Value)
                : EmptyHomeStash;

            if (homeStash.Count == 0)
            {
                container.Add(new Label("(empty)") { style = { color = new Color(0.6f, 0.6f, 0.6f), marginLeft = 8, marginBottom = 10 } });
            }
            else
            {
                foreach (System.Collections.Generic.KeyValuePair<string, int> entry in homeStash)
                {
                    container.Add(new Label($"{DisplayNameForItem(entry.Key)}: {entry.Value}") { style = { color = new Color(0.85f, 0.85f, 0.85f), marginLeft = 8, marginBottom = 2 } });
                }

                container.Add(new VisualElement { style = { marginBottom = 8 } });
            }
        }

        private static readonly System.Collections.Generic.Dictionary<string, int> EmptyHomeStash = new System.Collections.Generic.Dictionary<string, int>();

        /// <summary>R15: this person's own coin, paid cash on delivery whenever they drop base goods in a crown stockpile.</summary>
        private static void BuildWalletSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Wallet"));
            container.Add(new Label(PeopleModule.FormatTenthCopper(person.WalletTenthCopper))
            {
                style = { color = new Color(1f, 0.85f, 0.3f), marginLeft = 8, marginBottom = 10 }
            });
        }

        /// <summary>R13/R15: short non-action notes (skill level-ups, payment for delivered goods), most recent first.</summary>
        private static void BuildNotesSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Notes"));

            if (person.Notes.Count == 0)
            {
                container.Add(new Label("(nothing yet)") { style = { color = new Color(0.6f, 0.6f, 0.6f), marginLeft = 8, marginBottom = 10 } });
                return;
            }

            foreach (PersonNote note in person.Notes)
            {
                GameDate date = GameDate.FromTick(note.Tick);
                container.Add(new Label($"{note.Text} - {date}, {date.ToClockString(false)}")
                {
                    style = { color = new Color(0.75f, 0.75f, 0.75f), marginLeft = 8, marginBottom = 2, whiteSpace = WhiteSpace.Normal }
                });
            }

            container.Add(new VisualElement { style = { marginBottom = 8 } });
        }

        /// <summary>R13: the kinds of work this person likes and dislikes, rolled once at creation.</summary>
        private void BuildLikesAndDislikesSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Likes and dislikes"));

            string liked = person.LikedSkillIds.Count == 0 ? "(none)" : string.Join(", ", person.LikedSkillIds.Select(DisplayNameForSkill));
            string disliked = person.DislikedSkillIds.Count == 0 ? "(none)" : string.Join(", ", person.DislikedSkillIds.Select(DisplayNameForSkill));

            container.Add(new Label($"Likes: {liked}") { style = { color = new Color(0.5f, 0.85f, 0.5f), marginLeft = 8, whiteSpace = WhiteSpace.Normal } });
            container.Add(new Label($"Dislikes: {disliked}") { style = { color = new Color(0.85f, 0.55f, 0.5f), marginLeft = 8, marginBottom = 10, whiteSpace = WhiteSpace.Normal } });
        }

        /// <summary>R13: a small bar showing progress toward this skill's next level; empty (and unlabeled) once it's already at the cap.</summary>
        private VisualElement BuildSkillProgressBar(PersonState person, string skillId)
        {
            (double accumulated, double needed) = _peopleModule.GetSkillProgress(person, skillId);

            var outer = new VisualElement
            {
                style = { height = 4, marginLeft = 8, marginBottom = 3, backgroundColor = new Color(1f, 1f, 1f, 0.12f) }
            };

            if (needed > 0)
            {
                double fraction = System.Math.Clamp(accumulated / needed, 0.0, 1.0);
                outer.Add(new VisualElement
                {
                    style = { height = 4, width = Length.Percent((float)(fraction * 100.0)), backgroundColor = new Color(0.6f, 0.6f, 0.9f) }
                });
            }

            return outer;
        }

        private string JobLabel()
        {
            JobKind? job = _jobsModule?.GetJobOf(_id);
            return job.HasValue ? job.Value.ToString() : "None";
        }

        private string DisplayNameForItem(string itemContentId)
        {
            if (string.IsNullOrEmpty(itemContentId))
            {
                return string.Empty;
            }

            if (_content.TryGet(BuiltInContentTypes.ItemTypeName, itemContentId, out ContentEntry entry) && entry.Definition is ItemContent item)
            {
                return item.DisplayName;
            }

            return itemContentId;
        }

        /// <summary>R10: current action, a progress bar, the target and distance (Walk only) and the thought line saying why.</summary>
        private static void BuildActionSection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("Action"));

            PersonAction action = person.CurrentAction;
            if (action == null)
            {
                return;
            }

            container.Add(new Label(ActionKindLabel(action.Kind)) { style = { color = Color.white, marginLeft = 8 } });

            var progressOuter = new VisualElement
            {
                style =
                {
                    height = 8,
                    marginLeft = 8,
                    marginTop = 2,
                    marginBottom = 4,
                    backgroundColor = new Color(1f, 1f, 1f, 0.15f)
                }
            };
            var progressFill = new VisualElement
            {
                style =
                {
                    height = 8,
                    width = Length.Percent((float)(System.Math.Clamp(action.Progress, 0.0, 1.0) * 100.0)),
                    backgroundColor = new Color(0.3f, 0.75f, 1f)
                }
            };
            progressOuter.Add(progressFill);
            container.Add(progressOuter);

            if (action.Kind == ActionKind.Walk)
            {
                double distanceRemaining = System.Math.Max(0.0, action.TotalDistanceMeters - action.DistanceTraveledMeters);
                container.Add(new Label($"Target: cell ({action.TargetCell.X}, {action.TargetCell.Z}) - {distanceRemaining:0.#} m away")
                {
                    style = { color = new Color(0.8f, 0.8f, 0.8f), marginLeft = 8, whiteSpace = WhiteSpace.Normal }
                });
            }

            container.Add(new Label($"\"{action.Thought}\"")
            {
                style = { color = new Color(0.7f, 0.7f, 0.7f), unityFontStyleAndWeight = FontStyle.Italic, marginLeft = 8, marginBottom = 10, whiteSpace = WhiteSpace.Normal }
            });
        }

        /// <summary>R10: the last few finished actions, most recent first, with their in-game start time and how long they lasted.</summary>
        private static void BuildHistorySection(VisualElement container, PersonState person)
        {
            container.Add(SectionHeading("History"));

            if (person.History.Count == 0)
            {
                container.Add(new Label("(nothing yet)") { style = { color = new Color(0.6f, 0.6f, 0.6f), marginLeft = 8, marginBottom = 10 } });
                return;
            }

            foreach (PersonActionHistoryEntry entry in person.History)
            {
                GameDate date = GameDate.FromTick(entry.StartTick);
                double durationMinutes = entry.DurationTicks / (double)CalendarConstants.TicksPerMinute;
                container.Add(new Label($"{ActionKindLabel(entry.Kind)}: \"{entry.Thought}\" - {date}, {date.ToClockString(false)} ({durationMinutes:0.#} min)")
                {
                    style = { color = new Color(0.75f, 0.75f, 0.75f), marginLeft = 8, marginBottom = 2, whiteSpace = WhiteSpace.Normal }
                });
            }

            container.Add(new VisualElement { style = { marginBottom = 8 } });
        }

        private static string ActionKindLabel(ActionKind kind)
        {
            switch (kind)
            {
                case ActionKind.Walk: return "Walking";
                case ActionKind.InsideBuilding: return "Inside";
                case ActionKind.Eating: return "Eating";
                case ActionKind.Digging: return "Digging";
                case ActionKind.Gathering: return "Gathering";
                case ActionKind.Drinking: return "Drinking";
                case ActionKind.Haul: return "Hauling";
                case ActionKind.Sleeping: return "Sleeping";
                case ActionKind.SleepingInside: return "Sleeping";
                default: return "Idle";
            }
        }

        private string DisplayNameForSkill(string skillId)
        {
            SkillDefinition skill = BuiltInContentTypes.OrderedSkills(_content).FirstOrDefault(s => s.Id == skillId);
            return skill?.DisplayName ?? skillId;
        }

        private static Label SectionHeading(string text) => new Label(text)
        {
            style = { color = Color.white, fontSize = 15, unityFontStyleAndWeight = FontStyle.Bold, marginTop = 6, marginBottom = 4 }
        };

        private static Label GroupHeading(string text) => new Label(text)
        {
            style = { color = new Color(0.75f, 0.75f, 0.75f), unityFontStyleAndWeight = FontStyle.Bold, marginTop = 6, marginBottom = 2, marginLeft = 4 }
        };

        private static VisualElement StatRow(string label, int value, bool highlighted)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, marginLeft = 8, marginBottom = 1 } };
            Color color = highlighted ? new Color(1f, 0.85f, 0.3f) : Color.white;
            row.Add(new Label(label) { style = { color = color } });
            row.Add(new Label(value.ToString()) { style = { color = color } });
            return row;
        }
    }
}
