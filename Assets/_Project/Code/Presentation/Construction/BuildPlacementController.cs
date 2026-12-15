using System;
using System.Collections.Generic;
using System.Linq;
using TheEmptying.Modules.Construction;
using TheEmptying.Modules.Map;
using TheEmptying.Presentation.Content;
using TheEmptying.Presentation.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.Construction
{
    /// <summary>
    /// R28: the build placement ghost - armed from the Build window's own
    /// Build button, it follows the mouse on the cell grid, green where
    /// the building could be placed right now, red where not (see
    /// ConstructionModule.CanPlaceSiteAt). Q/E rotate it in 90 degree
    /// steps; left click places it (and leaves the tool armed, ready for
    /// another); right click or Escape (see GameBootstrap) cancels. The
    /// final building's model is never actually rotated - like
    /// BuildingPresenter, only the footprint (and so the ghost's X/Z
    /// scale) swaps at 90/270, the same simplification a placeholder box
    /// model doesn't need anything more than.
    /// </summary>
    public sealed class BuildPlacementController : MonoBehaviour
    {
        private ConstructionModule _constructionModule;
        private MapModule _mapModule;
        private FloatingOrigin _floatingOrigin;
        private Camera _camera;
        private VisualElement _uiRoot;
        private Action<string> _showToast;

        private readonly Dictionary<string, BuildingAsset> _assetsById = new Dictionary<string, BuildingAsset>();

        private string _armedContentId;
        private int _rotationDegrees;
        private GameObject _ghost;
        private Material[] _ghostMaterials;

        private double _lastCenterX;
        private double _lastCenterZ;
        private bool _lastValid;

        public bool IsArmed => _armedContentId != null;

        public void Initialize(ConstructionModule constructionModule, MapModule mapModule, FloatingOrigin floatingOrigin, Camera camera, VisualElement uiRoot, Action<string> showToast)
        {
            _constructionModule = constructionModule;
            _mapModule = mapModule;
            _floatingOrigin = floatingOrigin;
            _camera = camera;
            _uiRoot = uiRoot;
            _showToast = showToast;

            var catalog = Resources.Load<ContentCatalog>("ContentCatalog");
            if (catalog != null)
            {
                foreach (BuildingAsset asset in catalog.Buildings)
                {
                    if (asset != null)
                    {
                        _assetsById[asset.Id] = asset;
                    }
                }
            }
        }

        /// <summary>After a load, the construction module and map are new instances - any armed placement is abandoned.</summary>
        public void Rebind(ConstructionModule constructionModule, MapModule mapModule)
        {
            Cancel();
            _constructionModule = constructionModule;
            _mapModule = mapModule;
        }

        /// <summary>The Build window's own Build button - arms the ghost for this building. A no-op if its model can't be found.</summary>
        public void Arm(string buildingContentId)
        {
            if (!_assetsById.TryGetValue(buildingContentId, out BuildingAsset asset) || asset.Model == null)
            {
                return;
            }

            DestroyGhost();

            _armedContentId = buildingContentId;
            _rotationDegrees = 0;

            _ghost = UnityEngine.Object.Instantiate(asset.Model);
            foreach (Collider ghostCollider in _ghost.GetComponentsInChildren<Collider>())
            {
                Destroy(ghostCollider);
            }

            _ghostMaterials = _ghost.GetComponentsInChildren<Renderer>().Select(r => r.material).ToArray();
            _ghost.SetActive(false);
        }

        /// <summary>Right click, Escape, or arming a different building - un-arms and removes the ghost.</summary>
        public void Cancel()
        {
            _armedContentId = null;
            DestroyGhost();
        }

        private void DestroyGhost()
        {
            if (_ghost != null)
            {
                Destroy(_ghost);
                _ghost = null;
                _ghostMaterials = null;
            }
        }

        private void Update()
        {
            if (!IsArmed)
            {
                return;
            }

            if (Mouse.current == null)
            {
                _ghost.SetActive(false);
                return;
            }

            HandleRotateKeys();

            if (Mouse.current.rightButton.wasPressedThisFrame)
            {
                Cancel();
                return;
            }

            Vector2 mousePosition = Mouse.current.position.ReadValue();
            if (UiInputUtility.IsPointerOverUi(_uiRoot, mousePosition) || !TryGetGroundCell(mousePosition, out CellCoord hoverCell))
            {
                _ghost.SetActive(false);
                return;
            }

            UpdateGhost(hoverCell);

            if (Mouse.current.leftButton.wasPressedThisFrame)
            {
                TryPlaceAtLastHover();
            }
        }

        private void HandleRotateKeys()
        {
            if (Keyboard.current == null)
            {
                return;
            }

            if (Keyboard.current.qKey.wasPressedThisFrame)
            {
                _rotationDegrees = (_rotationDegrees + 270) % 360;
            }

            if (Keyboard.current.eKey.wasPressedThisFrame)
            {
                _rotationDegrees = (_rotationDegrees + 90) % 360;
            }
        }

        private void UpdateGhost(CellCoord hoverCell)
        {
            BuildingAsset asset = _assetsById[_armedContentId];
            (int width, int depth) = RotatedFootprint(asset, _rotationDegrees);
            double cellSize = _mapModule.CellSizeMeters;
            double centerX = (hoverCell.X + width / 2.0) * cellSize;
            double centerZ = (hoverCell.Z + depth / 2.0) * cellSize;

            bool valid = _constructionModule.CanPlaceSiteAt(_armedContentId, centerX, centerZ, _rotationDegrees);

            Vector3 modelBaseScale = asset.Model.transform.localScale;
            _ghost.transform.localScale = new Vector3(modelBaseScale.x * width, modelBaseScale.y, modelBaseScale.z * depth);
            _ghost.SetActive(true);

            var worldBase = new Vector3((float)centerX, 0f, (float)centerZ);
            worldBase.y = GroundPlacement.PivotHeightAboveBase(_ghost);
            _ghost.transform.position = _floatingOrigin.WorldToRender(worldBase);

            SetGhostColor(valid ? new Color(0.3f, 1f, 0.3f, 1f) : new Color(1f, 0.3f, 0.3f, 1f));

            _lastCenterX = centerX;
            _lastCenterZ = centerZ;
            _lastValid = valid;
        }

        private void TryPlaceAtLastHover()
        {
            if (!_lastValid)
            {
                return;
            }

            EntityId? placed = _constructionModule.TryPlaceSite(_armedContentId, _lastCenterX, _lastCenterZ, _rotationDegrees);
            if (!placed.HasValue)
            {
                _showToast?.Invoke("Can't place there.");
            }

            // R28: the tool stays armed (same building, same rotation) for another placement.
        }

        private static (int Width, int Depth) RotatedFootprint(BuildingAsset asset, int rotationDegrees)
        {
            int normalized = ((rotationDegrees % 360) + 360) % 360;
            bool swapped = normalized == 90 || normalized == 270;
            return swapped ? (asset.FootprintDepth, asset.FootprintWidth) : (asset.FootprintWidth, asset.FootprintDepth);
        }

        private void SetGhostColor(Color color)
        {
            if (_ghostMaterials == null)
            {
                return;
            }

            foreach (Material material in _ghostMaterials)
            {
                material.color = color;
            }
        }

        private bool TryGetGroundCell(Vector2 mousePosition, out CellCoord cell)
        {
            cell = default;

            Ray ray = _camera.ScreenPointToRay(mousePosition);
            var groundPlane = new Plane(Vector3.up, Vector3.zero);
            if (!groundPlane.Raycast(ray, out float distance))
            {
                return false;
            }

            Vector3 worldHit = _floatingOrigin.RenderToWorld(ray.GetPoint(distance));
            cell = _mapModule.WorldToCell(worldHit.x, worldHit.z);
            return true;
        }
    }
}
