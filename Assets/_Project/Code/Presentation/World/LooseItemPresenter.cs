using System.Collections.Generic;
using TheEmptying.Core.Content;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.Zones;
using TheEmptying.Presentation.Zones;
using UnityEngine;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.World
{
    /// <summary>
    /// R23: draws every loose item pile on the ground as a single
    /// placeholder brown box, sized like a quarter stockpile pile (the
    /// same SpotSizeMetersSettingId/PileBoxCoverageFractionSettingId
    /// math StockpileStackPresenter uses), sitting on the ground like
    /// everything else. Each box keeps its collider (unlike a stockpile
    /// pile's) so it can be clicked and selected. Shows the item's own
    /// icon badge (the "Item icons" overlay toggle) with a hover
    /// name/amount tooltip, mirroring StockpileStackPresenter's badge.
    /// Syncs straight from LooseItemsModule.Items every frame - piles
    /// come and go as drops/pickups/eating happen.
    /// </summary>
    public sealed class LooseItemPresenter : MonoBehaviour
    {
        private const float BadgeSizePixels = 20f;
        private const float BadgeHeightAboveGroundMeters = 0.9f;

        private ContentDatabase _content;
        private SettingsRegistry _settings;
        private MapModule _mapModule;
        private LooseItemsModule _looseItemsModule;
        private FloatingOrigin _floatingOrigin;
        private Camera _camera;
        private VisualElement _uiRoot;
        private Transform _root;

        private VisualElement _tooltip;
        private Label _tooltipLabel;

        private readonly Dictionary<EntityId, PileVisual> _visuals = new Dictionary<EntityId, PileVisual>();
        private readonly Dictionary<GameObject, EntityId> _entityByInstance = new Dictionary<GameObject, EntityId>();
        private readonly List<EntityId> _toRemove = new List<EntityId>();
        private bool _iconsVisible = true;

        public void Initialize(ContentDatabase content, SettingsRegistry settings, MapModule mapModule, FloatingOrigin floatingOrigin, Camera camera, VisualElement uiRoot)
        {
            _content = content;
            _settings = settings;
            _mapModule = mapModule;
            _floatingOrigin = floatingOrigin;
            _camera = camera;
            _uiRoot = uiRoot;

            _root = new GameObject("LooseItems").transform;
            _floatingOrigin.Shifted += delta => _root.position -= delta;

            _tooltipLabel = new Label { style = { color = Color.white } };
            _tooltip = new VisualElement
            {
                style =
                {
                    position = Position.Absolute,
                    display = DisplayStyle.None,
                    backgroundColor = new Color(0f, 0f, 0f, 0.75f),
                    paddingLeft = 6,
                    paddingRight = 6,
                    paddingTop = 3,
                    paddingBottom = 3
                }
            };
            _tooltip.Add(_tooltipLabel);
            _uiRoot.Add(_tooltip);
        }

        /// <summary>After a load, the content database and settings registry are new instances.</summary>
        public void Rebind(ContentDatabase content, SettingsRegistry settings, MapModule mapModule)
        {
            _content = content;
            _settings = settings;
            _mapModule = mapModule;
        }

        public void SetIconsVisible(bool visible)
        {
            _iconsVisible = visible;
            if (!visible)
            {
                _tooltip.style.display = DisplayStyle.None;
            }

            foreach (PileVisual visual in _visuals.Values)
            {
                visual.Badge.style.display = visible ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        /// <summary>Resolves a clicked GameObject back to the loose item pile it's currently drawing, if any.</summary>
        public bool TryGetLooseItemForInstance(GameObject instance, out EntityId id) => _entityByInstance.TryGetValue(instance, out id);

        /// <summary>Tears down and rebuilds every visual from scratch - call after a load, which replaces the LooseItemsModule instance Update reads from every frame.</summary>
        public void Rebuild(LooseItemsModule looseItemsModule)
        {
            _looseItemsModule = looseItemsModule;

            foreach (PileVisual visual in _visuals.Values)
            {
                DestroyVisual(visual);
            }

            _visuals.Clear();
            _entityByInstance.Clear();

            Refresh();
        }

        private void Update()
        {
            if (_looseItemsModule == null)
            {
                return;
            }

            Refresh();

            foreach (PileVisual visual in _visuals.Values)
            {
                UpdateBadgePosition(visual);
            }
        }

        private void Refresh()
        {
            foreach (KeyValuePair<EntityId, LooseItemState> row in _looseItemsModule.Items)
            {
                if (!_visuals.TryGetValue(row.Key, out PileVisual visual))
                {
                    visual = BuildVisual(row.Key, row.Value);
                    _visuals[row.Key] = visual;
                }

                visual.LastItemContentId = row.Value.ItemContentId;
                visual.LastAmount = row.Value.Amount;
            }

            _toRemove.Clear();
            foreach (EntityId id in _visuals.Keys)
            {
                if (!_looseItemsModule.TryGetItem(id, out _))
                {
                    _toRemove.Add(id);
                }
            }

            foreach (EntityId id in _toRemove)
            {
                DestroyVisual(_visuals[id]);
                _visuals.Remove(id);
            }
        }

        private PileVisual BuildVisual(EntityId id, LooseItemState state)
        {
            double spotSize = _settings.Get(ZonesModule.SpotSizeMetersSettingId);
            double coverage = _settings.Get(StockpileStackPresenter.PileBoxCoverageFractionSettingId);
            double cellSize = _mapModule.CellSizeMeters;
            float boxSide = (float)(spotSize * 0.5 * coverage);

            double worldX = (state.Cell.X + 0.5) * cellSize;
            double worldZ = (state.Cell.Z + 0.5) * cellSize;

            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = "LooseItem";
            box.transform.SetParent(_root, worldPositionStays: false);
            box.transform.localScale = new Vector3(boxSide, StockpileStackPresenter.BoxSizeMeters, boxSide);

            float groundOffset = GroundPlacement.PivotHeightAboveBase(box);
            var worldPos = new Vector3((float)worldX, groundOffset, (float)worldZ);
            box.transform.position = _floatingOrigin.WorldToRender(worldPos);
            ApplyPlaceholderBrownMaterial(box);

            var badge = new VisualElement
            {
                style =
                {
                    position = Position.Absolute,
                    display = _iconsVisible ? DisplayStyle.Flex : DisplayStyle.None,
                    width = BadgeSizePixels,
                    height = BadgeSizePixels,
                    borderTopLeftRadius = BadgeSizePixels * 0.5f,
                    borderTopRightRadius = BadgeSizePixels * 0.5f,
                    borderBottomLeftRadius = BadgeSizePixels * 0.5f,
                    borderBottomRightRadius = BadgeSizePixels * 0.5f,
                    justifyContent = Justify.Center,
                    alignItems = Align.Center,
                    backgroundColor = PlaceholderBadgeColor(state.ItemContentId)
                }
            };
            var badgeLabel = new Label
            {
                text = DisplayNameForItem(state.ItemContentId).Substring(0, 1).ToUpperInvariant(),
                style = { color = Color.white, fontSize = 12, unityFontStyleAndWeight = FontStyle.Bold }
            };
            badge.Add(badgeLabel);
            badge.RegisterCallback<PointerEnterEvent>(_ => ShowTooltip(badge));
            badge.RegisterCallback<PointerLeaveEvent>(_ => _tooltip.style.display = DisplayStyle.None);
            _uiRoot.Add(badge);

            _entityByInstance[box] = id;

            return new PileVisual
            {
                Box = box,
                Badge = badge,
                WorldX = worldX,
                WorldZ = worldZ
            };
        }

        private void UpdateBadgePosition(PileVisual visual)
        {
            if (visual.Badge.style.display == DisplayStyle.None || _uiRoot.panel == null)
            {
                return;
            }

            var worldPos = new Vector3((float)visual.WorldX, BadgeHeightAboveGroundMeters, (float)visual.WorldZ);
            Vector3 renderPos = _floatingOrigin.WorldToRender(worldPos);
            Vector3 viewportPoint = _camera.WorldToViewportPoint(renderPos);

            if (viewportPoint.z <= 0f || viewportPoint.x < 0f || viewportPoint.x > 1f || viewportPoint.y < 0f || viewportPoint.y > 1f)
            {
                visual.Badge.style.visibility = Visibility.Hidden;
                return;
            }

            visual.Badge.style.visibility = Visibility.Visible;

            Vector2 panelPosition = RuntimePanelUtils.CameraTransformWorldToPanel(_uiRoot.panel, renderPos, _camera);
            visual.Badge.style.left = panelPosition.x - BadgeSizePixels * 0.5f;
            visual.Badge.style.top = panelPosition.y - BadgeSizePixels * 0.5f;
        }

        private void ShowTooltip(VisualElement badge)
        {
            PileVisual visual = null;
            foreach (PileVisual candidate in _visuals.Values)
            {
                if (candidate.Badge == badge)
                {
                    visual = candidate;
                    break;
                }
            }

            if (visual == null)
            {
                return;
            }

            _tooltipLabel.text = $"{DisplayNameForItem(visual.LastItemContentId)}: {visual.LastAmount}";
            _tooltip.style.left = badge.style.left.value.value + BadgeSizePixels + 4f;
            _tooltip.style.top = badge.style.top.value.value;
            _tooltip.style.display = DisplayStyle.Flex;
        }

        private void DestroyVisual(PileVisual visual)
        {
            _entityByInstance.Remove(visual.Box);
            Destroy(visual.Box);
            visual.Badge.RemoveFromHierarchy();
        }

        private string DisplayNameForItem(string itemContentId)
        {
            if (_content.TryGet(BuiltInContentTypes.ItemTypeName, itemContentId, out ContentEntry entry) && entry.Definition is ItemContent item)
            {
                return item.DisplayName;
            }

            return itemContentId;
        }

        private static void ApplyPlaceholderBrownMaterial(GameObject box)
        {
            Collider collider = box.GetComponent<Collider>();
            if (collider != null)
            {
                collider.isTrigger = false;
            }

            var renderer = box.GetComponent<MeshRenderer>();
            var material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            var brown = new Color(0.4f, 0.26f, 0.14f);
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", brown);
            }
            else
            {
                material.color = brown;
            }

            renderer.sharedMaterial = material;
        }

        /// <summary>A stand-in for the item's own color until real icons exist - stable per item id, so the same item always gets the same badge color.</summary>
        private static Color PlaceholderBadgeColor(string itemContentId)
        {
            int hash = itemContentId.GetHashCode();
            float hue = (hash & 0xFFFF) / (float)0xFFFF;
            return Color.HSVToRGB(hue, 0.55f, 0.85f);
        }

        private sealed class PileVisual
        {
            public GameObject Box;
            public VisualElement Badge;
            public string LastItemContentId;
            public int LastAmount;
            public double WorldX;
            public double WorldZ;
        }
    }
}
