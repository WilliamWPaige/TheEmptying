using System;
using TheEmptying.Core.Content;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.Construction;
using TheEmptying.Modules.Fog;
using TheEmptying.Modules.Jobs;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.People;
using TheEmptying.Modules.Ponds;
using TheEmptying.Modules.Zones;
using TheEmptying.Presentation;
using TheEmptying.Presentation.Construction;
using TheEmptying.Presentation.Content;
using TheEmptying.Presentation.People;
using TheEmptying.Presentation.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UIElements;
using BuildingPresenter = TheEmptying.Presentation.Buildings.BuildingPresenter;
using ZonePresenter = TheEmptying.Presentation.Zones.ZonePresenter;
using ZoningMenuPresenter = TheEmptying.Presentation.Zones.ZoningMenuPresenter;
using StockpileStackPresenter = TheEmptying.Presentation.Zones.StockpileStackPresenter;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.Selection
{
    /// <summary>
    /// R8: the single click router for the map - a person, a resource or
    /// (R11) a building clicked becomes the selection, shown in the
    /// docked info window with a highlight; clicking anything else (or
    /// losing the thing that was selected) clears it. Clicks on UI never
    /// reach this. R11 also checks the starting site marker first, while
    /// it still exists.
    /// </summary>
    public sealed class WorldSelectionPresenter : MonoBehaviour, IModalWindow
    {
        private PeopleModule _peopleModule;
        private JobsModule _jobsModule;
        private MapModule _mapModule;
        private BuildingsModule _buildingsModule;
        private ZonesModule _zonesModule;
        private PondsModule _pondsModule;
        private LooseItemsModule _looseItemsModule;
        private ConstructionModule _constructionModule;
        private FogModule _fogModule;
        private ContentDatabase _content;
        private FloatingOrigin _floatingOrigin;
        private StrategyCameraController _cameraController;
        private PersonPresenter _personPresenter;
        private BuildingPresenter _buildingPresenter;
        private ZonePresenter _zonePresenter;
        private StockpileStackPresenter _stockpileStackPresenter;
        private ConstructionSitePresenter _constructionSitePresenter;
        private TemporaryChunkDecorations _decorations;
        private PondsPresenter _pondsPresenter;
        private LooseItemPresenter _looseItemPresenter;
        private Camera _camera;
        private VisualElement _uiRoot;
        private Action<string> _showToast;

        private readonly InfoWindowPresenter _infoWindow = new InfoWindowPresenter();
        private ISelectionTarget _current;
        private GameObject _highlight;

        /// <summary>R9: what was selected right before the Escape menu force-hid this window, for ForceReopenAfterModal to restore; null when nothing was selected at the time.</summary>
        private ISelectionTarget _hiddenByModal;

        /// <summary>The selected person's Id, for the People cheat's "remove selected person"; null if nothing is selected or the selection isn't a person.</summary>
        public EntityId? SelectedPersonId => _current is PersonSelectionTarget person ? person.Id : (EntityId?)null;

        /// <summary>R12: the selected zone's Id, for the Stockpile cheat's "add to selected stockpile"; null if nothing is selected or the selection isn't a zone.</summary>
        public EntityId? SelectedZoneId => _current is ZoneSelectionTarget zone ? zone.Id : (EntityId?)null;

        /// <summary>R17: the selected pond's Id, for the Resources cheat's "Empty pond"/"Fill pond"; null if nothing is selected or the selection isn't a pond.</summary>
        public EntityId? SelectedPondId => _current is PondSelectionTarget pond ? pond.Id : (EntityId?)null;

        public bool IsOpen => _infoWindow.IsOpen;

        /// <summary>R11: the starting site's marker, while it still exists (set by GameBootstrap; cleared once the kingdom is founded, since it's gone for good).</summary>
        public StartingSiteMarkerPresenter SiteMarker { get; set; }

        /// <summary>R18: set by GameBootstrap right after both are built. While the zoning menu is open, world clicks are ignored the same way - it hides this window's selection entirely anyway, but this also stops a click from quietly re-selecting something underneath it.</summary>
        public ZoningMenuPresenter ZoningMenu { get; set; }

        /// <summary>R11: called when the starting site marker is clicked - GameBootstrap opens the founding popup.</summary>
        public Action OnSiteMarkerClicked { get; set; }

        /// <summary>R21: set by GameBootstrap right after both are built - a selected zone's info window Modify button comes here, to open the zoning menu pre-loaded with it.</summary>
        public Action<EntityId> OnModifyZoneRequested { get; set; }

        /// <summary>R28: set by GameBootstrap right after both are built - while the build placement ghost is armed, world clicks place or are swallowed by it instead of selecting whatever's underneath.</summary>
        public BuildPlacementController BuildPlacement { get; set; }

        public void Initialize(
            PeopleModule peopleModule,
            JobsModule jobsModule,
            MapModule mapModule,
            BuildingsModule buildingsModule,
            ZonesModule zonesModule,
            PondsModule pondsModule,
            LooseItemsModule looseItemsModule,
            ConstructionModule constructionModule,
            FogModule fogModule,
            ContentDatabase content,
            FloatingOrigin floatingOrigin,
            StrategyCameraController cameraController,
            PersonPresenter personPresenter,
            BuildingPresenter buildingPresenter,
            ZonePresenter zonePresenter,
            StockpileStackPresenter stockpileStackPresenter,
            ConstructionSitePresenter constructionSitePresenter,
            TemporaryChunkDecorations decorations,
            PondsPresenter pondsPresenter,
            LooseItemPresenter looseItemPresenter,
            Camera camera,
            VisualElement uiRoot,
            Action<string> showToast)
        {
            _peopleModule = peopleModule;
            _jobsModule = jobsModule;
            _mapModule = mapModule;
            _buildingsModule = buildingsModule;
            _zonesModule = zonesModule;
            _pondsModule = pondsModule;
            _looseItemsModule = looseItemsModule;
            _constructionModule = constructionModule;
            _fogModule = fogModule;
            _content = content;
            _floatingOrigin = floatingOrigin;
            _cameraController = cameraController;
            _personPresenter = personPresenter;
            _buildingPresenter = buildingPresenter;
            _zonePresenter = zonePresenter;
            _stockpileStackPresenter = stockpileStackPresenter;
            _constructionSitePresenter = constructionSitePresenter;
            _decorations = decorations;
            _pondsPresenter = pondsPresenter;
            _looseItemPresenter = looseItemPresenter;
            _camera = camera;
            _uiRoot = uiRoot;
            _showToast = showToast;

            _infoWindow.Initialize(uiRoot, CenterCameraOnSelection, ClearSelection);
            BuildHighlight();
        }

        /// <summary>After a load, the simulation (and its modules) are new instances; the old selection no longer means anything.</summary>
        public void Rebind(PeopleModule peopleModule, JobsModule jobsModule, MapModule mapModule, BuildingsModule buildingsModule, ZonesModule zonesModule, PondsModule pondsModule, LooseItemsModule looseItemsModule, ConstructionModule constructionModule, FogModule fogModule, ContentDatabase content)
        {
            _peopleModule = peopleModule;
            _jobsModule = jobsModule;
            _mapModule = mapModule;
            _buildingsModule = buildingsModule;
            _zonesModule = zonesModule;
            _pondsModule = pondsModule;
            _looseItemsModule = looseItemsModule;
            _constructionModule = constructionModule;
            _fogModule = fogModule;
            _content = content;
            ClearSelection();
        }

        public void ClearSelection()
        {
            _current = null;
            _infoWindow.Hide();
            _highlight.SetActive(false);
            _zonePresenter?.SetSelected(null);
        }

        /// <summary>Escape's entry point for the info window (fits between the debug window and the Escape menu in GameBootstrap's priority order).</summary>
        public void HandleEscapePressed()
        {
            ClearSelection();
        }

        /// <summary>R9: the Escape menu is modal - it hides this window while open, remembering the selection so Close() can bring it back.</summary>
        public void ForceCloseForModal()
        {
            _hiddenByModal = _current;
            if (_current != null)
            {
                ClearSelection();
            }
        }

        /// <summary>R9: undoes ForceCloseForModal once the Escape menu closes; a no-op if nothing was selected at the time.</summary>
        public void ForceReopenAfterModal()
        {
            if (_hiddenByModal == null)
            {
                return;
            }

            Select(_hiddenByModal);
            _hiddenByModal = null;
        }

        /// <summary>R26b: the People window's row click - selects this person, same as clicking them in the world, and centers the camera on them, same as the info window's Center camera button. A no-op if the person no longer exists.</summary>
        public void SelectPersonAndCenterCamera(EntityId personId)
        {
            if (!_peopleModule.TryGetPerson(personId, out _))
            {
                return;
            }

            Select(new PersonSelectionTarget(_peopleModule, _jobsModule, _content, personId));
            CenterCameraOnSelection();
        }

        private void Update()
        {
            if (_mapModule == null)
            {
                return;
            }

            HandleClick();

            if (_current == null)
            {
                return;
            }

            if (!_current.TryGetWorldPosition(out Vector3 worldPosition))
            {
                ClearSelection();
                return;
            }

            if (!(_current is ZoneSelectionTarget))
            {
                PositionHighlight(worldPosition, _current.Footprint);
            }

            _infoWindow.Refresh(_current);
        }

        private void HandleClick()
        {
            if (Mouse.current == null || !Mouse.current.leftButton.wasPressedThisFrame)
            {
                return;
            }

            if (ZoningMenu != null && ZoningMenu.IsOpen)
            {
                return;
            }

            if (BuildPlacement != null && BuildPlacement.IsArmed)
            {
                return;
            }

            Vector2 mousePosition = Mouse.current.position.ReadValue();
            if (UiInputUtility.IsPointerOverUi(_uiRoot, mousePosition))
            {
                return;
            }

            Ray ray = _camera.ScreenPointToRay(mousePosition);
            if (Physics.Raycast(ray, out RaycastHit hit))
            {
                if (SiteMarker != null && SiteMarker.IsPart(hit.collider.gameObject))
                {
                    OnSiteMarkerClicked?.Invoke();
                    return;
                }

                // R31: nothing in an Unexplored square can be selected.
                if (_fogModule != null)
                {
                    Vector3 hitWorld = _floatingOrigin.RenderToWorld(hit.point);
                    if (_fogModule.IsUnexplored(hitWorld.x, hitWorld.z))
                    {
                        ClearSelection();
                        return;
                    }
                }

                if (_personPresenter.TryGetEntityForInstance(hit.collider.gameObject, out EntityId personId))
                {
                    Select(new PersonSelectionTarget(_peopleModule, _jobsModule, _content, personId));
                    return;
                }

                if (_decorations.TryGetPlacement(hit.collider.gameObject, out ChunkPlacement placement))
                {
                    ResourceAsset asset = _decorations.GetAsset(placement.Kind);
                    if (asset != null)
                    {
                        Select(new ResourceSelectionTarget(_mapModule, _content, asset, placement));
                        return;
                    }
                }

                if (_pondsPresenter != null && _pondsPresenter.TryGetPondForInstance(hit.collider.gameObject, out EntityId pondId))
                {
                    Select(new PondSelectionTarget(_pondsModule, pondId));
                    return;
                }

                if (_buildingPresenter != null && _buildingPresenter.TryGetBuildingForInstance(hit.collider.gameObject, out EntityId buildingId))
                {
                    Select(new BuildingSelectionTarget(_buildingsModule, _peopleModule, _content, buildingId));
                    return;
                }

                if (_constructionSitePresenter != null && _constructionSitePresenter.TryGetSiteForInstance(hit.collider.gameObject, out EntityId siteId))
                {
                    Select(new ConstructionSiteSelectionTarget(_constructionModule, _peopleModule, _content, siteId, _showToast));
                    return;
                }

                if (_zonePresenter != null && _zonePresenter.TryGetZoneForInstance(hit.collider.gameObject, out EntityId zoneId))
                {
                    Select(new ZoneSelectionTarget(_zonesModule, _content, _mapModule, zoneId, HandleZoneRemoved, RefreshZoneVisuals, OnModifyZoneRequested, _showToast));
                    return;
                }

                if (_looseItemPresenter != null && _looseItemPresenter.TryGetLooseItemForInstance(hit.collider.gameObject, out EntityId looseItemId))
                {
                    Select(new LooseItemSelectionTarget(_looseItemsModule, _mapModule, _content, looseItemId));
                    return;
                }
            }

            ClearSelection();
        }

        /// <summary>R21: a zone fully deleted (no occupied spots left) - the zone is already gone from ZonesModule; clear the selection (RefreshZoneVisuals already redrew the ground, via onZoneChanged).</summary>
        private void HandleZoneRemoved()
        {
            ClearSelection();
        }

        /// <summary>R21: the zone's cells or spots changed (a partial or full Delete) - redraw the ground and stockpile stacks so the visual matches, without necessarily closing the selection.</summary>
        private void RefreshZoneVisuals()
        {
            _zonePresenter?.Rebuild(_zonesModule);
            _stockpileStackPresenter?.Rebuild(_zonesModule);
        }

        private void Select(ISelectionTarget target)
        {
            _current = target;
            _infoWindow.Show(target);

            if (target is ZoneSelectionTarget zoneTarget)
            {
                _highlight.SetActive(false);
                _zonePresenter?.SetSelected(zoneTarget.Id);
                return;
            }

            _zonePresenter?.SetSelected(null);
            if (target.TryGetWorldPosition(out Vector3 worldPosition))
            {
                PositionHighlight(worldPosition, target.Footprint);
            }
        }

        private void CenterCameraOnSelection()
        {
            if (_current != null && _current.TryGetWorldPosition(out Vector3 worldPosition))
            {
                _cameraController.SetFocusPoint(worldPosition.x, worldPosition.z);
            }
        }

        private void PositionHighlight(Vector3 worldPosition, Vector2 footprint)
        {
            Vector3 renderPosition = _floatingOrigin.WorldToRender(worldPosition) + new Vector3(0f, 0.05f, 0f);
            _highlight.transform.position = renderPosition;
            _highlight.transform.localScale = new Vector3(footprint.x, footprint.y, 1f);
            _highlight.SetActive(true);
        }

        private void BuildHighlight()
        {
            _highlight = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _highlight.name = "Selection Highlight";

            Collider highlightCollider = _highlight.GetComponent<Collider>();
            if (highlightCollider != null)
            {
                Destroy(highlightCollider);
            }

            _highlight.transform.rotation = Quaternion.Euler(90f, 0f, 0f);

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            var material = new Material(shader) { name = "SelectionHighlightMaterial", color = new Color(0.2f, 0.7f, 1f, 1f) };

            var renderer = _highlight.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            _highlight.SetActive(false);
        }
    }
}
