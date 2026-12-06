using System.Collections.Generic;
using System.Linq;
using TheEmptying.Modules.Jobs;
using TheEmptying.Modules.People;
using TheEmptying.Presentation.Selection;
using UnityEngine;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.People
{
    /// <summary>
    /// R26b: the People window - every living person, their role and what
    /// they're doing right now, sorted by role (Monarch, Advisor, Founder,
    /// Commoner, matching PersonRole's declaration order) then name.
    /// Clicking a row selects that person (same as clicking them in the
    /// world) and centers the camera on them. Built entirely in C# (like
    /// the Resources and Discoveries windows), positioned the same way.
    ///
    /// R26c: rows are built once (and again only when someone's added or
    /// removed - a person's name and role never change once set, so a
    /// fixed population's sort order never changes either); every frame
    /// while open, only each row's thought label is pushed in place. Rows
    /// used to be cleared and rebuilt from scratch every single frame,
    /// which could destroy the row under the mouse between press and
    /// release and swallow the click - the same bug the Cheats tab had in
    /// R2, fixed there (RebuildCheatsStructure/RefreshCheatValuesInPlace
    /// in DebugWindowPresenter) the same way.
    /// </summary>
    public sealed class PeopleWindowPresenter : MonoBehaviour, IModalWindow
    {
        /// <summary>One row's thought and job labels, kept so they can be updated in place each frame without rebuilding the row they belong to.</summary>
        private sealed class PersonRowBinding
        {
            public Label ThoughtLabel;
            public Label JobLabel;
        }

        private PeopleModule _peopleModule;
        private JobsModule _jobsModule;
        private WorldSelectionPresenter _worldSelection;

        private VisualElement _root;
        private ScrollView _listView;

        private readonly Dictionary<EntityId, PersonRowBinding> _rowBindings = new Dictionary<EntityId, PersonRowBinding>();

        /// <summary>What was open right before the Escape menu or zoning menu force-closed this window, for ForceReopenAfterModal to restore; false if it wasn't open at the time.</summary>
        private bool _wasOpenBeforeModalClose;

        public bool IsOpen => _root != null && _root.style.display == DisplayStyle.Flex;

        public void Initialize(VisualElement uiRoot, PeopleModule peopleModule, JobsModule jobsModule, WorldSelectionPresenter worldSelection)
        {
            _peopleModule = peopleModule;
            _jobsModule = jobsModule;
            _worldSelection = worldSelection;
            BuildUi(uiRoot);
        }

        /// <summary>After a load, the simulation (and its modules) are new instances; this window closes and starts fresh next time it's opened.</summary>
        public void Rebind(PeopleModule peopleModule, JobsModule jobsModule)
        {
            _peopleModule = peopleModule;
            _jobsModule = jobsModule;
            Close();
        }

        public void Toggle()
        {
            if (IsOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open()
        {
            _root.style.display = DisplayStyle.Flex;
            RebuildRows();
        }

        public void Close()
        {
            if (_root != null)
            {
                _root.style.display = DisplayStyle.None;
            }
        }

        public void HandleEscapePressed() => Close();

        public void ForceCloseForModal()
        {
            _wasOpenBeforeModalClose = IsOpen;
            if (_wasOpenBeforeModalClose)
            {
                Close();
            }
        }

        public void ForceReopenAfterModal()
        {
            if (!_wasOpenBeforeModalClose)
            {
                return;
            }

            _wasOpenBeforeModalClose = false;
            Open();
        }

        private void Update()
        {
            if (!IsOpen)
            {
                return;
            }

            if (PopulationChanged())
            {
                RebuildRows();
            }
            else
            {
                RefreshThoughtsInPlace();
            }
        }

        /// <summary>True if anyone currently shown no longer exists, or anyone alive isn't shown yet - the only two reasons the row list itself needs rebuilding.</summary>
        private bool PopulationChanged()
        {
            if (_peopleModule == null)
            {
                return _rowBindings.Count != 0;
            }

            int liveCount = 0;
            foreach (KeyValuePair<EntityId, PersonState> row in _peopleModule.People)
            {
                liveCount++;
                if (!_rowBindings.ContainsKey(row.Key))
                {
                    return true;
                }
            }

            return liveCount != _rowBindings.Count;
        }

        private void BuildUi(VisualElement uiRoot)
        {
            _root = new VisualElement
            {
                style =
                {
                    position = Position.Absolute,
                    left = 512,
                    top = 64,
                    bottom = 40,
                    width = 420,
                    backgroundColor = new Color(0f, 0f, 0f, 0.65f),
                    paddingLeft = 12,
                    paddingRight = 12,
                    paddingTop = 8,
                    paddingBottom = 12,
                    flexDirection = FlexDirection.Column,
                    display = DisplayStyle.None
                }
            };

            var headerRow = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween, marginBottom = 6 } };
            headerRow.Add(new Label("People") { style = { color = Color.white, fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold } });
            headerRow.Add(new Button(Close) { text = "X", style = { width = 26, height = 26 } });
            _root.Add(headerRow);

            _listView = new ScrollView { style = { flexGrow = 1 } };
            _root.Add(_listView);

            uiRoot.Add(_root);
        }

        /// <summary>Clears and rebuilds every row - only called when the window opens or the population actually changes, never just to push a new thought.</summary>
        private void RebuildRows()
        {
            _listView.Clear();
            _rowBindings.Clear();

            if (_peopleModule == null)
            {
                return;
            }

            List<KeyValuePair<EntityId, PersonState>> sorted = SortForDisplay(_peopleModule.People);

            if (sorted.Count == 0)
            {
                _listView.Add(new Label("Nobody's here.") { style = { color = new Color(0.7f, 0.7f, 0.7f) } });
                return;
            }

            foreach (KeyValuePair<EntityId, PersonState> row in sorted)
            {
                _rowBindings[row.Key] = BuildRow(row.Key, row.Value);
            }
        }

        private void RefreshThoughtsInPlace()
        {
            if (_peopleModule == null)
            {
                return;
            }

            foreach (KeyValuePair<EntityId, PersonRowBinding> binding in _rowBindings)
            {
                if (_peopleModule.TryGetPerson(binding.Key, out PersonState person))
                {
                    binding.Value.ThoughtLabel.text = ThoughtTextFor(person);
                }

                binding.Value.JobLabel.text = JobTextFor(binding.Key);
            }
        }

        /// <summary>R27: the person's crown job, or "None" - called from both row build and in-place refresh.</summary>
        private string JobTextFor(EntityId id)
        {
            JobKind? job = _jobsModule?.GetJobOf(id);
            return job.HasValue ? job.Value.ToString() : "None";
        }

        /// <summary>Role (Monarch, Advisor, Founder, Commoner - PersonRole's declaration order) then name, ordinal. A static pure function so it can be tested without a scene.</summary>
        public static List<KeyValuePair<EntityId, PersonState>> SortForDisplay(IEnumerable<KeyValuePair<EntityId, PersonState>> people)
        {
            return people
                .OrderBy(row => (int)row.Value.Role)
                .ThenBy(row => row.Value.Name, System.StringComparer.Ordinal)
                .ToList();
        }

        private static string ThoughtTextFor(PersonState person)
        {
            return person.CurrentAction != null && !string.IsNullOrEmpty(person.CurrentAction.Thought)
                ? person.CurrentAction.Thought
                : string.Empty;
        }

        private PersonRowBinding BuildRow(EntityId id, PersonState person)
        {
            var row = new VisualElement
            {
                style =
                {
                    flexDirection = FlexDirection.Column,
                    marginBottom = 6,
                    paddingLeft = 6,
                    paddingRight = 6,
                    paddingTop = 4,
                    paddingBottom = 4,
                    backgroundColor = new Color(1f, 1f, 1f, 0.05f)
                }
            };
            row.RegisterCallback<ClickEvent>(_ => _worldSelection?.SelectPersonAndCenterCamera(id));

            var titleRow = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween } };
            titleRow.Add(new Label(person.Name) { style = { color = Color.white, unityFontStyleAndWeight = FontStyle.Bold } });
            titleRow.Add(new Label(person.Role.ToString()) { style = { color = new Color(0.8f, 0.8f, 0.8f) } });
            row.Add(titleRow);

            var jobLabel = new Label(JobTextFor(id)) { style = { color = new Color(0.7f, 0.7f, 0.9f) } };
            row.Add(jobLabel);

            var thoughtLabel = new Label(ThoughtTextFor(person)) { style = { color = new Color(0.75f, 0.75f, 0.75f), whiteSpace = WhiteSpace.Normal } };
            row.Add(thoughtLabel);

            _listView.Add(row);

            return new PersonRowBinding { ThoughtLabel = thoughtLabel, JobLabel = jobLabel };
        }
    }
}
