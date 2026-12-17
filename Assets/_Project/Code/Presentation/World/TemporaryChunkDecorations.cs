using System.Collections.Generic;
using TheEmptying.Modules.Fog;
using TheEmptying.Modules.Map;
using TheEmptying.Presentation.Content;
using UnityEngine;

namespace TheEmptying.Presentation.World
{
    /// <summary>
    /// TEMPORARY (R6b/R7): draws each chunk's randomly-placed trees,
    /// stones and grub mounds while that chunk is loaded, sized to their
    /// footprint, through the floating origin like everything else. A
    /// stand-in until the real map design exists - delete this whole
    /// class then. R31: never draws one standing on an Unexplored
    /// square, dims one on an Explored (not currently seen) square, and
    /// keeps showing one that's been harvested out of sight until its
    /// square is looked at again.
    /// </summary>
    public sealed class TemporaryChunkDecorations
    {
        private const string TreeContentId = "resource.tree";
        private const string StoneContentId = "resource.stone";

        /// <summary>
        /// Grub mounds are the basic food source and never run out - that
        /// rule isn't built yet (gathering adds it later); this is just
        /// where they're placed on the ground.
        /// </summary>
        private const string GrubMoundContentId = "resource.grub_mound";

        private static readonly Color ExploredTint = new Color(0.45f, 0.45f, 0.45f, 1f);

        private MapModule _mapModule;
        private FogModule _fogModule;
        private readonly FloatingOrigin _floatingOrigin;
        private readonly Transform _root;
        private readonly Dictionary<PlacementKind, ResourceAsset> _assetsByKind = new Dictionary<PlacementKind, ResourceAsset>();
        private readonly Dictionary<PlacementKind, Stack<GameObject>> _poolsByKind = new Dictionary<PlacementKind, Stack<GameObject>>();

        private readonly Dictionary<ChunkCoord, Dictionary<ChunkPlacement, GameObject>> _activeByChunk =
            new Dictionary<ChunkCoord, Dictionary<ChunkPlacement, GameObject>>();

        private readonly Dictionary<GameObject, ChunkPlacement> _placementByInstance = new Dictionary<GameObject, ChunkPlacement>();

        /// <summary>R20a: each kind's ground offset only needs computing once - every placement of the same kind shares the same model and the same (always 1) Y scale, so its bottom sits the same distance below its pivot regardless of footprint.</summary>
        private readonly Dictionary<PlacementKind, float> _groundOffsetByKind = new Dictionary<PlacementKind, float>();

        private readonly HashSet<ChunkPlacement> _liveScratch = new HashSet<ChunkPlacement>();
        private readonly List<ChunkPlacement> _toForget = new List<ChunkPlacement>();

        public TemporaryChunkDecorations(MapModule mapModule, FogModule fogModule, FloatingOrigin floatingOrigin)
        {
            _mapModule = mapModule;
            _fogModule = fogModule;
            _floatingOrigin = floatingOrigin;

            _root = new GameObject("Chunk Decorations (TEMPORARY, R6b/R7)").transform;
            _floatingOrigin.Shifted += delta => _root.position -= delta;

            var catalog = Resources.Load<ContentCatalog>("ContentCatalog");
            _assetsByKind[PlacementKind.Tree] = FindAsset(catalog?.ResourceNodes, TreeContentId);
            _assetsByKind[PlacementKind.Stone] = FindAsset(catalog?.ResourceNodes, StoneContentId);
            _assetsByKind[PlacementKind.GrubMound] = FindAsset(catalog?.ResourceNodes, GrubMoundContentId);

            foreach (PlacementKind kind in (PlacementKind[])System.Enum.GetValues(typeof(PlacementKind)))
            {
                _poolsByKind[kind] = new Stack<GameObject>();
            }
        }

        private static ResourceAsset FindAsset(IReadOnlyList<ResourceAsset> assets, string id)
        {
            if (assets == null)
            {
                return null;
            }

            foreach (ResourceAsset asset in assets)
            {
                if (asset != null && asset.Id == id)
                {
                    return asset;
                }
            }

            return null;
        }

