namespace TheEmptying.Core.Scheduling
{
    /// <summary>
    /// One system's accumulated real time since the Scheduler's timings were
    /// last reset. R29: for the debug window's Performance tab only - never
    /// read by simulation logic, so it carries no determinism concerns.
    /// </summary>
    public readonly struct SystemTiming
    {
        public string SystemId { get; }
        public double TotalMilliseconds { get; }
        public int RunCount { get; }

        public SystemTiming(string systemId, double totalMilliseconds, int runCount)
        {
            SystemId = systemId;
            TotalMilliseconds = totalMilliseconds;
            RunCount = runCount;
        }
    }
}
