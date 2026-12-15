using System;

namespace TheEmptying.Core.Timekeeping
{
    /// <summary>
    /// Pure functions only. The actual clock driver (reading real time, calling
    /// SimClock.Tick()) lives in the presentation layer (prompt 1.8). R29: each
    /// speed is its own "game minutes per real second" setting, not a
    /// real-seconds-per-day/multiplier pair.
    /// </summary>
    public static class TickRateCalculator
    {
        public static double TicksPerRealSecond(double gameMinutesPerRealSecond)
        {
            return gameMinutesPerRealSecond > 0 ? gameMinutesPerRealSecond * CalendarConstants.TicksPerMinute : 0;
        }

        /// <summary>
        /// How many ticks are due this frame, with no cap - a slow frame
        /// deciding whether to drop the rest is the presentation layer's
        /// call (it alone knows real elapsed time per tick), not this pure
        /// function's. leftoverRealSecondsIfAllRun is the accumulator value
        /// to carry forward only if every one of these ticks actually runs;
        /// see ResolveLeftover for what to carry forward otherwise.
        /// </summary>
        public static int TicksToRun(double accumulatedRealSeconds, double ticksPerRealSecond, out double leftoverRealSecondsIfAllRun)
        {
            if (ticksPerRealSecond <= 0 || accumulatedRealSeconds <= 0)
            {
                leftoverRealSecondsIfAllRun = accumulatedRealSeconds;
                return 0;
            }

            double totalTicks = accumulatedRealSeconds * ticksPerRealSecond;
            int ticksToRun = (int)Math.Floor(totalTicks);
            double consumedSeconds = ticksToRun / ticksPerRealSecond;
            leftoverRealSecondsIfAllRun = accumulatedRealSeconds - consumedSeconds;
            return ticksToRun;
        }

        /// <summary>
        /// The real-seconds accumulator to carry into the next frame.
        /// When every due tick actually ran, that's the normal leftover
        /// (the fractional remainder under one tick). When a frame's time
        /// budget cut ticks short, the undone backlog is dropped outright -
        /// zero, not carried forward - so a slow frame makes the game run
        /// slower instead of spiraling into a catch-up burst later.
        /// </summary>
        public static double ResolveLeftover(double leftoverRealSecondsIfAllRun, int ticksToRun, int ticksActuallyRun)
        {
            return ticksActuallyRun >= ticksToRun ? leftoverRealSecondsIfAllRun : 0.0;
        }
    }
}
