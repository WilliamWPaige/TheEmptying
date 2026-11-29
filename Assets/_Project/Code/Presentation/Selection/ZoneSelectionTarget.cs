using System;
using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.People;
using TheEmptying.Modules.Zones;
using UnityEngine;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.Selection
{
    /// <summary>
    /// R18b: an info window selection for a placed zone - its name, type
    /// and painted area. A Stockpile shows spots used/total, its total
    /// stored amount, and a row per known item (amount, and R22a's Store
    /// only / Don't store toggles). A Living Area shows how many people
    /// are inside it right now. R21: both have a Modify button (opens
    /// the zoning menu with this zone loaded) and a Delete button, which
    /// asks "Delete "name"? This can't be undone." before actually
    /// deleting. A zone's own on-screen highlight is its tint
    /// brightening in place (ZonePresenter), not the generic highlight
    /// quad - Footprint is never actually drawn from for a zone; see
    /// WorldSelectionPresenter.
    /// </summary>
    public sealed class ZoneSelectionTarget : ISelectionTarget
    {
        private readonly ZonesModule _zonesModule;
        private readonly PeopleModule _peopleModule;
        private readonly ContentDatabase _content;
        private readonly MapModule _mapModule;
        private readonly EntityId _id;
        private readonly Action _onRemoved;
        private readonly Action _onZoneChanged;
        private readonly Action<EntityId> _onModify;
        private readonly Action<string> _showToast;

        private bool _confirmingDelete;
        private bool _changingMoveTarget;

        public EntityId Id => _id;

        public ZoneSelectionTarget(ZonesModule zonesModule, PeopleModule peopleModule, ContentDatabase content, MapModule mapModule, EntityId id, Action onRemoved, Action onZoneChanged, Action<EntityId> onModify, Action<string> showToast)
        {
            _zonesModule = zonesModule;
            _peopleModule = peopleModule;
            _content = content;
            _mapModule = mapModule;
            _id = id;
            _onRemoved = onRemoved;
            _onZoneChanged = onZoneChanged;
            _onModify = onModify;
            _showToast = showToast;
        }

        public Vector2 Footprint => Vector2.one;

        public bool TryGetWorldPosition(out Vector3 worldPosition)
        {
            if (_zonesModule.TryGetZone(_id, out ZoneState zone))
            {
                worldPosition = new Vector3((float)zone.CenterX, 0f, (float)zone.CenterZ);
                return true;
            }

            worldPosition = default;
            return false;
        }

        public void BuildContent(VisualElement container)
        {
            if (!_zonesModule.TryGetZone(_id, out ZoneState zone))
            {
                return;
            }

            string name = string.IsNullOrEmpty(zone.Name) ? DisplayNameForZoneType(zone.ZoneTypeId) : zone.Name;

            if (_confirmingDelete)
            {
                BuildDeleteConfirmContent(container, name);
                return;
            }

            container.Add(new Label(name)
            {
                style = { color = Color.white, fontSize = 20, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 4 }
            });
            container.Add(new Label($"{DisplayNameForZoneType(zone.ZoneTypeId)} - {AreaSquareMeters(zone):0.#} m²")
            {
                style = { color = new Color(0.8f, 0.8f, 0.8f), marginBottom = 10 }
            });

            if (zone.ZoneTypeId == ZonesModule.StockpileTypeId)
            {
                BuildStockpileContent(container, zone);
            }
            else if (zone.ZoneTypeId == ZonesModule.LivingAreaTypeId)
            {
                BuildLivingAreaContent(container, zone);
            }

            var buttonRow = new VisualElement { style = { flexDirection = FlexDirection.Row, marginTop = 14 } };
            buttonRow.Add(new Button(RequestModify) { text = "Modify", style = { width = 90, marginRight = 8 } });
            buttonRow.Add(new Button(RequestDelete) { text = "Delete", style = { width = 90 } });
            container.Add(buttonRow);
        }

        private void BuildDeleteConfirmContent(VisualElement container, string name)
        {
            container.Add(new Label($"Delete \"{name}\"? This can't be undone.")
            {
                style = { color = Color.white, whiteSpace = WhiteSpace.Normal, marginBottom = 12 }
            });

            var buttonRow = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            buttonRow.Add(new Button(ConfirmDelete) { text = "Yes", style = { width = 90, marginRight = 8 } });
            buttonRow.Add(new Button(CancelDelete) { text = "No", style = { width = 90 } });
            container.Add(buttonRow);
        }

        private double AreaSquareMeters(ZoneState zone)
        {
            double cellSize = _mapModule.CellSizeMeters;
            return zone.Cells.Count * cellSize * cellSize;
        }

        private void BuildStockpileContent(VisualElement container, ZoneState zone)
        {
            int totalSpots = zone.Spots.Count;
            int usedSpots = zone.Spots.Count(s => s.Piles.Count > 0);
            int totalStored = _zonesModule.GetTotalStoredAmount(_id);

            container.Add(new Label($"Spots: {usedSpots} / {totalSpots}")
            {
                style = { color = Color.white, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 2 }
            });
            container.Add(new Label($"Stored: {totalStored}")
            {
                style = { color = new Color(0.8f, 0.8f, 0.8f), marginBottom = 8 }
            });

            container.Add(BuildItemOptionToggle("Stop incoming", zone.StopIncoming, value => _zonesModule.SetStopIncoming(_id, value)));

            IEnumerable<string> knownItemIds = zone.Spots
                .SelectMany(s => s.Piles)
                .Select(p => p.ItemContentId)
                .Concat(zone.StockpileItems.Keys)
                .Distinct()
                .OrderBy(id => id, StringComparer.Ordinal);

            foreach (string itemId in knownItemIds.ToArray())
            {
                container.Add(BuildStockpileItemRow(zone, itemId));
            }

            BuildMoveSection(container, zone);
        }

        /// <summary>R24: "Receiving from ..." for every stockpile currently moving into this one, then either the "Move to another stockpile" starter, the active/held order's own controls, or (while this zone is itself someone else's target) a short note that it can't start moving out.</summary>
        private void BuildMoveSection(VisualElement container, ZoneState zone)
        {
            var section = new VisualElement { style = { marginTop = 10 } };

            foreach (EntityId sourceId in _zonesModule.IncomingMoveSources(_id))
            {
                section.Add(new Label($"Receiving from {ZoneName(sourceId)}")
                {
                    style = { color = new Color(0.8f, 0.8f, 0.8f), whiteSpace = WhiteSpace.Normal, marginBottom = 2 }
                });
            }

            if (zone.MoveOrder != null)
            {
                BuildActiveMoveOrderContent(section, zone.MoveOrder);
            }
            else if (!_zonesModule.CanStartMove(_id))
            {
                section.Add(new Label("Can't move out while another stockpile is moving into this one.")
                {
                    style = { color = new Color(0.7f, 0.7f, 0.7f), whiteSpace = WhiteSpace.Normal }
                });
            }
            else
            {
                BuildStartMoveContent(section);
            }

            container.Add(section);
        }

        private void BuildStartMoveContent(VisualElement section)
        {
            section.Add(new Label("Move to another stockpile") { style = { color = Color.white, marginBottom = 4 } });

            List<EntityId> eligible = _zonesModule.EligibleMoveTargets(_id).OrderBy(ZoneName, StringComparer.Ordinal).ToList();
            if (eligible.Count == 0)
            {
                section.Add(new Label("No other stockpile to move to.") { style = { color = new Color(0.7f, 0.7f, 0.7f) } });
                return;
            }

            var dropdown = new DropdownField(eligible.Select(ZoneName).ToList(), 0) { style = { marginBottom = 4 } };
            section.Add(dropdown);
            section.Add(new Button(() =>
            {
                if (_zonesModule.StartMove(_id, eligible[dropdown.index]))
                {
                    _onZoneChanged?.Invoke();
                }
            })
            { text = "Move", style = { width = 90 } });
        }

        private void BuildActiveMoveOrderContent(VisualElement section, MoveOrderState order)
        {
            string targetName = ZoneName(order.TargetZoneId);

            if (order.HoldReason == null)
            {
                section.Add(new Label($"Moving to {targetName}") { style = { color = Color.white, marginBottom = 4 } });
                return;
            }

            section.Add(new Label($"Moving to {targetName} - on hold: {order.HoldReason}.")
            {
                style = { color = new Color(0.95f, 0.7f, 0.3f), whiteSpace = WhiteSpace.Normal, marginBottom = 4 }
            });

            if (_changingMoveTarget)
            {
                BuildChangeMoveTargetContent(section);
                return;
            }

            var buttonRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap } };
            buttonRow.Add(new Button(() =>
            {
                _zonesModule.ResumeMove(_id);
                _onZoneChanged?.Invoke();
            })
            { text = "Resume", style = { width = 90, marginRight = 6, marginBottom = 4 } });
            buttonRow.Add(new Button(() =>
            {
                _changingMoveTarget = true;
                _onZoneChanged?.Invoke();
            })
            { text = "Change target", style = { width = 110, marginRight = 6, marginBottom = 4 } });
            buttonRow.Add(new Button(() =>
            {
                _zonesModule.CancelMove(_id);
                _onZoneChanged?.Invoke();
            })
            { text = "Cancel", style = { width = 90, marginBottom = 4 } });
            section.Add(buttonRow);
        }

        private void BuildChangeMoveTargetContent(VisualElement section)
        {
            List<EntityId> eligible = _zonesModule.EligibleMoveTargets(_id).OrderBy(ZoneName, StringComparer.Ordinal).ToList();

            if (eligible.Count == 0)
            {
                section.Add(new Label("No other stockpile to move to.") { style = { color = new Color(0.7f, 0.7f, 0.7f), marginBottom = 4 } });
                section.Add(new Button(() =>
                {
                    _changingMoveTarget = false;
                    _onZoneChanged?.Invoke();
                })
                { text = "Back", style = { width = 90 } });
                return;
            }

            var dropdown = new DropdownField(eligible.Select(ZoneName).ToList(), 0) { style = { marginBottom = 4 } };
            section.Add(dropdown);

            var buttonRow = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            buttonRow.Add(new Button(() =>
            {
                if (_zonesModule.ChangeMoveTarget(_id, eligible[dropdown.index]))
                {
                    _changingMoveTarget = false;
                    _onZoneChanged?.Invoke();
                }
            })
            { text = "Confirm", style = { width = 90, marginRight = 6 } });
            buttonRow.Add(new Button(() =>
            {
                _changingMoveTarget = false;
                _onZoneChanged?.Invoke();
            })
            { text = "Back", style = { width = 90 } });
            section.Add(buttonRow);
        }

        private string ZoneName(EntityId zoneId)
        {
            if (!_zonesModule.TryGetZone(zoneId, out ZoneState zone))
            {
                return "a stockpile";
            }

            return string.IsNullOrEmpty(zone.Name) ? DisplayNameForZoneType(zone.ZoneTypeId) : zone.Name;
        }

        private VisualElement BuildStockpileItemRow(ZoneState zone, string itemId)
        {
            (int amount, bool storeOnly, bool dontStore) = _zonesModule.GetStockpileItemInfo(_id, itemId);

            var row = new VisualElement { style = { marginBottom = 8 } };

            row.Add(new Label($"{DisplayNameForItem(itemId)}: {amount}")
            {
                style = { color = new Color(0.85f, 0.85f, 0.85f), whiteSpace = WhiteSpace.Normal, marginBottom = 2 }
            });

            var toggleRow = new VisualElement { style = { flexDirection = FlexDirection.Row, flexWrap = Wrap.Wrap, alignItems = Align.Center } };
            toggleRow.Add(BuildItemOptionToggle("Store only", storeOnly, value => _zonesModule.SetStoreOnly(_id, itemId, value)));
            toggleRow.Add(BuildItemOptionToggle("Don't store", dontStore, value => _zonesModule.SetDontStore(_id, itemId, value)));
            row.Add(toggleRow);

            return row;
        }

        /// <summary>R22a: a compact checkbox-plus-label pair, built from scratch (not UI Toolkit's own label-and-field layout, which reserves width for a column this row doesn't have) so two of these always fit side by side without a horizontal scrollbar.</summary>
        private static VisualElement BuildItemOptionToggle(string label, bool value, Action<bool> onChanged)
        {
            var wrapper = new VisualElement { style = { flexDirection = FlexDirection.Row, alignItems = Align.Center, marginRight = 12, marginBottom = 2 } };

            var toggle = new Toggle { value = value, style = { marginRight = 4, marginLeft = 0 } };
            toggle.RegisterValueChangedCallback(evt => onChanged(evt.newValue));
            wrapper.Add(toggle);

            wrapper.Add(new Label(label) { style = { color = value ? new Color(0.6f, 0.9f, 0.6f) : new Color(0.75f, 0.75f, 0.75f) } });

            return wrapper;
        }

        private void BuildLivingAreaContent(VisualElement container, ZoneState zone)
        {
            int peopleInside = _peopleModule == null
                ? 0
                : _zonesModule.CountPeopleInside(_id, _peopleModule.People.Select(r => (r.Value.WorldX, r.Value.WorldZ)));

            container.Add(new Label($"People inside: {peopleInside}")
            {
                style = { color = Color.white, unityFontStyleAndWeight = FontStyle.Bold }
            });
        }

        private void RequestModify()
        {
            _onModify?.Invoke(_id);
        }

        private void RequestDelete()
        {
            _confirmingDelete = true;
        }

        private void CancelDelete()
        {
            _confirmingDelete = false;
        }

        private void ConfirmDelete()
        {
            _confirmingDelete = false;
            ZoneDeleteResult result = _zonesModule.DeleteZone(_id);
            _onZoneChanged?.Invoke();

            if (result.FullyDeleted)
            {
                _onRemoved?.Invoke();
                return;
            }

            _showToast?.Invoke($"Could not delete {result.RemainingOccupiedSpots} spot(s) - occupied. Empty them, then delete again.");
        }

        private string DisplayNameForItem(string itemContentId)
        {
            if (_content.TryGet(BuiltInContentTypes.ItemTypeName, itemContentId, out ContentEntry entry) && entry.Definition is ItemContent item)
            {
                return item.DisplayName;
            }

            return itemContentId;
        }

        private string DisplayNameForZoneType(string zoneTypeId)
        {
            if (_content.TryGet(BuiltInContentTypes.ZoneTypeTypeName, zoneTypeId, out ContentEntry entry) && entry.Definition is ZoneTypeDefinition zoneType)
            {
                return zoneType.DisplayName;
            }

            return zoneTypeId;
        }
    }
}
