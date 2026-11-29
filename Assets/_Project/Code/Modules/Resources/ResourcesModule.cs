using System;
using System.Collections.Generic;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;

namespace TheEmptying.Modules.Resources
{
    /// <summary>
    /// R26: the crown no longer buys everything a person could gather - each
    /// sellable item starts unfound; once a scout (see PeopleModule) finds
    /// it, the player may turn its Harvest toggle on, and only then do
    /// people gather it to sell. This module is nothing but that ledger -
    /// who found each item, when, and whether harvest is currently on - so
    /// it depends on no other module.
    /// </summary>
    public sealed class ResourcesModule : IModule, ISaveableModule
    {
        public const string ModuleId = "module.resources";

        /// <summary>R26: water's placeholder item Id - never a real, carryable ItemContent (nobody carries water yet), so its Harvest toggle can never be switched on.</summary>
        public const string WaterItemId = "item.water";

        private readonly Dictionary<string, FoundResourceEntry> _found = new Dictionary<string, FoundResourceEntry>(StringComparer.Ordinal);
        private readonly List<string> _orderedItemIds = new List<string>();

        public string Id => ModuleId;
        public int Version => 1;
        public IReadOnlyList<string> Dependencies { get; } = Array.Empty<string>();
        public int SectionVersion => 1;

        public void Initialize(ModuleContext context)
        {
        }

        public void Shutdown()
        {
        }

        /// <summary>Every found item, in the order each was first found.</summary>
        public IEnumerable<KeyValuePair<string, FoundResourceEntry>> FoundItems
        {
            get
            {
                foreach (string itemId in _orderedItemIds)
                {
                    yield return new KeyValuePair<string, FoundResourceEntry>(itemId, _found[itemId]);
                }
            }
        }

        public bool IsFound(string itemId) => !string.IsNullOrEmpty(itemId) && _found.ContainsKey(itemId);

        public bool TryGetFound(string itemId, out FoundResourceEntry entry) => _found.TryGetValue(itemId, out entry);

        public bool IsHarvestOn(string itemId) => _found.TryGetValue(itemId, out FoundResourceEntry entry) && entry.HarvestOn;

        /// <summary>Fired the moment an item is newly found (never for a later, repeat find of the same item) - the Presentation layer shows the popup from this.</summary>
        public event Action<string, string, long> Found;

        /// <summary>R26: records itemId as found, the first time only (later calls for the same item are a no-op). Returns whether this call was the first.</summary>
        public bool TryRecordFind(string itemId, string finderName, long tick)
        {
            if (string.IsNullOrEmpty(itemId) || _found.ContainsKey(itemId))
            {
                return false;
            }

            _found[itemId] = new FoundResourceEntry { FinderName = finderName ?? string.Empty, FoundTick = tick, HarvestOn = false };
            _orderedItemIds.Add(itemId);
            Found?.Invoke(itemId, finderName ?? string.Empty, tick);
            return true;
        }

        /// <summary>R26: the player's Harvest toggle - a no-op for an item not yet found, and for water, whose toggle can never be switched on.</summary>
        public void SetHarvestOn(string itemId, bool on)
        {
            if (itemId == WaterItemId || !_found.TryGetValue(itemId, out FoundResourceEntry entry))
            {
                return;
            }

            entry.HarvestOn = on;
        }

        public void Write(SaveWriter writer)
        {
            writer.WriteInt(_orderedItemIds.Count);
            foreach (string itemId in _orderedItemIds)
            {
                FoundResourceEntry entry = _found[itemId];
                writer.WriteString(itemId);
                writer.WriteString(entry.FinderName);
                writer.WriteLong(entry.FoundTick);
                writer.WriteBool(entry.HarvestOn);
            }
        }

        public void Read(SaveReader reader, int savedVersion)
        {
            _found.Clear();
            _orderedItemIds.Clear();

            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                string itemId = reader.ReadString();
                string finderName = reader.ReadString();
                long foundTick = reader.ReadLong();
                bool harvestOn = reader.ReadBool();

                _found[itemId] = new FoundResourceEntry { FinderName = finderName, FoundTick = foundTick, HarvestOn = harvestOn };
                _orderedItemIds.Add(itemId);
            }
        }
    }
}
