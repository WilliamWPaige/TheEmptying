using System;
using System.Collections.Generic;
using TheEmptying.Modules.Fog;

namespace TheEmptying.Presentation.World
{
    /// <summary>
    /// R31: for a presenter that live-syncs straight from a module every
    /// frame (ponds, construction sites, map decorations) - remembers, per
    /// key, a snapshot of what was last actually seen (its square was
    /// Visible), so a presenter can keep showing that snapshot once the
    /// square is merely Explored, even after the real thing has changed or
    /// disappeared from the live module entirely, and can hold back
    /// something new until its square is actually seen. Visible always
    /// wins: whenever a key's square is currently Visible, its snapshot is
    /// refreshed from the live data passed in that frame; a remembered key
    /// that's gone from the live module is forgotten for good the moment
    /// its own remembered spot is actually looked at again and found empty.
    /// </summary>
    public sealed class FogGhostTracker<TKey, TSnapshot>
    {
        private readonly Func<TSnapshot, (double X, double Z)> _positionOf;
        private readonly Dictionary<TKey, TSnapshot> _lastSeen = new Dictionary<TKey, TSnapshot>();
        private readonly HashSet<TKey> _liveThisPass = new HashSet<TKey>();

        public FogGhostTracker(Func<TSnapshot, (double X, double Z)> positionOf)
        {
            _positionOf = positionOf;
        }

        /// <summary>Call once per refresh with every key currently in the live module. Returns what to actually show this time (or nothing, for a square merely Explored that's never actually been seen) along with the fog state that produced it.</summary>
        public IReadOnlyList<(TKey Key, TSnapshot Shown, FogVisibility State)> Reconcile(FogModule fog, IEnumerable<(TKey Key, TSnapshot Live)> liveEntries)
        {
            _liveThisPass.Clear();
            var results = new List<(TKey, TSnapshot, FogVisibility)>();

            foreach ((TKey key, TSnapshot live) in liveEntries)
            {
                _liveThisPass.Add(key);
                (double worldX, double worldZ) = _positionOf(live);
                FogVisibility state = fog.StateAt(worldX, worldZ);

                if (state == FogVisibility.Visible)
                {
                    _lastSeen[key] = live;
                    results.Add((key, live, FogVisibility.Visible));
                }
                else if (state == FogVisibility.Explored && _lastSeen.TryGetValue(key, out TSnapshot snapshot))
                {
                    results.Add((key, snapshot, FogVisibility.Explored));
                }
            }

            var forgotten = new List<TKey>();
            foreach (KeyValuePair<TKey, TSnapshot> row in _lastSeen)
            {
                if (_liveThisPass.Contains(row.Key))
                {
                    continue;
                }

                (double worldX, double worldZ) = _positionOf(row.Value);
                if (fog.StateAt(worldX, worldZ) == FogVisibility.Visible)
                {
                    // Looking right at its remembered spot now, and it's genuinely gone - stop remembering it.
                    forgotten.Add(row.Key);
                    continue;
                }

                results.Add((row.Key, row.Value, FogVisibility.Explored));
            }

            foreach (TKey key in forgotten)
            {
                _lastSeen.Remove(key);
            }

            return results;
        }

        public void Clear()
        {
            _lastSeen.Clear();
            _liveThisPass.Clear();
        }
    }
}
