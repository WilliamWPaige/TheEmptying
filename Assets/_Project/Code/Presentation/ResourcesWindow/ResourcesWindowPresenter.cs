using TheEmptying.Core.Content;
using TheEmptying.Core.Timekeeping;
using TheEmptying.Modules.Resources;
using TheEmptying.Modules.Zones;
using TheEmptying.Presentation;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheEmptying.Presentation.ResourcesWindow
{
    /// <summary>
    /// R26: the Resources window - every found item, the total held across
    /// every stockpile, its Harvest toggle (the crown buys it while on),
    /// and an info button showing who found it and when. Built entirely in
    /// C# (like the Discoveries window), positioned the same way.
    /// </summary>
    public sealed class ResourcesWindowPresenter : MonoBehaviour, IModalWindow
    {
        private ResourcesModule _resourcesModule;
        private ZonesModule _zonesModule;
        private ContentDatabase _content;

        private VisualElement _root;
        private ScrollView _listView;
        private Label _detailLabel;
        private string _selectedItemId;

        /// <summary>What was open right before the Escape menu force-closed this window, for ForceReopen to restore; false if it wasn't open at the time.</summary>
        private bool _wasOpenBeforeModalClose;

        public bool IsOpen => _root != null && _root.style.display == DisplayStyle.Flex;

        public void Initialize(VisualElement uiRoot, ResourcesModule resourcesModule, ZonesModule zonesModule, ContentDatabase content)
        {
            _resourcesModule = resourcesModule;
            _zonesModule = zonesModule;
            _content = content;
            BuildUi(uiRoot);
        }

        /// <summary>After a load, the simulation (and its modules) are new instances; this window closes and starts fresh next time it's opened.</summary>
        public void Rebind(ResourcesModule resourcesModule, ZonesModule zonesModule, ContentDatabase content)
        {
            _resourcesModule = resourcesModule;
            _zonesModule = zonesModule;
            _content = content;
            _selectedItemId = null;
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

        /// <summary>Called whenever a new item is found, so the list picks it up immediately if this window happens to already be open.</summary>
        public void RefreshIfOpen()
        {
            if (IsOpen)
            {
                RefreshList();
            }
        }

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
            headerRow.Add(new Label("Resources") { style = { color = Color.white, fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold } });
            headerRow.Add(new Button(Close) { text = "X", style = { width = 26, height = 26 } });
            _root.Add(headerRow);

            _listView = new ScrollView { style = { flexGrow = 1, marginBottom = 6 } };
            _root.Add(_listView);

            _detailLabel = new Label("Click a resource's info button to see who found it, and when.")
            {
                style = { color = new Color(0.75f, 0.75f, 0.75f), whiteSpace = WhiteSpace.Normal }
            };
            _root.Add(_detailLabel);

            uiRoot.Add(_root);
        }

        private void RefreshList()
        {
            _listView.Clear();

            bool any = false;
            foreach (var row in _resourcesModule.FoundItems)
            {
                any = true;
                _listView.Add(BuildItemRow(row.Key, row.Value));
            }

            if (!any)
            {
                _listView.Add(new Label("Nothing's been found yet - the crown buys nothing until a scout finds something.")
                {
                    style = { color = new Color(0.7f, 0.7f, 0.7f), whiteSpace = WhiteSpace.Normal }
                });
            }

            RefreshDetail();
        }

        private VisualElement BuildItemRow(string itemId, FoundResourceEntry entry)
        {
            bool isWater = itemId == ResourcesModule.WaterItemId;
            int totalHeld = isWater ? 0 : TotalHeldAcrossStockpiles(itemId);

            var row = new VisualElement { style = { marginBottom = 8 } };

            var titleRow = new VisualElement { style = { flexDirection = FlexDirection.Row, justifyContent = Justify.SpaceBetween } };
            titleRow.Add(new Label($"{DisplayNameForItem(itemId)}: {totalHeld}") { style = { color = Color.white } });
            titleRow.Add(new Button(() => SelectEntry(itemId)) { text = "i", style = { width = 22, height = 22 } });
            row.Add(titleRow);

            var toggleRow = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginTop = 2 } };

            var toggle = new Toggle { value = entry.HarvestOn, style = { marginRight = 4, marginLeft = 0 } };
            if (isWater)
            {
                toggle.SetEnabled(false);
            }
            else
            {
                toggle.RegisterValueChangedCallback(evt => _resourcesModule.SetHarvestOn(itemId, evt.newValue));
            }

            toggleRow.Add(toggle);
            toggleRow.Add(new Label(isWater ? "Harvest (needs containers)" : "Harvest")
            {
                style = { color = isWater ? new Color(0.6f, 0.6f, 0.6f) : (entry.HarvestOn ? new Color(0.6f, 0.9f, 0.6f) : new Color(0.75f, 0.75f, 0.75f)) }
            });

            row.Add(toggleRow);
            return row;
        }

        private int TotalHeldAcrossStockpiles(string itemId)
        {
            int total = 0;
            foreach (var row in _zonesModule.Stockpiles)
            {
                (int amount, _, _) = _zonesModule.GetStockpileItemInfo(row.Key, itemId);
                total += amount;
            }

            return total;
        }

        private void SelectEntry(string itemId)
        {
            _selectedItemId = itemId;
            RefreshDetail();
        }

        private void RefreshDetail()
        {
            if (_selectedItemId == null || !_resourcesModule.TryGetFound(_selectedItemId, out FoundResourceEntry entry))
            {
                _detailLabel.text = "Click a resource's info button to see who found it, and when.";
                return;
            }

            GameDate date = GameDate.FromTick(entry.FoundTick);
            _detailLabel.text = $"{DisplayNameForItem(_selectedItemId)}: found by {entry.FinderName} on {date}.";
        }

        private string DisplayNameForItem(string itemId)
        {
            if (itemId == ResourcesModule.WaterItemId)
            {
                return "Water";
            }

            return _content.TryGet(BuiltInContentTypes.ItemTypeName, itemId, out ContentEntry entry) && entry.Definition is ItemContent item
                ? item.DisplayName
                : itemId;
        }
    }
}