        /// <summary>After a load, the simulation (and its MapModule/FogModule) is a new instance; every decoration goes back to its pool.</summary>
        public void Rebind(MapModule mapModule, FogModule fogModule)
        {
            _mapModule = mapModule;
            _fogModule = fogModule;

            foreach (ChunkCoord coord in new List<ChunkCoord>(_activeByChunk.Keys))
            {
                HideChunk(coord);
            }
        }

        public void ShowChunk(ChunkCoord coord)
        {
            if (_activeByChunk.ContainsKey(coord))
            {
                return;
            }

            ChunkData chunk = _mapModule.GetOrCreateChunk(coord);
            double cellSize = _mapModule.CellSizeMeters;
            var instances = new Dictionary<ChunkPlacement, GameObject>(chunk.Placements.Count);

            foreach (ChunkPlacement placement in chunk.Placements)
            {
                if (!HasValidAsset(placement.Kind))
                {
                    continue;
                }

                FogVisibility state = StateOf(placement, cellSize);
                if (state == FogVisibility.Unexplored)
                {
                    continue;
                }

                GameObject instance = SpawnAndPlace(placement, cellSize);
                ApplyTint(instance, state);
                instances[placement] = instance;
                _placementByInstance[instance] = placement;
            }

            _activeByChunk[coord] = instances;
        }

        public void HideChunk(ChunkCoord coord)
        {
            if (!_activeByChunk.TryGetValue(coord, out Dictionary<ChunkPlacement, GameObject> instances))
            {
                return;
            }

            foreach (KeyValuePair<ChunkPlacement, GameObject> entry in instances)
            {
                entry.Value.SetActive(false);
                _poolsByKind[entry.Key.Kind].Push(entry.Value);
                _placementByInstance.Remove(entry.Value);
            }

            _activeByChunk.Remove(coord);
        }

        /// <summary>R31: called whenever fog changes - for every shown chunk, drops anything just confirmed gone (looked at again and not there), keeps showing anything harvested out of sight, retints everything for its current fog state, and shows anything newly in sight that wasn't drawn yet.</summary>
        public void RefreshFog()
        {
            if (_fogModule == null)
            {
                return;
            }

            double cellSize = _mapModule.CellSizeMeters;
            foreach (KeyValuePair<ChunkCoord, Dictionary<ChunkPlacement, GameObject>> entry in new List<KeyValuePair<ChunkCoord, Dictionary<ChunkPlacement, GameObject>>>(_activeByChunk))
            {
                RefreshChunk(entry.Key, entry.Value, cellSize);
            }
        }

        private void RefreshChunk(ChunkCoord coord, Dictionary<ChunkPlacement, GameObject> instances, double cellSize)
        {
            ChunkData chunk = _mapModule.GetOrCreateChunk(coord);
            _liveScratch.Clear();
            foreach (ChunkPlacement placement in chunk.Placements)
            {
                _liveScratch.Add(placement);
            }

            _toForget.Clear();
            foreach (KeyValuePair<ChunkPlacement, GameObject> shown in instances)
            {
                FogVisibility state = StateOf(shown.Key, cellSize);

                if (!_liveScratch.Contains(shown.Key))
                {
                    if (state == FogVisibility.Visible)
                    {
                        // Looking right at its spot now and it's genuinely gone (harvested) - stop remembering it.
                        shown.Value.SetActive(false);
                        _poolsByKind[shown.Key.Kind].Push(shown.Value);
                        _placementByInstance.Remove(shown.Value);
                        _toForget.Add(shown.Key);
                    }
                    else
                    {
                        // Still gone from the live chunk, but only Explored (not currently seen) - keep showing the remembered ghost.
                        ApplyTint(shown.Value, FogVisibility.Explored);
                    }

                    continue;
                }

                if (state == FogVisibility.Unexplored)
                {
                    continue;
                }

                ApplyTint(shown.Value, state);
            }

            foreach (ChunkPlacement forgotten in _toForget)
            {
                instances.Remove(forgotten);
            }

            foreach (ChunkPlacement placement in chunk.Placements)
            {
                if (instances.ContainsKey(placement) || !HasValidAsset(placement.Kind))
                {
                    continue;
                }

                FogVisibility state = StateOf(placement, cellSize);
                if (state == FogVisibility.Unexplored)
                {
                    // Not placed yet in this presenter's view (or just never shown before - either way, not seen, so it stays hidden per "a new one doesn't appear until seen").
                    continue;
                }

                GameObject instance = SpawnAndPlace(placement, cellSize);
                ApplyTint(instance, state);
                instances[placement] = instance;
                _placementByInstance[instance] = placement;
            }
        }

