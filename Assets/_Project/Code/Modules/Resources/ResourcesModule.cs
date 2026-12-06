using System;
using System.Collections.Generic;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;

namespace TheEmptying.Modules.Resources
{
    /// <summary>
    /// R26: each sellable item starts unfound; once a scout (see
    /// PeopleModule) finds it, it becomes available to work on. This module
    /// is nothing but that ledger - who found each item and when - so it
    /// depends on no other module. R27: the Harvest toggle this module used
    /// to carry per item is retired; the Jobs module decides what Foragers
    /// and Haulers actually work on now.
    /// </summary>
    public sealed class ResourcesModule : IModule, ISaveableModule
    {
        public const string ModuleId = "module.resources";

        /// <summary>R26: water's placeholder item Id - never a real, carryable ItemContent (nobody carries water yet).</summary>
        public const string WaterItemId = "item.water";

        private readonly Dictionary<string, FoundResourceEntry> _found = new Dictionary<string, FoundResourceEntry>(StringComparer.Ordinal);
        private readonly List<string> _orderedItemIds = new List<string>();

        public string Id => ModuleId;
        public int Version => 1;
        public IReadOnlyList<string> Dependencies { get; } = Array.Empty<string>();

        /// <summary>R27: bumped from 1 - the per-item Harvest toggle bool it used to write is now read-and-discarded for a version-1 save, never written again.</summary>
        public int SectionVersion => 2;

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

        /// <summary>Fired the moment an item is newly found (never for a later, repeat find of the same item) - the Presentation layer shows the popup from this, and JobsModule grows its Forager priority list from it.</summary>
        public event Action<string, string, long> Found;

        /// <summary>R26: records itemId as found, the first time only (later calls for the same item are a no-op). Returns whether this call was the first.</summary>
        public bool TryRecordFind(string itemId, string finderName, long tick)
        {
            if (string.IsNullOrEmpty(itemId) || _found.ContainsKey(itemId))
            {
                return false;
            }

            _found[itemId] = new FoundResourceEntry { FinderName = finderName ?? string.Empty, FoundTick = tick };
            _orderedItemIds.Add(itemId);
            Found?.Invoke(itemId, finderName ?? string.Empty, tick);
            return true;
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
                if (savedVersion < 2)
                {
                    reader.ReadBool(); // R27: the old per-item Harvest toggle - read and discarded, never written again.
                }

                _found[itemId] = new FoundResourceEntry { FinderName = finderName, FoundTick = foundTick };
                _orderedItemIds.Add(itemId);
            }
        }
    }
}
