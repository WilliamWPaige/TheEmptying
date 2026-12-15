using System;
using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Core.Entities;
using TheEmptying.Core.Events;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.People;
using TheEmptying.Modules.Resources;
using TheEmptying.Modules.Zones;

namespace TheEmptying.Modules.Construction
{
    /// <summary>
    /// R28: building sites - placing them, locking and delivering their
    /// materials, Builders working them stage by stage, and Cancel.
    /// Depends on Map (world/cell conversions), Buildings (a finished
    /// site becomes a real building via PlaceBuilding), Zones (material
    /// locking, and the same overlap check zone painting uses), LooseItems
    /// (Cancel drops materials already at the site) and Resources (a
    /// building is buildable once its materials are found). PeopleModule
    /// knows nothing about this module by name - it only exposes a few
    /// delegate properties (BuilderWorkSiteProvider and friends) that
    /// ModuleCatalog wires up to this module's methods after constructing
    /// both, so the dependency only ever runs one way; the Builder job
    /// (in Jobs) gets the same treatment, the other way around (its
    /// BuilderJobHolderPredicate is wired to Jobs' IsBuilderJobHolder).
    /// </summary>
    public sealed class ConstructionModule : IModule, ISaveableModule
    {
        public const string ModuleId = "module.construction";

        public const string MaxBuildersPerSiteSettingId = "setting.construction.max_builders_per_site";
        public const string WorkChunkMinutesSettingId = "setting.construction.work_chunk_minutes";
        public const string CancelReturnFractionSettingId = "setting.construction.cancel_return_fraction";
        public const string CancelTakedownWorkFractionSettingId = "setting.construction.cancel_takedown_work_fraction";

        /// <summary>Posted by Zones: an item was put in a stockpile - newly arrived stock locks to whichever site still needs it, oldest first.</summary>
        private const string ItemStoredEventId = "event.zones.item_stored";

        /// <summary>Posted here: a site was placed - feeds the discovery system.</summary>
        private const string SitePlacedEventId = "event.construction.site_placed";

        private readonly MapModule _mapModule;
        private readonly BuildingsModule _buildingsModule;
        private readonly ZonesModule _zonesModule;
        private readonly LooseItemsModule _looseItemsModule;
        private readonly ResourcesModule _resourcesModule;

        private ModuleContext _context;
        private EntityRegistry _entities;
        private EntityTable<ConstructionSiteState> _sites;

        private readonly Dictionary<EntityId, EntityId> _builderAssignment = new Dictionary<EntityId, EntityId>();

        public string Id => ModuleId;
        public int Version => 1;
        public int SectionVersion => 1;
        public IReadOnlyList<string> Dependencies { get; } = new[] { PeopleModule.ModuleId, BuildingsModule.ModuleId, ZonesModule.ModuleId, LooseItemsModule.ModuleId, ResourcesModule.ModuleId, MapModule.ModuleId };

        /// <summary>Fired once a site is removed from the table - whether it just became a real building (becameBuilding true) or was cancelled away. Presentation hooks this to stop drawing the site (and, if it became a building, to refresh the building view).</summary>
        public event Action<EntityId, bool> SiteRemoved;

        public ConstructionModule(MapModule mapModule, BuildingsModule buildingsModule, ZonesModule zonesModule, LooseItemsModule looseItemsModule, ResourcesModule resourcesModule)
        {
            _mapModule = mapModule;
            _buildingsModule = buildingsModule;
            _zonesModule = zonesModule;
            _looseItemsModule = looseItemsModule;
            _resourcesModule = resourcesModule;
        }

        public void Initialize(ModuleContext context)
        {
            _context = context;
            _entities = context.Entities;
            _sites = new EntityTable<ConstructionSiteState>(_entities);

            context.Subscribe(ItemStoredEventId, posted =>
            {
                if (posted.Data != null && posted.Data.TryGetString("contentId", out string itemId))
                {
                    HandleItemStored(itemId);
                }
            });
        }

        public void Shutdown()
        {
        }

        /// <summary>Every current site's Id and state, in ascending entity index order.</summary>
        public IEnumerable<KeyValuePair<EntityId, ConstructionSiteState>> Sites => _sites.Rows();

        public bool TryGetSite(EntityId id, out ConstructionSiteState site) => _sites.TryGet(id, out site);

        // ----- the build menu -----

