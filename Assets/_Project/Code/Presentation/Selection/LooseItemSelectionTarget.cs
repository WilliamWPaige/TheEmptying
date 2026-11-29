using TheEmptying.Core.Content;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using UnityEngine;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.Selection
{
    /// <summary>R23: an info window selection for a loose item pile on the ground - its item and amount.</summary>
    public sealed class LooseItemSelectionTarget : ISelectionTarget
    {
        private readonly LooseItemsModule _looseItemsModule;
        private readonly MapModule _mapModule;
        private readonly ContentDatabase _content;
        private readonly EntityId _id;

        public LooseItemSelectionTarget(LooseItemsModule looseItemsModule, MapModule mapModule, ContentDatabase content, EntityId id)
        {
            _looseItemsModule = looseItemsModule;
            _mapModule = mapModule;
            _content = content;
            _id = id;
        }

        public EntityId Id => _id;

        public Vector2 Footprint => Vector2.one;

        public bool TryGetWorldPosition(out Vector3 worldPosition)
        {
            if (_looseItemsModule.TryGetItem(_id, out LooseItemState state))
            {
                double cellSize = _mapModule.CellSizeMeters;
                worldPosition = new Vector3((float)((state.Cell.X + 0.5) * cellSize), 0f, (float)((state.Cell.Z + 0.5) * cellSize));
                return true;
            }

            worldPosition = default;
            return false;
        }

        public void BuildContent(VisualElement container)
        {
            if (!_looseItemsModule.TryGetItem(_id, out LooseItemState state))
            {
                return;
            }

            container.Add(new Label(DisplayNameForItem(state.ItemContentId))
            {
                style = { color = Color.white, fontSize = 20, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 10 }
            });
            container.Add(new Label($"Amount: {state.Amount}") { style = { color = Color.white, marginBottom = 4 } });
            container.Add(new Label($"Cell: ({state.Cell.X}, {state.Cell.Z})") { style = { color = new Color(0.8f, 0.8f, 0.8f) } });
        }

        private string DisplayNameForItem(string itemContentId)
        {
            if (_content.TryGet(BuiltInContentTypes.ItemTypeName, itemContentId, out ContentEntry entry) && entry.Definition is ItemContent item)
            {
                return item.DisplayName;
            }

            return itemContentId;
        }
    }
}
