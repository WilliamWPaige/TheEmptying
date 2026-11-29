using System;
using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Core.Entities;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.Ponds;
using TheEmptying.Modules.Zones;

namespace TheEmptying.Modules.LooseItems
{
    /// <summary>
    /// R23: loose item piles lying on the ground - what a refused delivery
    /// drops when no stockpile will take it. Each pile is one item type
    /// and an amount, at one cell; fair game for anyone to pick up (to
    /// eat, if it's food, or to haul to a stockpile that accepts it).
    /// R24: a dropped pile must land on a free, walkable cell - never pond
    /// water, a building, or inside a stockpile - so it also depends on
    /// Map and Ponds for that check, and Buildings for its own.
    /// </summary>
    public sealed class LooseItemsModule : IModule, ISaveableModule
    {
        public const string ModuleId = "module.loose_items";

        /// <summary>Placeholder. How many cells out DropItem searches for a free cell before falling back to the cell it was asked to drop near, regardless.</summary>
        public const string DropSearchRadiusCellsSettingId = "setting.loose_items.drop_search_radius_cells";

        private readonly MapModule _mapModule;
        private readonly BuildingsModule _buildingsModule;
        private readonly PondsModule _pondsModule;
        private readonly ZonesModule _zonesModule;
        private EntityRegistry _entities;
        private SettingsRegistry _settings;
        private EntityTable<LooseItemState> _items;

        public LooseItemsModule(MapModule mapModule, BuildingsModule buildingsModule, PondsModule pondsModule, ZonesModule zonesModule)
        {
            _mapModule = mapModule ?? throw new ArgumentNullException(nameof(mapModule));
            _buildingsModule = buildingsModule ?? throw new ArgumentNullException(nameof(buildingsModule));
            _pondsModule = pondsModule ?? throw new ArgumentNullException(nameof(pondsModule));
            _zonesModule = zonesModule ?? throw new ArgumentNullException(nameof(zonesModule));
        }

        public string Id => ModuleId;
        public int Version => 1;
        public int SectionVersion => 1;
        public IReadOnlyList<string> Dependencies { get; } = new[] { MapModule.ModuleId, BuildingsModule.ModuleId, PondsModule.ModuleId, ZonesModule.ModuleId };

        /// <summary>Every current loose pile's Id and state, in ascending entity index order - for Presentation, the info window and fair-game work selection.</summary>
        public IEnumerable<KeyValuePair<EntityId, LooseItemState>> Items => _items.Rows();

        public bool TryGetItem(EntityId id, out LooseItemState state) => _items.TryGet(id, out state);

        public void Initialize(ModuleContext context)
        {
            _entities = context.Entities;
            _settings = context.Settings;
            _items = new EntityTable<LooseItemState>(_entities);
        }

        public void Shutdown()
        {
        }

        /// <summary>
        /// R23/R24: drops amount of this item on the ground, as near to
        /// nearCell as possible. Searches outward, ring by ring, for the
        /// nearest cell that's free and walkable by the same rule as
        /// walking (never pond water or a building) and isn't inside any
        /// stockpile: a cell already holding this same item merges into
        /// it; a cell holding a different item is skipped (the next
        /// nearest free cell is used instead); an empty, eligible cell
        /// starts a new pile. Falls back to nearCell itself, eligible or
        /// not, if nothing better turns up within the search radius -
        /// goods must never simply vanish.
        /// </summary>
        public EntityId DropItem(string itemContentId, int amount, CellCoord nearCell)
        {
            int maxRadius = Math.Max(0, (int)_settings.Get(DropSearchRadiusCellsSettingId));

            foreach (CellCoord candidate in CellsByDistance(nearCell, maxRadius))
            {
                if (!IsFreeToDropOn(candidate))
                {
                    continue;
                }

                if (TryGetPileAtCell(candidate, out EntityId existingId, out LooseItemState existing))
                {
                    if (existing.ItemContentId != itemContentId)
                    {
                        continue;
                    }

                    existing.Amount += amount;
                    return existingId;
                }

                return CreatePile(itemContentId, amount, candidate);
            }

            return CreatePile(itemContentId, amount, nearCell);
        }