        /// <summary>Every building that can ever appear in the build menu, ordinal Id order - some of these may still be locked (their materials not all found yet).</summary>
        public IEnumerable<BuildingContent> MenuBuildings()
        {
            return _context.Content.ListByType(BuiltInContentTypes.BuildingTypeName)
                .Select(e => e.Definition).OfType<BuildingContent>()
                .Where(c => c.BuildableFromMenu)
                .OrderBy(c => c.Id, StringComparer.Ordinal);
        }

        /// <summary>True once every material this building needs has been found at least once.</summary>
        public bool IsUnlocked(BuildingContent content)
        {
            return content.Materials.All(m => _resourcesModule.IsFound(m.Item.Id));
        }

        public bool HasAnyBuildableBuilding() => MenuBuildings().Any(IsUnlocked);

        /// <summary>How much of this item is currently in stock across every stockpile and not already locked to some site - the build menu's "in stock" figure.</summary>
        public int GetAvailableStock(string itemId) => _zonesModule.Stockpiles.Sum(z => _zonesModule.GetAvailableAmount(z.Key, itemId));

        /// <summary>Every material Id this building needs that hasn't been found yet - the build menu's "missing to unlock" list for a locked building.</summary>
        public IEnumerable<string> NotYetFoundMaterialIds(BuildingContent content)
        {
            return content.Materials.Select(m => m.Item.Id).Where(itemId => !_resourcesModule.IsFound(itemId));
        }

        // ----- placement -----

        /// <summary>The footprint (width, depth) this building would have at this rotation (0/90/180/270 - 90 and 270 swap width and depth) - for the placement ghost, before anything is placed.</summary>
        public (int Width, int Depth) GetRotatedFootprint(BuildingContent content, int rotationDegrees)
        {
            bool swapped = NormalizeRotation(rotationDegrees) == 90 || NormalizeRotation(rotationDegrees) == 270;
            return swapped ? (content.FootprintDepth, content.FootprintWidth) : (content.FootprintWidth, content.FootprintDepth);
        }

        /// <summary>True if this building could be placed centered on this world position at this rotation right now - the ghost's green/red check. Never changes anything.</summary>
        public bool CanPlaceSiteAt(string contentId, double worldX, double worldZ, int rotationDegrees)
        {
            if (!TryGetBuildingContent(contentId, out BuildingContent content) || !IsUnlocked(content))
            {
                return false;
            }

            (int width, int depth) = GetRotatedFootprint(content, rotationDegrees);
            CellCoord minCell = MinCellFor(worldX, worldZ, width, depth);
            return CanPlaceAt(minCell, width, depth);
        }

        /// <summary>
        /// Places a new site, locks any already-unlocked stock of its
        /// materials to it (up to what it needs), and posts the site-placed
        /// event. Null (nothing placed) under the same conditions
        /// CanPlaceSiteAt checks.
        /// </summary>
        public EntityId? TryPlaceSite(string contentId, double worldX, double worldZ, int rotationDegrees)
        {
            if (!TryGetBuildingContent(contentId, out BuildingContent content) || !IsUnlocked(content))
            {
                return null;
            }

            (int width, int depth) = GetRotatedFootprint(content, rotationDegrees);
            CellCoord minCell = MinCellFor(worldX, worldZ, width, depth);
            if (!CanPlaceAt(minCell, width, depth))
            {
                return null;
            }

            var site = new ConstructionSiteState(contentId, worldX, worldZ, width, depth, minCell);
            EntityId id = _entities.Create(EntityKind.Site);
            _sites.Add(id, site);

            TryLockMaterialsForSite(site, content);

            _context.Events.Post(SitePlacedEventId, _context.CurrentTick, new EventData().SetString("contentId", contentId));

            return id;
        }

        private CellCoord MinCellFor(double worldX, double worldZ, int width, int depth)
        {
            CellCoord center = _mapModule.WorldToCell(worldX, worldZ);
            return new CellCoord(center.X - width / 2, center.Z - depth / 2);
        }

        private static int NormalizeRotation(int rotationDegrees)
        {
            int normalized = rotationDegrees % 360;
            return normalized < 0 ? normalized + 360 : normalized;
        }

