using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Modules.Jobs;
using TheEmptying.Modules.People;
using UnityEngine;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.Jobs
{
    /// <summary>
    /// R27: the Jobs window - each crown job's wanted/filled count, wage and
    /// holders, plus the Forager priority list with rank controls. Built
    /// entirely in C# (like Resources/Discoveries/People), positioned the
    /// same way.
    ///
    /// Rows are built once (and again only when the Forager priority list's
    /// items change) and updated in place every frame - the same
    /// build-once/refresh-in-place split the People window uses (see its
    /// own R26c comment), so a +/-/rank click is never swallowed by a
    /// mid-click rebuild.
    /// </summary>
    public sealed class JobsWindowPresenter : MonoBehaviour, IModalWindow
    {
        private sealed class JobRowBinding
        {
            public Label WantedLabel;
            public Label FilledLabel;
            public Label WageLabel;
            public Label HoldersLabel;
        }

        private JobsModule _jobsModule;
        private PeopleModule _peopleModule;
        private ContentDatabase _content;

        private VisualElement _root;
        private VisualElement _listView;
        private VisualElement _foragerListContainer;

        private readonly Dictionary<JobKind, JobRowBinding> _jobRows = new Dictionary<JobKind, JobRowBinding>();
        private List<string> _lastForagerPriority = new List<string>();

        private bool _wasOpenBeforeModalClose;

        public bool IsOpen => _root != null && _root.style.display == DisplayStyle.Flex;

        public void Initialize(VisualElement uiRoot, JobsModule jobsModule, PeopleModule peopleModule, ContentDatabase content)
        {
            _jobsModule = jobsModule;
            _peopleModule = peopleModule;
            _content = content;
            BuildUi(uiRoot);
        }

        /// <summary>After a load, the simulation (and its modules) are new instances; this window closes and starts fresh next time it's opened.</summary>
        public void Rebind(JobsModule jobsModule, PeopleModule peopleModule, ContentDatabase content)
        {
            _jobsModule = jobsModule;
            _peopleModule = peopleModule;
            _content = content;
            _lastForagerPriority = new List<string>();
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
            RefreshForagerListIfChanged();
            RefreshValuesInPlace();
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

            RefreshForagerListIfChanged();
            RefreshValuesInPlace();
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
                    width = 460,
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
            headerRow.Add(new Label("Jobs") { style = { color = Color.white, fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold } });
            headerRow.Add(new Button(Close) { text = "X", style = { width = 26, height = 26 } });
            _root.Add(headerRow);

            var scrollView = new ScrollView { style = { flexGrow = 1 } };
            _listView = scrollView;
            _root.Add(scrollView);

            foreach (JobKind job in new[] { JobKind.Scout, JobKind.Forager, JobKind.Hauler, JobKind.Builder })
            {
                _listView.Add(BuildJobRow(job));

                if (job == JobKind.Forager)
                {
                    _foragerListContainer = new VisualElement { style = { marginLeft = 16, marginBottom = 10 } };
                    _listView.Add(_foragerListContainer);
                }
            }

            uiRoot.Add(_root);
        }

        private VisualElement BuildJobRow(JobKind job)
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

            var titleRow = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween } };
            titleRow.Add(new Label(job.ToString()) { style = { color = Color.white, unityFontStyleAndWeight = FontStyle.Bold } });
            var wageLabel = new Label { style = { color = new Color(0.8f, 0.8f, 0.8f) } };
            titleRow.Add(wageLabel);
            row.Add(titleRow);

            var wantedRow = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginTop = 2 } };
            wantedRow.Add(new Label("Wanted:") { style = { color = new Color(0.8f, 0.8f, 0.8f), marginRight = 4 } });
            wantedRow.Add(new Button(() => _jobsModule.SetWanted(job, _jobsModule.GetWanted(job) - 1)) { text = "-", style = { width = 22, height = 22 } });
            var wantedLabel = new Label { style = { color = Color.white, marginLeft = 4, marginRight = 4, minWidth = 20, unityTextAlign = TextAnchor.MiddleCenter } };
            wantedRow.Add(wantedLabel);
            wantedRow.Add(new Button(() => _jobsModule.SetWanted(job, _jobsModule.GetWanted(job) + 1)) { text = "+", style = { width = 22, height = 22 } });
            row.Add(wantedRow);

            var filledLabel = new Label { style = { color = new Color(0.75f, 0.75f, 0.75f), whiteSpace = WhiteSpace.Normal, marginTop = 2 } };
            row.Add(filledLabel);

            var holdersLabel = new Label { style = { color = new Color(0.75f, 0.75f, 0.75f), whiteSpace = WhiteSpace.Normal } };
            row.Add(holdersLabel);

            _jobRows[job] = new JobRowBinding { WantedLabel = wantedLabel, FilledLabel = filledLabel, WageLabel = wageLabel, HoldersLabel = holdersLabel };
            return row;
        }

        private void RefreshValuesInPlace()
        {
            string wageText = $"{_jobsModule.WageCopperPerDay:0.#} copper/day";

            foreach (JobKind job in new[] { JobKind.Scout, JobKind.Forager, JobKind.Hauler, JobKind.Builder })
            {
                JobRowBinding binding = _jobRows[job];
                int wanted = _jobsModule.GetWanted(job);
                IReadOnlyList<EntityId> holders = _jobsModule.GetHolders(job);

                binding.WageLabel.text = wageText;
                binding.WantedLabel.text = wanted.ToString();

                if (!_jobsModule.IsAvailable(job))
                {
                    binding.FilledLabel.text = "Not available yet.";
                    binding.HoldersLabel.text = string.Empty;
                    continue;
                }

                binding.FilledLabel.text = $"Filled: {holders.Count} / {wanted}";
                binding.HoldersLabel.text = holders.Count == 0 ? "Nobody." : string.Join(", ", holders.Select(HolderName));
            }
        }

        private string HolderName(EntityId id)
        {
            return _peopleModule.TryGetPerson(id, out PersonState person) ? person.Name : "?";
        }

        private void RefreshForagerListIfChanged()
        {
            IReadOnlyList<string> current = _jobsModule.GetForagerPriorityList();
            if (current.SequenceEqual(_lastForagerPriority))
            {
                return;
            }

            _lastForagerPriority = current.ToList();

            _foragerListContainer.Clear();

            if (current.Count == 0)
            {
                _foragerListContainer.Add(new Label("Nothing to forage yet.") { style = { color = new Color(0.6f, 0.6f, 0.6f) } });
                return;
            }

            for (int i = 0; i < current.Count; i++)
            {
                _foragerListContainer.Add(BuildForagerItemRow(current[i], i));
            }
        }

        private VisualElement BuildForagerItemRow(string itemId, int index)
        {
            var row = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginBottom = 2 } };

            row.Add(new Label($"{index + 1}. {DisplayNameForItem(itemId)}") { style = { color = Color.white, minWidth = 140 } });
            row.Add(new Button(() => _jobsModule.SetForagerRank(itemId, index)) { text = "^", style = { width = 22, height = 20 } });
            row.Add(new Button(() => _jobsModule.SetForagerRank(itemId, index + 2)) { text = "v", style = { width = 22, height = 20, marginLeft = 2 } });

            var skipWrapper = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginLeft = 10 } };
            var skipToggle = new Toggle { value = _jobsModule.IsForagerSkipped(itemId), style = { marginRight = 4, marginLeft = 0 } };
            skipToggle.RegisterValueChangedCallback(evt => _jobsModule.SetForagerSkip(itemId, evt.newValue));
            skipWrapper.Add(skipToggle);
            skipWrapper.Add(new Label("Skip") { style = { color = new Color(0.75f, 0.75f, 0.75f) } });
            row.Add(skipWrapper);

            return row;
        }

        private string DisplayNameForItem(string itemId)
        {
            return _content.TryGet(BuiltInContentTypes.ItemTypeName, itemId, out ContentEntry entry) && entry.Definition is ItemContent item
                ? item.DisplayName
                : itemId;
        }
    }
}