        /// <summary>Removes up to amount from this pile, destroying it once empty. Returns how much was actually removed, never more than what was stored.</summary>
        public int RemoveAmount(EntityId id, int amount)
        {
            if (amount <= 0 || !_items.TryGet(id, out LooseItemState state))
            {
                return 0;
            }

            int removed = Math.Min(amount, state.Amount);
            state.Amount -= removed;

            if (state.Amount <= 0)
            {
                _items.Remove(id);
                _entities.Destroy(id);
            }

            return removed;
        }

        private EntityId CreatePile(string itemContentId, int amount, CellCoord cell)
        {
            EntityId id = _entities.Create(EntityKind.LooseItem);
            _items.Add(id, new LooseItemState { ItemContentId = itemContentId, Amount = amount, Cell = cell });
            return id;
        }

        private bool TryGetPileAtCell(CellCoord cell, out EntityId id, out LooseItemState state)
        {
            foreach (KeyValuePair<EntityId, LooseItemState> row in _items.Rows())
            {
                if (row.Value.Cell == cell)
                {
                    id = row.Key;
                    state = row.Value;
                    return true;
                }
            }

            id = default;
            state = null;
            return false;
        }

        /// <summary>R24: the same rule as walking (free, not blocked by a building, never pond water), plus never inside a stockpile.</summary>
        private bool IsFreeToDropOn(CellCoord cell)
        {
            return _mapModule.IsCellFree(cell) && !_buildingsModule.IsCellBlocked(cell) && !_pondsModule.TryGetPondAt(cell, out _) && !IsInsideAnyStockpile(cell);
        }

        private bool IsInsideAnyStockpile(CellCoord cell)
        {
            foreach (KeyValuePair<EntityId, ZoneState> row in _zonesModule.Stockpiles)
            {
                if (row.Value.Cells.Contains(cell))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Every cell within maxRadius of center, nearest first (ties broken by ordinal cell order for determinism), center itself first.</summary>
        private static IEnumerable<CellCoord> CellsByDistance(CellCoord center, int maxRadius)
        {
            yield return center;

            for (int radius = 1; radius <= maxRadius; radius++)
            {
                var ring = new List<CellCoord>();
                for (int dx = -radius; dx <= radius; dx++)
                {
                    for (int dz = -radius; dz <= radius; dz++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != radius)
                        {
                            continue;
                        }

                        ring.Add(new CellCoord(center.X + dx, center.Z + dz));
                    }
                }

                foreach (CellCoord cell in ring.OrderBy(c => DistanceSquared(c, center)).ThenBy(c => c.X).ThenBy(c => c.Z))
                {
                    yield return cell;
                }
            }
        }

        private static long DistanceSquared(CellCoord a, CellCoord b)
        {
            long dx = a.X - b.X;
            long dz = a.Z - b.Z;
            return dx * dx + dz * dz;
        }

        #region Save/load

        public void Write(SaveWriter writer)
        {
            writer.WriteInt(_items.Count);
            foreach (KeyValuePair<EntityId, LooseItemState> row in _items.Rows())
            {
                writer.WriteEntityId(row.Key);
                writer.WriteString(row.Value.ItemContentId);
                writer.WriteInt(row.Value.Amount);
                writer.WriteInt(row.Value.Cell.X);
                writer.WriteInt(row.Value.Cell.Z);
            }
        }

        public void Read(SaveReader reader, int savedVersion)
        {
            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                EntityId id = reader.ReadEntityId();
                var state = new LooseItemState
                {
                    ItemContentId = reader.ReadString(),
                    Amount = reader.ReadInt(),
                    Cell = new CellCoord(reader.ReadInt(), reader.ReadInt())
                };

                _items.Add(id, state);
            }
        }

        #endregion
    }
}
