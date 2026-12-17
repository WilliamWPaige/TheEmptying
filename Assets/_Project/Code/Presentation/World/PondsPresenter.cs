using System.Collections.Generic;
using TheEmptying.Core.Content;
using TheEmptying.Modules.Fog;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.Ponds;
using TheEmptying.Presentation.Content;
using UnityEngine;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.World
{
    /// <summary>
    /// R17: draws every pond the player has come near as a flat disc,
    /// scaled to its own random radius and tinted for dry/wet, through
    /// the floating origin. Unlike TemporaryChunkDecorations' trees and
    /// stones, a pond is a real mutable entity (its drink count changes),
    /// so this mirrors it in part (triggers chunk generation as the
    /// camera approaches, so a pond far away stays ungenerated) but
    /// syncs straight from PondsModule.Ponds every frame instead of
    /// pooling per chunk - the entity list is already exactly the set
    /// of ponds worth drawing. R31: hidden on an Unexplored square;
    /// shown as a remembered snapshot (FogGhostTracker), not the live
    /// data, while its square is merely Explored - since a pond's fill
    /// level can change (PondRefillSystem runs regardless of anyone
    /// watching) while nobody's there to see it.
    /// </summary>
    public sealed class PondsPresenter : MonoBehaviour
    {
        private const string PondContentId = "resource.pond";

        private readonly struct PondSnapshot
        {
            public readonly double CenterX;
            public readonly double CenterZ;
            public readonly double RadiusMeters;
            public readonly bool IsDry;

            public PondSnapshot(double centerX, double centerZ, double radiusMeters, bool isDry)
            {
                CenterX = centerX;
                CenterZ = centerZ;
                RadiusMeters = radiusMeters;
                IsDry = isDry;
            }
        }

        private PondsModule _pondsModule;
        private MapModule _mapModule;
        private FogModule _fogModule;
        private SettingsRegistry _settings;
        private FloatingOrigin _floatingOrigin;
        private StrategyCameraController _cameraController;

        private GameObject _modelPrefab;
        private Material _wetMaterial;
        private Material _dryMaterial;
        private Transform _root;

        private readonly Dictionary<EntityId, GameObject> _instances = new Dictionary<EntityId, GameObject>();
        private readonly Dictionary<GameObject, EntityId> _entityByInstance = new Dictionary<GameObject, EntityId>();
        private readonly HashSet<EntityId> _seenThisSync = new HashSet<EntityId>();
        private readonly List<EntityId> _toRemove = new List<EntityId>();
        private readonly List<(EntityId Key, PondSnapshot Live)> _liveScratch = new List<(EntityId, PondSnapshot)>();
        private FogGhostTracker<EntityId, PondSnapshot> _ghostTracker;

        public void Initialize(PondsModule pondsModule, MapModule mapModule, FogModule fogModule, SettingsRegistry settings, FloatingOrigin floatingOrigin, StrategyCameraController cameraController)
        {
            _pondsModule = pondsModule;
            _mapModule = mapModule;
            _fogModule = fogModule;
            _settings = settings;
            _floatingOrigin = floatingOrigin;
            _cameraController = cameraController;
            _ghostTracker = new FogGhostTracker<EntityId, PondSnapshot>(s => (s.CenterX, s.CenterZ));

            _root = new GameObject("Ponds").transform;
            _floatingOrigin.Shifted += delta => _root.position -= delta;

            var catalog = Resources.Load<ContentCatalog>("ContentCatalog");
            ResourceAsset asset = FindAsset(catalog?.ResourceNodes, PondContentId);
            _modelPrefab = asset?.Model;

            _wetMaterial = BuildMaterial(new Color(0.18f, 0.42f, 0.72f, 1f));
            _dryMaterial = BuildMaterial(new Color(0.55f, 0.5f, 0.35f, 1f));
        }

        /// <summary>After a load, the simulation (and its PondsModule/MapModule/FogModule) is a new instance; every drawn pond is destroyed and rebuilt from the new one.</summary>
        public void Rebind(PondsModule pondsModule, MapModule mapModule, FogModule fogModule, SettingsRegistry settings)
        {
            _pondsModule = pondsModule;
            _mapModule = mapModule;
            _fogModule = fogModule;
            _settings = settings;
            _ghostTracker.Clear();

            foreach (GameObject instance in _instances.Values)
            {
                Destroy(instance);
            }

            _instances.Clear();
            _entityByInstance.Clear();
        }

        /// <summary>Resolves a clicked GameObject back to the pond it's currently drawing, if any.</summary>
        public bool TryGetPondForInstance(GameObject instance, out EntityId id) => _entityByInstance.TryGetValue(instance, out id);

        private void Update()
        {
            if (_pondsModule == null || _mapModule == null || _cameraController == null || _modelPrefab == null)
            {
                return;
            }

            QueryChunksNearCamera();
            Sync();
        }

        private void QueryChunksNearCamera()
        {
            Vector3 cameraWorld = _cameraController.FocusPoint;
            ChunkCoord cameraChunk = _mapModule.WorldToChunk(cameraWorld.x, cameraWorld.z);
            int viewDistance = (int)_settings.Get(WorldMapView.ViewDistanceChunksSettingId);

            for (int dz = -viewDistance; dz <= viewDistance; dz++)
            {
                int chunkZ = cameraChunk.Z + dz;
                if (chunkZ < 0 || chunkZ >= _mapModule.ChunkCountZ)
                {
                    continue;
                }

                for (int dx = -viewDistance; dx <= viewDistance; dx++)
                {
                    int chunkX = cameraChunk.X + dx;
                    if (chunkX < 0 || chunkX >= _mapModule.ChunkCountX)
                    {
                        continue;
                    }

                    _pondsModule.GetOrCreatePondsForChunk(new ChunkCoord(chunkX, chunkZ));
                }
            }
        }

        private void Sync()
        {
            _liveScratch.Clear();
            foreach (KeyValuePair<EntityId, PondState> row in _pondsModule.Ponds)
            {
                _liveScratch.Add((row.Key, new PondSnapshot(row.Value.CenterX, row.Value.CenterZ, row.Value.RadiusMeters, row.Value.IsDry)));
            }

            IReadOnlyList<(EntityId Key, PondSnapshot Shown, FogVisibility State)> toShow = _fogModule != null
                ? _ghostTracker.Reconcile(_fogModule, _liveScratch)
                : AllAsVisible();

            _seenThisSync.Clear();
            foreach ((EntityId key, PondSnapshot shown, FogVisibility state) in toShow)
            {
                _seenThisSync.Add(key);

                if (!_instances.TryGetValue(key, out GameObject instance))
                {
                    instance = Instantiate(_modelPrefab, _root);
                    _instances[key] = instance;
                    _entityByInstance[instance] = key;
                }

                float diameter = (float)(shown.RadiusMeters * 2.0);
                Vector3 scale = instance.transform.localScale;
                instance.transform.localScale = new Vector3(diameter, scale.y, diameter);

                var worldPosition = new Vector3((float)shown.CenterX, 0f, (float)shown.CenterZ);
                instance.transform.position = _floatingOrigin.WorldToRender(worldPosition);

                var renderer = instance.GetComponent<MeshRenderer>();
                if (renderer != null)
                {
                    Material baseMaterial = shown.IsDry ? _dryMaterial : _wetMaterial;
                    renderer.sharedMaterial = baseMaterial;
                    renderer.SetPropertyBlock(null);

                    if (state == FogVisibility.Explored)
                    {
                        var block = new MaterialPropertyBlock();
                        block.SetColor("_BaseColor", baseMaterial.color * 0.45f);
                        block.SetColor("_Color", baseMaterial.color * 0.45f);
                        renderer.SetPropertyBlock(block);
                    }
                }
            }

            if (_instances.Count == _seenThisSync.Count)
            {
                return;
            }

            _toRemove.Clear();
            foreach (EntityId id in _instances.Keys)
            {
                if (!_seenThisSync.Contains(id))
                {
                    _toRemove.Add(id);
                }
            }

            foreach (EntityId id in _toRemove)
            {
                GameObject instance = _instances[id];
                _entityByInstance.Remove(instance);
                _instances.Remove(id);
                Destroy(instance);
            }
        }

        private List<(EntityId Key, PondSnapshot Shown, FogVisibility State)> AllAsVisible()
        {
            var results = new List<(EntityId, PondSnapshot, FogVisibility)>(_liveScratch.Count);
            foreach ((EntityId key, PondSnapshot live) in _liveScratch)
            {
                results.Add((key, live, FogVisibility.Visible));
            }

            return results;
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

        private static Material BuildMaterial(Color color)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            return new Material(shader) { name = "PondMaterial", color = color };
        }
    }
}
