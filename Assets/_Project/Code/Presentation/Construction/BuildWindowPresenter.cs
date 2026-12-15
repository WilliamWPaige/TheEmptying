using System;
using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Modules.Construction;
using UnityEngine;
using UnityEngine.UIElements;

namespace TheEmptying.Presentation.Construction
{
    /// <summary>
    /// R28: the Build window - every buildable building, its materials
    /// (required, in stock, still needed), and a Build button that arms
    /// the placement ghost (BuildPlacementController). A building whose
    /// materials haven't all been found yet shows what's missing instead
    /// of a Build button. Built the same way as the Jobs/People windows.
    /// </summary>
    public sealed class BuildWindowPresenter : MonoBehaviour, IModalWindow
    {
        private sealed class BuildingRowBinding
        {
            public Label MaterialsLabel;
            public Button BuildButton;
        }

        private ConstructionModule _constructionModule;
        private ContentDatabase _content;
        private Action<string> _onBuildChosen;

        private VisualElement _root;
        private VisualElement _listView;
        private readonly Dictionary<string, BuildingRowBinding> _rows = new Dictionary<string, BuildingRowBinding>();
        private List<string> _lastBuildingIds = new List<string>();

        private bool _wasOpenBeforeModalClose;

        public bool IsOpen => _root != null && _root.style.display == DisplayStyle.Flex;

        public void Initialize(VisualElement uiRoot, ConstructionModule constructionModule, ContentDatabase content, Action<string> onBuildChosen)
        {
            _constructionModule = constructionModule;
            _content = content;
            _onBuildChosen = onBuildChosen;
            BuildUi(uiRoot);
        }

        /// <summary>After a load, the simulation (and its modules) are new instances; this window closes and starts fresh next time it's opened.</summary>
        public void Rebind(ConstructionModule constructionModule, ContentDatabase content)
        {
            _constructionModule = constructionModule;
            _content = content;
            _lastBuildingIds = new List<string>();
            Close();
        }

        public void Open()
        {
            RefreshRowsIfChanged();
            RefreshValuesInPlace();
            _root.style.display = DisplayStyle.Flex;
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

            RefreshRowsIfChanged();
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
            headerRow.Add(new Label("Build") { style = { color = Color.white, fontSize = 18, unityFontStyleAndWeight = FontStyle.Bold } });
            headerRow.Add(new Button(Close) { text = "X", style = { width = 26, height = 26 } });
            _root.Add(headerRow);

            var scrollView = new ScrollView { style = { flexGrow = 1 } };
            _listView = scrollView;
            _root.Add(scrollView);

            uiRoot.Add(_root);
        }

        private void RefreshRowsIfChanged()
        {
            List<string> current = _constructionModule.MenuBuildings().Select(b => b.Id).ToList();
            if (current.SequenceEqual(_lastBuildingIds))
            {
                return;
            }

            _lastBuildingIds = current;
            _rows.Clear();
            _listView.Clear();

            if (current.Count == 0)
            {
                _listView.Add(new Label("Nothing to build yet.") { style = { color = new Color(0.6f, 0.6f, 0.6f) } });
                return;
            }

            foreach (string buildingId in current)
            {
                _listView.Add(BuildBuildingRow(buildingId));
            }
        }

        private VisualElement BuildBuildingRow(string buildingId)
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

            row.Add(new Label(DisplayNameForBuilding(buildingId)) { style = { color = Color.white, unityFontStyleAndWeight = FontStyle.Bold } });

            var materialsLabel = new Label { style = { color = new Color(0.8f, 0.8f, 0.8f), whiteSpace = WhiteSpace.Normal, marginTop = 2, marginBottom = 4 } };
            row.Add(materialsLabel);

            var buildButton = new Button(() => ChooseBuilding(buildingId)) { text = "Build", style = { height = 26, width = 80 } };
            row.Add(buildButton);

            _rows[buildingId] = new BuildingRowBinding { MaterialsLabel = materialsLabel, BuildButton = buildButton };
            return row;
        }

        private void ChooseBuilding(string buildingId)
        {
            Close();
            _onBuildChosen?.Invoke(buildingId);
        }

        private void RefreshValuesInPlace()
        {
            foreach (BuildingContent building in _constructionModule.MenuBuildings())
            {
                if (!_rows.TryGetValue(building.Id, out BuildingRowBinding binding))
                {
                    continue;
                }

                if (!_constructionModule.IsUnlocked(building))
                {
                    List<string> missing = _constructionModule.NotYetFoundMaterialIds(building).Select(DisplayNameForItem).ToList();
                    binding.MaterialsLabel.text = $"Needs to be found first: {string.Join(", ", missing)}";
                    binding.BuildButton.style.display = DisplayStyle.None;
                    continue;
                }

                binding.BuildButton.style.display = DisplayStyle.Flex;
                binding.MaterialsLabel.text = string.Join("\n", building.Materials.Select(MaterialLine));
            }
        }

        private string MaterialLine(BuildingMaterialRequirement material)
        {
            int inStock = _constructionModule.GetAvailableStock(material.Item.Id);
            int stillNeeded = Math.Max(0, material.Amount - inStock);
            return $"{DisplayNameForItem(material.Item.Id)}: {material.Amount} required, {inStock} in stock, {stillNeeded} still needed";
        }

        private string DisplayNameForBuilding(string buildingId)
        {
            return _content.TryGet(BuiltInContentTypes.BuildingTypeName, buildingId, out ContentEntry entry) && entry.Definition is BuildingContent building
                ? building.DisplayName
                : buildingId;
        }

        private string DisplayNameForItem(string itemId)
        {
            return _content.TryGet(BuiltInContentTypes.ItemTypeName, itemId, out ContentEntry entry) && entry.Definition is ItemContent item
                ? item.DisplayName
                : itemId;
        }
    }
}
