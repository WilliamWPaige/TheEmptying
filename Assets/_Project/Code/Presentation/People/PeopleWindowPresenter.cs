using System.Collections.Generic;
using System.Linq;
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
    /// world) and centers the camera on them. Refreshes every frame while
    /// open, since a person's current action (and its thought) can change
    /// on any tick with no event of its own. Built entirely in C# (like the
    /// Resources and Discoveries windows), positioned the same way.
    /// </summary>
    public sealed class PeopleWindowPresenter : MonoBehaviour
    {
        private PeopleModule _peopleModule;
        private WorldSelectionPresenter _worldSelection;

        private VisualElement _root;
        private ScrollView _listView;

        /// <summary>What was open right before the Escape menu or zoning menu force-closed this window, for ForceReopenAfterModal to restore; false if it wasn't open at the time.</summary>
        private bool _wasOpenBeforeModalClose;

        public bool IsOpen => _root != null && _root.style.display == DisplayStyle.Flex;

        public void Initialize(VisualElement uiRoot, PeopleModule peopleModule, WorldSelectionPresenter worldSelection)
        {
            _peopleModule = peopleModule;
            _worldSelection = worldSelection;
            BuildUi(uiRoot);
        }

        /// <summary>After a load, the simulation (and its modules) are new instances; this window closes and starts fresh next time it's opened.</summary>
        public void Rebind(PeopleModule peopleModule)
        {
            _peopleModule = peopleModule;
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
            RefreshList();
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

        /// <summary>Every person's action (and thought) can change on any tick with no event to hook; while open, the list just rebuilds itself every frame.</summary>
        private void Update()
        {
            if (IsOpen)
            {
                RefreshList();
            }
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

        private void RefreshList()
        {
            _listView.Clear();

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
                _listView.Add(BuildRow(row.Key, row.Value));
            }
        }

        /// <summary>Role (Monarch, Advisor, Founder, Commoner - PersonRole's declaration order) then name, ordinal. A static pure function so it can be tested without a scene.</summary>
        public static List<KeyValuePair<EntityId, PersonState>> SortForDisplay(IEnumerable<KeyValuePair<EntityId, PersonState>> people)
        {
            return people
                .OrderBy(row => (int)row.Value.Role)
                .ThenBy(row => row.Value.Name, System.StringComparer.Ordinal)
                .ToList();
        }

        private VisualElement BuildRow(EntityId id, PersonState person)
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

            string thought = person.CurrentAction != null && !string.IsNullOrEmpty(person.CurrentAction.Thought)
                ? person.CurrentAction.Thought
                : string.Empty;
            row.Add(new Label(thought) { style = { color = new Color(0.75f, 0.75f, 0.75f), whiteSpace = WhiteSpace.Normal } });

            return row;
        }
    }
}
