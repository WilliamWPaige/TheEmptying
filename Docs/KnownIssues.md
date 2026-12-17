# Known Issues

A short list of open bugs the user has deferred, so later prompts don't re-litigate them from scratch. Each entry: date opened, symptom, what's been tried, next step.

(Empty as of R0, 2026-11-22: the two entries that were here - the build menu's UI click-through and WASD camera panning - were closed because the code they were about, the build menu, `BuildingsPresenter`, `UiInputUtility`, the strategy camera and `StrategyCameraController`, was removed along with the rest of the Milestone 3 town simulation for the rebuild. See the R0 commit.)

## Open issues

- **2026-12-16 (R31).** `PeopleModuleTests.ForagingNearMounds_NeverExceedsAMoundsMaxWorkers_AndNeverDoubleReservesACell` now fails deterministically (seed 1): a mound gets 3 workers reserving adjacent cells at tick 14222, one over its limit of 2. Unrelated to R31's own changes (map size and fog) - nothing in this prompt touched PeopleModule's foraging/reservation code. The failure is newly exposed because halving the world (10240m -> 5120m) shifted the deterministic chunk/mound layout for seed 1 enough to trigger a pre-existing race in the mound worker-limit check, which the old map's layout for the same seed happened not to trigger. **Tried:** nothing yet - out of scope for R31 (a People-module concurrency bug, not Map or Fog); not investigated further, per the one-thing-per-prompt rule. **Next step:** look at PeopleModule's mound-cell reservation/release ordering (R13b's "one worker only" fix, `ForagingNearMounds...` test) for a case where a reservation is taken before a previous one at the same mound is released within a single tick, or where a release ordering check is off by one.

## How to use this file

- When a prompt mentions a bug that looks like one of these, read the full entry before trying anything new - avoid repeating a "tried" approach.
- When an issue is resolved, move it out of this file and into the commit/report that fixes it (don't leave stale closed entries here).
- When a prompt defers a new bug instead of fixing it, add it here with the same four fields: date, symptom, what's been tried (even if "nothing yet"), next step.
