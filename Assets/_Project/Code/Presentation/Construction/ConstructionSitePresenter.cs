using System.Collections.Generic;
using TheEmptying.Modules.Construction;
using TheEmptying.Modules.Fog;
using TheEmptying.Presentation.Content;
using TheEmptying.Presentation.World;
using UnityEngine;
using EntityId = TheEmptying.Core.Entities.EntityId;

namespace TheEmptying.Presentation.Construction
{
    /// <summary>
    /// R28: draws every building site with its building's own model,
    /// scaled to its footprint and to a placeholder height per stage (one
    /// third, two thirds, full, for a 3-stage building) - continuously
    /// refreshed, since (unlike a finished building) a site's height
    /// changes while the game runs. Diffs against the construction
    /// module's own site table every frame to add or remove instances; a
    /// site that finishes or is cancelled is simply gone from that table
    /// the next frame, so no event subscription is needed to stay in sync.
    /// R31: hidden on an Unexplored square; shown as a remembered snapshot
    /// (FogGhostTracker), not live progress, while its square is merely
    /// Explored, since "building sites appear as they were when last
    /// Visible".
    /// </summary>
    public sealed class ConstructionSitePresenter : MonoBehaviour
    {
        private readonly struct SiteSnapshot
        {
            public readonly string ContentId;
            public readonly double WorldX;
            public readonly double WorldZ;
            public readonly float FootprintWidth;
            public readonly float FootprintDepth;
            public readonly double HeightFraction;

            public SiteSnapshot(string contentId, double worldX, double worldZ, float footprintWidth, float footprintDepth, double heightFraction)
            {
                ContentId = contentId;
                WorldX = worldX;
                WorldZ = worldZ;
                FootprintWidth = footprintWidth;
                FootprintDepth = footprintDepth;
                HeightFraction = heightFraction;
            }
        }

        private static readonly Color ExploredTint = new Color(0.45f, 0.45f, 0.45f, 1f);

        private FloatingOrigin _floatingOrigin;
        private ConstructionModule _constructionModule;
        private FogModule _fogModule;
        private readonly Dictionary<string, BuildingAsset> _assetsById = new Dictionary<string, BuildingAsset>();
        private readonly Dictionary<EntityId, GameObject> _instances = new Dictionary<EntityId, GameObject>();
        private readonly Dictionary<GameObject, EntityId> _entityByInstance = new Dictionary<GameObject, EntityId>();
        private readonly List<(EntityId Key, SiteSnapshot Live)> _liveScratch = new List<(EntityId, SiteSnapshot)>();
        private FogGhostTracker<EntityId, SiteSnapshot> _ghostTracker;
        private Transform _root;

        public void Initialize(FloatingOrigin floatingOrigin, ConstructionModule constructionModule, FogModule fogModule)
        {
            _floatingOrigin = floatingOrigin;
            _constructionModule = constructionModule;
            _fogModule = fogModule;
            _ghostTracker = new FogGhostTracker<EntityId, SiteSnapshot>(s => (s.WorldX, s.WorldZ));

            _root = new GameObject("Construction Sites").transform;
            _floatingOrigin.Shifted += delta => _root.position -= delta;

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

        /// <summary>After a load, the construction module is a new instance - every current instance is destroyed; sites are rebuilt from scratch starting next Update.</summary>
        public void Rebind(ConstructionModule constructionModule, FogModule fogModule)
        {
            foreach (GameObject instance in _instances.Values)
            {
                Destroy(instance);
            }

            _instances.Clear();
            _entityByInstance.Clear();
            _constructionModule = constructionModule;
            _fogModule = fogModule;
            _ghostTracker.Clear();
        }

        /// <summary>Resolves a clicked GameObject back to the site it's currently drawing, if any.</summary>
        public bool TryGetSiteForInstance(GameObject instance, out EntityId id) => _entityByInstance.TryGetValue(instance, out id);

        private void Update()
        {
            if (_constructionModule == null)
            {
                return;
            }

            _liveScratch.Clear();
            foreach (KeyValuePair<EntityId, ConstructionSiteState> row in _constructionModule.Sites)
            {
                ConstructionSiteState site = row.Value;
                double heightFraction = _constructionModule.GetStageDisplayHeightFraction(row.Key);
                _liveScratch.Add((row.Key, new SiteSnapshot(site.ContentId, site.WorldX, site.WorldZ, site.FootprintWidth, site.FootprintDepth, heightFraction)));
            }

            IReadOnlyList<(EntityId Key, SiteSnapshot Shown, FogVisibility State)> toShow = _fogModule != null
                ? _ghostTracker.Reconcile(_fogModule, _liveScratch)
                : AllAsVisible();

            var seen = new HashSet<EntityId>();
            foreach ((EntityId key, SiteSnapshot shown, FogVisibility state) in toShow)
            {
                seen.Add(key);
                RefreshOrCreateInstance(key, shown, state);
            }

            var toRemove = new List<EntityId>();
            foreach (EntityId existingId in _instances.Keys)
            {
                if (!seen.Contains(existingId))
                {
                    toRemove.Add(existingId);
                }
            }

            foreach (EntityId removedId in toRemove)
            {
                GameObject instance = _instances[removedId];
                _entityByInstance.Remove(instance);
                _instances.Remove(removedId);
                Destroy(instance);
            }
        }

        private List<(EntityId Key, SiteSnapshot Shown, FogVisibility State)> AllAsVisible()
        {
            var results = new List<(EntityId, SiteSnapshot, FogVisibility)>(_liveScratch.Count);
            foreach ((EntityId key, SiteSnapshot live) in _liveScratch)
            {
                results.Add((key, live, FogVisibility.Visible));
            }

            return results;
        }

        private void RefreshOrCreateInstance(EntityId id, SiteSnapshot site, FogVisibility state)
        {
            if (!_assetsById.TryGetValue(site.ContentId, out BuildingAsset asset) || asset.Model == null)
            {
                return;
            }

            if (!_instances.TryGetValue(id, out GameObject instance))
            {
                var worldPosition = new Vector3((float)site.WorldX, 0f, (float)site.WorldZ);
                instance = Object.Instantiate(asset.Model, _floatingOrigin.WorldToRender(worldPosition), Quaternion.identity, _root);
                _instances[id] = instance;
                _entityByInstance[instance] = id;
            }

            Vector3 modelBaseScale = asset.Model.transform.localScale;
            instance.transform.localScale = new Vector3(
                modelBaseScale.x * site.FootprintWidth,
                modelBaseScale.y * (float)site.HeightFraction,
                modelBaseScale.z * site.FootprintDepth);

            // R20a: the model's own pivot may not be at its base - lift it so its bottom, not its pivot, rests on the ground.
            var worldBase = new Vector3((float)site.WorldX, 0f, (float)site.WorldZ);
            worldBase.y = GroundPlacement.PivotHeightAboveBase(instance);
            instance.transform.position = _floatingOrigin.WorldToRender(worldBase);

            var renderer = instance.GetComponentInChildren<MeshRenderer>();
            if (renderer != null)
            {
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
        }
    }
}
