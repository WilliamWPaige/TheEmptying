using System;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Modules.Construction;
using TheEmptying.Modules.People;
using UnityEngine;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.Selection
{
    /// <summary>
    /// R28: an info window selection for a building site - its building
    /// name, current stage, a progress bar, materials delivered and still
    /// needed, who's building it, and Cancel (with a confirmation,
    /// "Taking down..." while a cancelled site's existing work is being
    /// removed instead of a Cancel button).
    /// </summary>
    public sealed class ConstructionSiteSelectionTarget : ISelectionTarget
    {
        private readonly ConstructionModule _constructionModule;
        private readonly PeopleModule _peopleModule;
        private readonly ContentDatabase _content;
        private readonly EntityId _id;
        private readonly Action<string> _showToast;

        private bool _confirmingCancel;

        public ConstructionSiteSelectionTarget(ConstructionModule constructionModule, PeopleModule peopleModule, ContentDatabase content, EntityId id, Action<string> showToast)
        {
            _constructionModule = constructionModule;
            _peopleModule = peopleModule;
            _content = content;
            _id = id;
            _showToast = showToast;
        }

        public Vector2 Footprint
        {
            get
            {
                return _constructionModule.TryGetSite(_id, out ConstructionSiteState site)
                    ? new Vector2(site.FootprintWidth, site.FootprintDepth)
                    : Vector2.one;
            }
        }

        public bool TryGetWorldPosition(out Vector3 worldPosition)
        {
            if (_constructionModule.TryGetSite(_id, out ConstructionSiteState site))
            {
                worldPosition = new Vector3((float)site.WorldX, 0f, (float)site.WorldZ);
                return true;
            }

            worldPosition = default;
            return false;
        }

        public void BuildContent(VisualElement container)
        {
            if (!_constructionModule.TryGetSite(_id, out ConstructionSiteState site))
            {
                return;
            }

            ConstructionSiteDisplayInfo? info = _constructionModule.GetDisplayInfo(_id);
            if (!info.HasValue)
            {
                return;
            }

            if (_confirmingCancel)
            {
                BuildCancelConfirmContent(container, site);
                return;
            }

            container.Add(new Label(DisplayNameFor(site.ContentId))
            {
                style = { color = Color.white, fontSize = 20, unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 4 }
            });

            if (info.Value.IsCancelling)
            {
                container.Add(new Label($"Taking down... {info.Value.TakedownFraction * 100:0}%")
                {
                    style = { color = new Color(0.95f, 0.7f, 0.3f), marginBottom = 10 }
                });
                return;
            }

            container.Add(new Label($"Stage {info.Value.StageIndex0Based + 1} of {info.Value.StageCount}")
            {
                style = { color = new Color(0.8f, 0.8f, 0.8f), marginBottom = 4 }
            });

            container.Add(BuildProgressBar(info.Value.StageWorkFraction));

            container.Add(new Label("Materials") { style = { color = Color.white, unityFontStyleAndWeight = FontStyle.Bold, marginTop = 8, marginBottom = 2 } });
            foreach ((string itemId, int delivered, int stillNeeded) in _constructionModule.GetMaterialsStatus(_id))
            {
                container.Add(new Label($"{DisplayNameForItem(itemId)}: {delivered} delivered, {stillNeeded} still needed")
                {
                    style = { color = new Color(0.85f, 0.85f, 0.85f), whiteSpace = WhiteSpace.Normal, marginBottom = 2 }
                });
            }

            var builders = _constructionModule.GetAssignedBuilders(_id);
            container.Add(new Label("Builders working") { style = { color = Color.white, unityFontStyleAndWeight = FontStyle.Bold, marginTop = 8, marginBottom = 2 } });
            container.Add(new Label(builders.Count == 0 ? "Nobody yet." : string.Join(", ", builders.Select(BuilderName)))
            {
                style = { color = new Color(0.85f, 0.85f, 0.85f), whiteSpace = WhiteSpace.Normal, marginBottom = 10 }
            });

            container.Add(new Button(RequestCancel) { text = "Cancel", style = { width = 90 } });
        }

        private static VisualElement BuildProgressBar(double fraction)
        {
            var background = new VisualElement
            {
                style = { height = 10, marginBottom = 4, backgroundColor = new Color(1f, 1f, 1f, 0.15f) }
            };

            var fill = new VisualElement
            {
                style = { height = 10, width = Length.Percent((float)(Mathf.Clamp01((float)fraction) * 100)), backgroundColor = new Color(0.4f, 0.8f, 0.4f) }
            };

            background.Add(fill);
            return background;
        }

        private void BuildCancelConfirmContent(VisualElement container, ConstructionSiteState site)
        {
            container.Add(new Label($"Cancel this {DisplayNameFor(site.ContentId)}?")
            {
                style = { color = Color.white, whiteSpace = WhiteSpace.Normal, marginBottom = 12 }
            });

            var buttonRow = new VisualElement { style = { flexDirection = FlexDirection.Row } };
            buttonRow.Add(new Button(ConfirmCancel) { text = "Yes", style = { width = 90, marginRight = 8 } });
            buttonRow.Add(new Button(() => _confirmingCancel = false) { text = "No", style = { width = 90 } });
            container.Add(buttonRow);
        }

        private void RequestCancel()
        {
            _confirmingCancel = true;
        }

        private void ConfirmCancel()
        {
            _confirmingCancel = false;
            if (!_constructionModule.TryCancelSite(_id))
            {
                _showToast?.Invoke("Could not cancel this site.");
            }
        }

        private string BuilderName(EntityId personId)
        {
            return _peopleModule.TryGetPerson(personId, out PersonState person) ? person.Name : "?";
        }

        private string DisplayNameFor(string contentId)
        {
            return _content.TryGet(BuiltInContentTypes.BuildingTypeName, contentId, out ContentEntry entry) && entry.Definition is BuildingContent building
                ? building.DisplayName
                : contentId;
        }

        private string DisplayNameForItem(string itemId)
        {
            return _content.TryGet(BuiltInContentTypes.ItemTypeName, itemId, out ContentEntry entry) && entry.Definition is ItemContent item
                ? item.DisplayName
                : itemId;
        }
    }
}