        private bool HasValidAsset(PlacementKind kind) => _assetsByKind.TryGetValue(kind, out ResourceAsset asset) && asset != null && asset.Model != null;

        private FogVisibility StateOf(ChunkPlacement placement, double cellSize)
        {
            if (_fogModule == null)
            {
                return FogVisibility.Visible;
            }

            return _fogModule.StateAt(placement.Cell.X * cellSize, placement.Cell.Z * cellSize);
        }

        private GameObject SpawnAndPlace(ChunkPlacement placement, double cellSize)
        {
            ResourceAsset asset = _assetsByKind[placement.Kind];
            GameObject instance = Spawn(placement.Kind, asset);
            instance.transform.localScale = Vector3.Scale(instance.transform.localScale, new Vector3(asset.FootprintWidth, 1f, asset.FootprintDepth));

            float groundOffset = GroundOffsetFor(placement.Kind, instance);
            var worldPosition = new Vector3((float)(placement.Cell.X * cellSize), groundOffset, (float)(placement.Cell.Z * cellSize));
            instance.transform.position = _floatingOrigin.WorldToRender(worldPosition);
            instance.SetActive(true);
            return instance;
        }

        private static void ApplyTint(GameObject instance, FogVisibility state)
        {
            var renderer = instance.GetComponentInChildren<MeshRenderer>();
            if (renderer == null)
            {
                return;
            }

            if (state == FogVisibility.Explored)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", ExploredTint);
                block.SetColor("_Color", ExploredTint);
                renderer.SetPropertyBlock(block);
            }
            else
            {
                renderer.SetPropertyBlock(null);
            }
        }

        /// <summary>The asset (display name, model, footprint) a given placement kind draws - for the info window to show a clicked resource.</summary>
        public ResourceAsset GetAsset(PlacementKind kind) => _assetsByKind.TryGetValue(kind, out ResourceAsset asset) ? asset : null;

        /// <summary>Every placement currently drawn (any shown chunk) - for the "Check ponds" cheat, to compare against the map data.</summary>
        public IReadOnlyCollection<ChunkPlacement> ActivePlacements => _placementByInstance.Values;

        /// <summary>R18: hides or shows every currently-drawn decoration at once (the zoning view hides trees, stones and grub mounds) without touching which chunks are tracked as shown.</summary>
        public void SetVisible(bool visible) => _root.gameObject.SetActive(visible);

        /// <summary>Resolves a clicked GameObject back to the placement it's currently drawing, if any.</summary>
        public bool TryGetPlacement(GameObject instance, out ChunkPlacement placement) => _placementByInstance.TryGetValue(instance, out placement);

        private float GroundOffsetFor(PlacementKind kind, GameObject instance)
        {
            if (!_groundOffsetByKind.TryGetValue(kind, out float offset))
            {
                offset = GroundPlacement.PivotHeightAboveBase(instance);
                _groundOffsetByKind[kind] = offset;
            }

            return offset;
        }

        private GameObject Spawn(PlacementKind kind, ResourceAsset asset)
        {
            Stack<GameObject> pool = _poolsByKind[kind];
            if (pool.Count > 0)
            {
                GameObject reused = pool.Pop();
                reused.transform.localScale = Vector3.one;
                return reused;
            }

            return Object.Instantiate(asset.Model, _root);
        }
    }
}
