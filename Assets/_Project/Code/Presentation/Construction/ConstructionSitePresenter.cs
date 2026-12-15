using System.Collections.Generic;
using TheEmptying.Modules.Construction;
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
    /// </summary>
    public sealed class ConstructionSitePresenter : MonoBehaviour
    {
        private FloatingOrigin _floatingOrigin;
        private ConstructionModule _constructionModule;
        private readonly Dictionary<string, BuildingAsset> _assetsById = new Dictionary<string, BuildingAsset>();
        private readonly Dictionary<EntityId, GameObject> _instances = new Dictionary<EntityId, GameObject>();
        private readonly Dictionary<GameObject, EntityId> _entityByInstance = new Dictionary<GameObject, EntityId>();
        private Transform _root;

        public void Initialize(FloatingOrigin floatingOrigin, ConstructionModule constructionModule)
        {
            _floatingOrigin = floatingOrigin;
            _constructionModule = constructionModule;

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
        public void Rebind(ConstructionModule constructionModule)
        {
            foreach (GameObject instance in _instances.Values)
            {
                Destroy(instance);
            }

            _instances.Clear();
            _entityByInstance.Clear();
            _constructionModule = constructionModule;
        }

        /// <summary>Resolves a clicked GameObject back to the site it's currently drawing, if any.</summary>
        public bool TryGetSiteForInstance(GameObject instance, out EntityId id) => _entityByInstance.TryGetValue(instance, out id);

        private void Update()
        {
            if (_constructionModule == null)
            {
                return;
            }

            var seen = new HashSet<EntityId>();
            foreach (KeyValuePair<EntityId, ConstructionSiteState> row in _constructionModule.Sites)
            {
                seen.Add(row.Key);
                RefreshOrCreateInstance(row.Key, row.Value);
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

        private void RefreshOrCreateInstance(EntityId id, ConstructionSiteState site)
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

            double heightFraction = _constructionModule.GetStageDisplayHeightFraction(id);
            Vector3 modelBaseScale = asset.Model.transform.localScale;
            instance.transform.localScale = new Vector3(
                modelBaseScale.x * site.FootprintWidth,
                modelBaseScale.y * (float)heightFraction,
                modelBaseScale.z * site.FootprintDepth);

            // R20a: the model's own pivot may not be at its base - lift it so its bottom, not its pivot, rests on the ground.
            var worldBase = new Vector3((float)site.WorldX, 0f, (float)site.WorldZ);
            worldBase.y = GroundPlacement.PivotHeightAboveBase(instance);
            instance.transform.position = _floatingOrigin.WorldToRender(worldBase);
        }
    }
}
