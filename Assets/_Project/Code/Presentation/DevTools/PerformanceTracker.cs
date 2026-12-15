using System.Collections.Generic;
using TheEmptying.Core.Scheduling;
using TheEmptying.Core.Timekeeping;

namespace TheEmptying.Presentation.DevTools
{
    /// <summary>
    /// R29: one frame's worth of tick-running data, fed in by GameBootstrap
    /// right after it runs (or drops) this frame's ticks.
    /// </summary>
    public readonly struct PerformanceFrameSample
    {
        public int TicksRun { get; }
        public double StepMilliseconds { get; }
        public double SlowestTickMilliseconds { get; }

        public PerformanceFrameSample(int ticksRun, double stepMilliseconds, double slowestTickMilliseconds)
        {
            TicksRun = ticksRun;
            StepMilliseconds = stepMilliseconds;
            SlowestTickMilliseconds = slowestTickMilliseconds;
        }
    }

    /// <summary>R29: the debug window's Performance tab reads one of these, refreshed about once a real second.</summary>
    public sealed class PerformanceSnapshot
    {
        public double TargetTicksPerRealSecond;
        public double ActualTicksPerRealSecond;
        public double TargetGameMinutesPerRealSecond;
        public double ActualGameMinutesPerRealSecond;
        public double AverageTickMilliseconds;
        public double SlowestTickMilliseconds;
        public IReadOnlyList<SystemTiming> SystemTimings = System.Array.Empty<SystemTiming>();
    }

    /// <summary>
    /// R29: accumulates per-frame tick-running data in real time and turns it
    /// into a PerformanceSnapshot about once a real second - presentation-only;
    /// nothing here feeds back into the simulation.
    /// </summary>
    public sealed class PerformanceTracker
    {
        private const double RefreshIntervalSeconds = 1.0;

        private double _windowElapsedRealSeconds;
        private long _windowTicksRun;
        private double _windowStepMillisecondsTotal;
        private double _windowSlowestTickMilliseconds;

        public PerformanceSnapshot LastSnapshot { get; private set; }

        public void RecordFrame(PerformanceFrameSample sample, double frameRealSeconds)
        {
            _windowElapsedRealSeconds += frameRealSeconds;
            _windowTicksRun += sample.TicksRun;
            _windowStepMillisecondsTotal += sample.StepMilliseconds;
            if (sample.SlowestTickMilliseconds > _windowSlowestTickMilliseconds)
            {
                _windowSlowestTickMilliseconds = sample.SlowestTickMilliseconds;
            }
        }

        /// <summary>
        /// Once RefreshIntervalSeconds of real time has built up, turns the
        /// accumulated window into a fresh snapshot (also updating
        /// LastSnapshot), resets the window and the scheduler's own per-system
        /// timings, and returns true. Otherwise leaves everything as it was
        /// and returns false.
        /// </summary>
        public bool TryRefresh(double targetTicksPerRealSecond, Scheduler scheduler, out PerformanceSnapshot snapshot)
        {
            if (_windowElapsedRealSeconds < RefreshIntervalSeconds)
            {
                snapshot = LastSnapshot;
                return false;
            }

            double actualTicksPerRealSecond = _windowElapsedRealSeconds > 0 ? _windowTicksRun / _windowElapsedRealSeconds : 0;

            snapshot = new PerformanceSnapshot
            {
                TargetTicksPerRealSecond = targetTicksPerRealSecond,
                ActualTicksPerRealSecond = actualTicksPerRealSecond,
                TargetGameMinutesPerRealSecond = targetTicksPerRealSecond / CalendarConstants.TicksPerMinute,
                ActualGameMinutesPerRealSecond = actualTicksPerRealSecond / CalendarConstants.TicksPerMinute,
                AverageTickMilliseconds = _windowTicksRun > 0 ? _windowStepMillisecondsTotal / _windowTicksRun : 0,
                SlowestTickMilliseconds = _windowSlowestTickMilliseconds,
                SystemTimings = scheduler.SnapshotTimings()
            };

            LastSnapshot = snapshot;

            scheduler.ResetTimings();
            _windowElapsedRealSeconds = 0;
            _windowTicksRun = 0;
            _windowStepMillisecondsTotal = 0;
            _windowSlowestTickMilliseconds = 0;

            return true;
        }
    }
}