        /// <summary>R28: invalid on any cell holding a tree, stone, grub mound or other map resource, pond water, a building (or its door), a zone, or an existing site - nothing is ever cleared to make room.</summary>
        private bool CanPlaceAt(CellCoord minCell, int width, int depth)
        {
            for (int x = minCell.X; x < minCell.X + width; x++)
            {
                for (int z = minCell.Z; z < minCell.Z + depth; z++)
                {
                    var cell = new CellCoord(x, z);
                    if (!_mapModule.IsCellFree(cell) || !_zonesModule.CanPaintCell(cell) || IsCellCoveredBySite(cell))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool IsCellCoveredBySite(CellCoord cell)
        {
            foreach (KeyValuePair<EntityId, ConstructionSiteState> row in _sites.Rows())
            {
                if (row.Value.CoversCell(cell))
                {
                    return true;
                }
            }

            return false;
        }

        // ----- material locking and delivery -----

        private void TryLockMaterialsForSite(ConstructionSiteState site, BuildingContent content)
        {
            foreach (BuildingMaterialRequirement material in content.Materials)
            {
                LockMoreForSiteItem(site, material.Item.Id, material.Amount);
            }
        }

        private void LockMoreForSiteItem(ConstructionSiteState site, string itemId, int totalAmountNeeded)
        {
            int stillToReserve = totalAmountNeeded - site.DeliveredOf(itemId) - site.LockedOf(itemId);
            if (stillToReserve <= 0)
            {
                return;
            }

            foreach (EntityId zoneId in _zonesModule.GetZonesWithAvailableAmount(itemId).ToList())
            {
                if (stillToReserve <= 0)
                {
                    break;
                }

                int locked = _zonesModule.LockAmount(zoneId, itemId, stillToReserve);
                if (locked > 0)
                {
                    site.LockedAmounts[itemId] = site.LockedOf(itemId) + locked;
                    stillToReserve -= locked;
                }
            }
        }

        /// <summary>R28: newly stored stock of this item locks to whichever site still needs it, oldest site first (ascending entity index - placement order).</summary>
        private void HandleItemStored(string itemId)
        {
            foreach (KeyValuePair<EntityId, ConstructionSiteState> row in _sites.Rows())
            {
                if (!TryGetBuildingContent(row.Value.ContentId, out BuildingContent content))
                {
                    continue;
                }

                BuildingMaterialRequirement material = content.Materials.FirstOrDefault(m => m.Item.Id == itemId);
                if (material != null)
                {
                    LockMoreForSiteItem(row.Value, itemId, material.Amount);
                }
            }
        }

        /// <summary>Set on PeopleModule.ConstructionDeliveryNeedsProvider - every (site, item) this module currently has a lock waiting to be hauled over, oldest site first.</summary>
        public IReadOnlyList<ConstructionDeliveryNeed> GetDeliveryNeeds()
        {
            var needs = new List<ConstructionDeliveryNeed>();

            foreach (KeyValuePair<EntityId, ConstructionSiteState> row in _sites.Rows())
            {
                foreach (KeyValuePair<string, int> locked in row.Value.LockedAmounts)
                {
                    if (locked.Value > 0)
                    {
                        needs.Add(new ConstructionDeliveryNeed(row.Key, locked.Key));
                    }
                }
            }

            return needs;
        }

        /// <summary>Set on PeopleModule.ConstructionMaterialDeliveredHandler - a Hauler just dropped this much of this item at the site.</summary>
        public void OnMaterialDelivered(EntityId siteId, string itemId, int amount)
        {
            if (amount <= 0 || !_sites.TryGet(siteId, out ConstructionSiteState site))
            {
                return;
            }

            int fromLocked = Math.Min(site.LockedOf(itemId), amount);
            site.LockedAmounts[itemId] = site.LockedOf(itemId) - fromLocked;
            site.DeliveredAmounts[itemId] = site.DeliveredOf(itemId) + amount;
        }

        // ----- builders and work -----

        /// <summary>Set on PeopleModule.BuilderWorkSiteProvider - finds (or keeps) a site for this Builder, up to MaxBuildersPerSiteSettingId per site; null if nothing currently needs one.</summary>
        public EntityId? TryGetOrAssignBuilderSite(EntityId personId)
        {
            if (_builderAssignment.TryGetValue(personId, out EntityId existingSite) && _sites.Has(existingSite))
            {
                return existingSite;
            }

            _builderAssignment.Remove(personId);

            int maxPerSite = (int)_context.Settings.Get(MaxBuildersPerSiteSettingId);

            foreach (KeyValuePair<EntityId, ConstructionSiteState> row in _sites.Rows())
            {
                if (row.Value.AssignedBuilders.Count >= maxPerSite)
                {
                    continue;
                }

                row.Value.AssignedBuilders.Add(personId);
                _builderAssignment[personId] = row.Key;
                return row.Key;
            }

            return null;
        }

        /// <summary>Set on PeopleModule.ConstructionBuilderStoppedHandler - frees up this Builder's slot (the site itself may still exist).</summary>
        public void ReleaseBuilder(EntityId personId)
        {
            if (_builderAssignment.TryGetValue(personId, out EntityId siteId))
            {
                if (_sites.TryGet(siteId, out ConstructionSiteState site))
                {
                    site.AssignedBuilders.Remove(personId);
                }

                _builderAssignment.Remove(personId);
            }
        }

        /// <summary>Set on PeopleModule.ConstructionSiteFootprintProvider.</summary>
        public (CellCoord MinCell, int Width, int Depth)? GetFootprint(EntityId siteId)
        {
            return _sites.TryGet(siteId, out ConstructionSiteState site) ? (site.MinCell, site.FootprintWidth, site.FootprintDepth) : ((CellCoord MinCell, int Width, int Depth)?)null;
        }

        /// <summary>Set on PeopleModule.ConstructionWorkHoursProvider.</summary>
        public (double Unskilled, double Skilled, double Master)? GetWorkHours(EntityId siteId)
        {
            if (!_sites.TryGet(siteId, out ConstructionSiteState site) || !TryGetBuildingContent(site.ContentId, out BuildingContent content))
            {
                return null;
            }

            return (content.WorkHoursUnskilled, content.WorkHoursSkilled, content.WorkHoursMaster);
        }

        /// <summary>Set on PeopleModule.ConstructionWorkCompletedHandler - a Build action chunk finished; chunkMinutes is always in Unskilled-equivalent minutes, regardless of the builder's own skill.</summary>
        public void OnWorkCompleted(EntityId siteId, double chunkMinutes)
        {
            if (!_sites.TryGet(siteId, out ConstructionSiteState site) || !TryGetBuildingContent(site.ContentId, out BuildingContent content))
            {
                return;
            }

            double chunkHours = chunkMinutes / 60.0;

            if (site.IsCancelling)
            {
                site.TakedownHoursDone = Math.Min(site.TakedownHoursDone + chunkHours, site.TakedownHoursNeeded);
                if (site.TakedownHoursDone >= site.TakedownHoursNeeded)
                {
                    FinalizeCancel(siteId, site);
                }

                return;
            }

            int stageIndex = CurrentStageIndex(content, site.TotalWorkHoursDone);
            if (stageIndex >= content.StageCount || !IsMaterialReadyForStage(site, content, stageIndex))
            {
                return;
            }

            double stageCeiling = StageWorkHoursCumulative(content, stageIndex);
            site.TotalWorkHoursDone = Math.Min(site.TotalWorkHoursDone + chunkHours, stageCeiling);

            if (stageIndex == content.StageCount - 1 && site.TotalWorkHoursDone >= stageCeiling)
            {
                FinishBuilding(siteId, site);
            }
        }

        private static int CurrentStageIndex(BuildingContent content, double totalWorkHoursDone)
        {
            for (int i = 0; i < content.StageCount; i++)
            {
                if (totalWorkHoursDone < StageWorkHoursCumulative(content, i))
                {
                    return i;
                }
            }

            return content.StageCount;
        }

        /// <summary>Unskilled-equivalent work hours needed through (and including) stageIndex, 0-based.</summary>
        private static double StageWorkHoursCumulative(BuildingContent content, int stageIndex)
        {
            return content.WorkHoursUnskilled * (stageIndex + 1) / content.StageCount;
        }

        private static bool IsMaterialReadyForStage(ConstructionSiteState site, BuildingContent content, int stageIndex)
        {
            foreach (BuildingMaterialRequirement material in content.Materials)
            {
                if (site.DeliveredOf(material.Item.Id) < MaterialCumulativeNeeded(material.Amount, content.StageCount, stageIndex))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>How much of a material's total amount is needed through (and including) stageIndex, 0-based - cumulative-floor, so uneven splits (80 over 3 stages: 26/27/27) still sum exactly.</summary>
        private static int MaterialCumulativeNeeded(int totalAmount, int stageCount, int stageIndex)
        {
            return (int)Math.Floor(totalAmount * (double)(stageIndex + 1) / stageCount);
        }

        private void FinishBuilding(EntityId siteId, ConstructionSiteState site)
        {
            _sites.Remove(siteId);
            _buildingsModule.PlaceBuilding(site.ContentId, site.WorldX, site.WorldZ, site.FootprintWidth, site.FootprintDepth);
            SiteRemoved?.Invoke(siteId, true);
        }

        // ----- cancel -----

        /// <summary>
        /// Cancels a site. Unlocks whatever's still locked but not yet
        /// carried. If no work has been done yet, it's removed at once; if
        /// work has been done, it's marked for a Builder take-down first
        /// (a quarter of the work already done), finishing the cancel once
        /// that's done. True if the site existed.
        /// </summary>
        public bool TryCancelSite(EntityId siteId)
        {
            if (!_sites.TryGet(siteId, out ConstructionSiteState site) || site.IsCancelling)
            {
                return false;
            }

            foreach (KeyValuePair<string, int> locked in site.LockedAmounts.ToList())
            {
                if (locked.Value > 0)
                {
                    _zonesModule.UnlockAmountAcrossZones(locked.Key, locked.Value);
                    site.LockedAmounts[locked.Key] = 0;
                }
            }

            if (site.TotalWorkHoursDone <= 0)
            {
                FinalizeCancel(siteId, site);
                return true;
            }

            double takedownFraction = _context.Settings.Get(CancelTakedownWorkFractionSettingId);
            site.IsCancelling = true;
            site.TakedownHoursNeeded = site.TotalWorkHoursDone * takedownFraction;
            site.TakedownHoursDone = 0;
            return true;
        }

        private void FinalizeCancel(EntityId siteId, ConstructionSiteState site)
        {
            double returnFraction = _context.Settings.Get(CancelReturnFractionSettingId);

            foreach (KeyValuePair<string, int> delivered in site.DeliveredAmounts)
            {
                int toDrop = (int)Math.Floor(delivered.Value * returnFraction);
                if (toDrop > 0)
                {
                    _looseItemsModule.DropItem(delivered.Key, toDrop, site.MinCell);
                }
            }

            _sites.Remove(siteId);
            SiteRemoved?.Invoke(siteId, false);
        }

        // ----- display (Presentation reads these; never changes anything) -----

        /// <summary>The site's building, current stage (0-based) and stage count, and this stage's own work progress (0-1) - plus Cancel/take-down state. Null if the site no longer exists.</summary>
        public ConstructionSiteDisplayInfo? GetDisplayInfo(EntityId siteId)
        {
            if (!_sites.TryGet(siteId, out ConstructionSiteState site) || !TryGetBuildingContent(site.ContentId, out BuildingContent content))
            {
                return null;
            }

            int stageIndex = CurrentStageIndex(content, site.TotalWorkHoursDone);
            int stageIndexClamped = Math.Min(stageIndex, content.StageCount - 1);
            double stageStart = stageIndexClamped == 0 ? 0 : StageWorkHoursCumulative(content, stageIndexClamped - 1);
            double stageEnd = StageWorkHoursCumulative(content, stageIndexClamped);
            double stageSpan = stageEnd - stageStart;
            double stageWorkFraction = stageSpan > 0 ? Math.Clamp((site.TotalWorkHoursDone - stageStart) / stageSpan, 0, 1) : 1;

            return new ConstructionSiteDisplayInfo(
                site.ContentId,
                stageIndexClamped,
                content.StageCount,
                stageWorkFraction,
                site.IsCancelling,
                site.TakedownHoursNeeded > 0 ? Math.Clamp(site.TakedownHoursDone / site.TakedownHoursNeeded, 0, 1) : 0);
        }

        /// <summary>The site's placeholder height, as a fraction of the finished building's height - one third, two thirds, full, for a 3-stage building - once the current stage's materials have let work start on it.</summary>
        public double GetStageDisplayHeightFraction(EntityId siteId)
        {
            ConstructionSiteDisplayInfo? info = GetDisplayInfo(siteId);
            return info.HasValue && info.Value.StageCount > 0 ? (double)(info.Value.StageIndex0Based + 1) / info.Value.StageCount : 0;
        }

        /// <summary>Every material this site's building needs, how much has been delivered so far (cumulative, across every stage), and how much of its total is still needed.</summary>
        public IEnumerable<(string ItemId, int Delivered, int StillNeeded)> GetMaterialsStatus(EntityId siteId)
        {
            if (!_sites.TryGet(siteId, out ConstructionSiteState site) || !TryGetBuildingContent(site.ContentId, out BuildingContent content))
            {
                yield break;
            }

            foreach (BuildingMaterialRequirement material in content.Materials)
            {
                int delivered = site.DeliveredOf(material.Item.Id);
                yield return (material.Item.Id, delivered, Math.Max(0, material.Amount - delivered));
            }
        }

        /// <summary>Who's currently assigned to work this site, in assignment order.</summary>
        public IReadOnlyList<EntityId> GetAssignedBuilders(EntityId siteId)
        {
            return _sites.TryGet(siteId, out ConstructionSiteState site) ? site.AssignedBuilders : Array.Empty<EntityId>();
        }

        private bool TryGetBuildingContent(string contentId, out BuildingContent content)
        {
            if (_context.Content.TryGet(BuiltInContentTypes.BuildingTypeName, contentId, out ContentEntry entry) && entry.Definition is BuildingContent building)
            {
                content = building;
                return true;
            }

            content = null;
            return false;
        }

        // ----- save/load -----

        public void Write(SaveWriter writer)
        {
            writer.WriteInt(_sites.Count);
            foreach (KeyValuePair<EntityId, ConstructionSiteState> row in _sites.Rows())
            {
                writer.WriteEntityId(row.Key);
                ConstructionSiteState site = row.Value;

                writer.WriteString(site.ContentId);
                writer.WriteDouble(site.WorldX);
                writer.WriteDouble(site.WorldZ);
                writer.WriteInt(site.FootprintWidth);
                writer.WriteInt(site.FootprintDepth);
                writer.WriteInt(site.MinCell.X);
                writer.WriteInt(site.MinCell.Z);
                writer.WriteDouble(site.TotalWorkHoursDone);
                WriteStringIntMap(writer, site.DeliveredAmounts);
                WriteStringIntMap(writer, site.LockedAmounts);
                writer.WriteEntityIdList(site.AssignedBuilders);
                writer.WriteBool(site.IsCancelling);
                writer.WriteDouble(site.TakedownHoursNeeded);
                writer.WriteDouble(site.TakedownHoursDone);
            }

            writer.WriteInt(_builderAssignment.Count);
            foreach (KeyValuePair<EntityId, EntityId> row in _builderAssignment)
            {
                writer.WriteEntityId(row.Key);
                writer.WriteEntityId(row.Value);
            }
        }

        public void Read(SaveReader reader, int savedVersion)
        {
            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                EntityId id = reader.ReadEntityId();
                string contentId = reader.ReadString();
                double worldX = reader.ReadDouble();
                double worldZ = reader.ReadDouble();
                int footprintWidth = reader.ReadInt();
                int footprintDepth = reader.ReadInt();
                var minCell = new CellCoord(reader.ReadInt(), reader.ReadInt());

                var site = new ConstructionSiteState(contentId, worldX, worldZ, footprintWidth, footprintDepth, minCell)
                {
                    TotalWorkHoursDone = reader.ReadDouble()
                };

                foreach (KeyValuePair<string, int> kvp in ReadStringIntMap(reader))
                {
                    site.DeliveredAmounts[kvp.Key] = kvp.Value;
                }

                foreach (KeyValuePair<string, int> kvp in ReadStringIntMap(reader))
                {
                    site.LockedAmounts[kvp.Key] = kvp.Value;
                }

                site.AssignedBuilders.AddRange(reader.ReadEntityIdList());
                site.IsCancelling = reader.ReadBool();
                site.TakedownHoursNeeded = reader.ReadDouble();
                site.TakedownHoursDone = reader.ReadDouble();

                _sites.Add(id, site);
            }

            _builderAssignment.Clear();
            int assignmentCount = reader.ReadInt();
            for (int i = 0; i < assignmentCount; i++)
            {
                EntityId personId = reader.ReadEntityId();
                EntityId siteId = reader.ReadEntityId();
                _builderAssignment[personId] = siteId;
            }
        }

        private static void WriteStringIntMap(SaveWriter writer, Dictionary<string, int> map)
        {
            writer.WriteInt(map.Count);
            foreach (KeyValuePair<string, int> kvp in map)
            {
                writer.WriteString(kvp.Key);
                writer.WriteInt(kvp.Value);
            }
        }

        private static Dictionary<string, int> ReadStringIntMap(SaveReader reader)
        {
            var map = new Dictionary<string, int>();
            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                string key = reader.ReadString();
                int value = reader.ReadInt();
                map[key] = value;
            }

            return map;
        }
    }
}
