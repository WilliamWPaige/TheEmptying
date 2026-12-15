using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace TheEmptying.Core.Scheduling
{
    /// <summary>
    /// Spreads system updates across ticks. A system runs on tick T when
    /// (T - offset) is divisible by its interval. Run order is deterministic:
    /// the order value given at registration, then Id as a tiebreaker.
    /// </summary>
    public sealed class Scheduler
    {
        private sealed class Entry
        {
            public ISimSystem System;
            public long Interval;
            public long Offset;
            public int Order;
        }

        /// <summary>R29: accumulated real time a system has spent in Update, for the debug window's Performance tab. Mutable by design - looked up and updated in place every call, never read by simulation logic.</summary>
        private sealed class SystemTimingAccumulator
        {
            public long ElapsedStopwatchTicks;
            public int RunCount;
        }

        private readonly List<Entry> _entries = new List<Entry>();
        private readonly HashSet<string> _registeredIds = new HashSet<string>();
        private readonly Dictionary<string, SystemTimingAccumulator> _timings = new Dictionary<string, SystemTimingAccumulator>(StringComparer.Ordinal);
        private List<Entry> _sortedEntries = new List<Entry>();
        private bool _dirty;

        public void Register(ISimSystem system, long interval, long offset, int order)
        {
            if (system == null)
            {
                throw new ArgumentNullException(nameof(system));
            }

            if (interval <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(interval), "interval must be positive.");
            }

            if (!_registeredIds.Add(system.Id))
            {
                throw new InvalidOperationException($"A system with Id '{system.Id}' is already registered.");
            }

            _entries.Add(new Entry { System = system, Interval = interval, Offset = offset, Order = order });
            _dirty = true;
        }

        /// <summary>No-op if systemId isn't registered. Leaves the run order of remaining systems unchanged.</summary>
        public void Unregister(string systemId)
        {
            if (systemId == null)
            {
                throw new ArgumentNullException(nameof(systemId));
            }

            int index = _entries.FindIndex(e => e.System.Id == systemId);
            if (index < 0)
            {
                return;
            }

            _entries.RemoveAt(index);
            _registeredIds.Remove(systemId);
            _dirty = true;
        }

        public void RunTick(long tick)
        {
            EnsureSorted();

            for (int i = 0; i < _sortedEntries.Count; i++)
            {
                Entry entry = _sortedEntries[i];
                if ((tick - entry.Offset) % entry.Interval == 0)
                {
                    long startTimestamp = Stopwatch.GetTimestamp();
                    entry.System.Update(tick);
                    RecordTiming(entry.System.Id, Stopwatch.GetTimestamp() - startTimestamp);
                }
            }
        }

        private void RecordTiming(string systemId, long elapsedStopwatchTicks)
        {
            if (!_timings.TryGetValue(systemId, out SystemTimingAccumulator accumulator))
            {
                accumulator = new SystemTimingAccumulator();
                _timings[systemId] = accumulator;
            }

            accumulator.ElapsedStopwatchTicks += elapsedStopwatchTicks;
            accumulator.RunCount++;
        }

        /// <summary>R29: accumulated per-system time since the last ResetTimings, slowest first. Diagnostics only - never read by simulation logic.</summary>
        public List<SystemTiming> SnapshotTimings()
        {
            var result = new List<SystemTiming>(_timings.Count);
            foreach (KeyValuePair<string, SystemTimingAccumulator> pair in _timings)
            {
                double milliseconds = pair.Value.ElapsedStopwatchTicks * 1000.0 / Stopwatch.Frequency;
                result.Add(new SystemTiming(pair.Key, milliseconds, pair.Value.RunCount));
            }

            result.Sort((a, b) => b.TotalMilliseconds.CompareTo(a.TotalMilliseconds));
            return result;
        }

        /// <summary>R29: clears accumulated per-system timings so the next snapshot covers only time since this call.</summary>
        public void ResetTimings()
        {
            _timings.Clear();
        }

        private void EnsureSorted()
        {
            if (!_dirty)
            {
                return;
            }

            _sortedEntries = _entries
                .OrderBy(e => e.Order)
                .ThenBy(e => e.System.Id, StringComparer.Ordinal)
                .ToList();
            _dirty = false;
        }
    }
}
