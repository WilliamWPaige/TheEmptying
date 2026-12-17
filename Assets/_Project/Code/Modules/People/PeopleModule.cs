using System;
using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Core.Entities;
using TheEmptying.Core.Events;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Randomness;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Scheduling;
using TheEmptying.Core.Timekeeping;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.Ponds;
using TheEmptying.Modules.Resources;
using TheEmptying.Modules.Zones;

namespace TheEmptying.Modules.People
{
    /// <summary>
    /// People (R7: entity and world position; R8: identity and stats; R10:
    /// actions, real-time walking, idle milling, thoughts and history;
    /// R11: nobody exists until the kingdom is founded, after which the 9
    /// founders start inside the keep and come out one at a time; R25:
    /// time of day, energy/sleep and comfort, replacing R12's Living
    /// Area wandering, which was removed). Depends on Map (to find a free
    /// cell - not on a tree, stone, mound or building, and not already
    /// held by another person - to stand or walk a person on), Buildings
    /// (to know which cells a building blocks, to release people from one
    /// at its door, and to find the keep for homeless ground-sleeping),
    /// Zones (to avoid stockpile cells) and (R23) LooseItems (to drop a
    /// refused delivery and to pick loose items back up as fair-game
    /// hauling work or hungry food).
    /// </summary>
    public sealed class PeopleModule : IModule, ISaveableModule
    {
        public const string ModuleId = "module.people";
        public const string PersonUnitContentId = "unit.person";

        public const string FounderCountSettingId = "setting.people.founder_count";
        public const string FounderAgeMinSettingId = "setting.people.founder_age_min";
        public const string FounderAgeMaxSettingId = "setting.people.founder_age_max";
        public const string FounderCoreTradeMinSettingId = "setting.people.founder_core_trade_min";
        public const string FounderCoreTradeMaxSettingId = "setting.people.founder_core_trade_max";
        public const string FounderSpecialtyMinSettingId = "setting.people.founder_specialty_min";
        public const string FounderSpecialtyMaxSettingId = "setting.people.founder_specialty_max";
        public const string FounderOtherSkillMinSettingId = "setting.people.founder_other_skill_min";
        public const string FounderOtherSkillMaxSettingId = "setting.people.founder_other_skill_max";
        public const string FounderAttributeMinSettingId = "setting.people.founder_attribute_min";
        public const string FounderAttributeMaxSettingId = "setting.people.founder_attribute_max";
        public const string MonarchAgeMinSettingId = "setting.people.monarch_age_min";
        public const string MonarchAgeMaxSettingId = "setting.people.monarch_age_max";
        public const string MonarchLeadershipSpeechMinSettingId = "setting.people.monarch_leadership_speech_min";
        public const string MonarchLeadershipSpeechMaxSettingId = "setting.people.monarch_leadership_speech_max";
        public const string MonarchOtherSkillMinSettingId = "setting.people.monarch_other_skill_min";
        public const string MonarchOtherSkillMaxSettingId = "setting.people.monarch_other_skill_max";
        public const string MonarchAttributeMinSettingId = "setting.people.monarch_attribute_min";
        public const string MonarchAttributeMaxSettingId = "setting.people.monarch_attribute_max";

        /// <summary>R16: how many regular people ("Commoner" role) appear just outside the keep at founding (placeholder).</summary>
        public const string CommonerCountSettingId = "setting.people.commoner_count";

        public const string CommonerSkillMinSettingId = "setting.people.commoner_skill_min";
        public const string CommonerSkillMaxSettingId = "setting.people.commoner_skill_max";
        public const string CommonerTradeSkillMinSettingId = "setting.people.commoner_trade_skill_min";
        public const string CommonerTradeSkillMaxSettingId = "setting.people.commoner_trade_skill_max";
        public const string CommonerAttributeMinSettingId = "setting.people.commoner_attribute_min";
        public const string CommonerAttributeMaxSettingId = "setting.people.commoner_attribute_max";
        public const string CommonerAgeMinSettingId = "setting.people.commoner_age_min";
        public const string CommonerAgeMaxSettingId = "setting.people.commoner_age_max";

        /// <summary>R16: a Commoner's starting wallet, in whole copper (placeholder) - converted to tenth-copper when rolled.</summary>
        public const string CommonerWalletMinCopperSettingId = "setting.people.commoner_wallet_min_copper";

        public const string CommonerWalletMaxCopperSettingId = "setting.people.commoner_wallet_max_copper";

        /// <summary>R10: how fast a person walks, in meters per real second at 1x game speed (TEMPORARY placeholder).</summary>
        public const string WalkSpeedMpsSettingId = "setting.people.walk_speed_mps";

        /// <summary>R10: the most a single path search will cover, in meters (TEMPORARY placeholder).</summary>
        public const string PathfindingMaxDistanceMetersSettingId = "setting.people.pathfinding_max_distance_meters";

        /// <summary>R10: the shortest an idle person's wait can roll, in real seconds at 1x (TEMPORARY placeholder).</summary>
        public const string IdleWaitMinSecondsSettingId = "setting.people.idle_wait_min_seconds";

        /// <summary>R10: the longest an idle person's wait can roll, in real seconds at 1x (TEMPORARY placeholder).</summary>
        public const string IdleWaitMaxSecondsSettingId = "setting.people.idle_wait_max_seconds";

        /// <summary>R10: how far an idle person may wander on their own, in meters (TEMPORARY placeholder).</summary>
        public const string IdleWanderRadiusMetersSettingId = "setting.people.idle_wander_radius_meters";

        /// <summary>R10: how many of a person's most recent finished actions are kept for the info window (TEMPORARY placeholder).</summary>
        public const string ActionHistoryCountSettingId = "setting.people.action_history_count";

        /// <summary>R11: the shortest the wait between two people leaving the keep can roll, in real seconds at 1x (TEMPORARY placeholder).</summary>
        public const string KeepExitIntervalMinSecondsSettingId = "setting.people.keep_exit_interval_min_seconds";

        /// <summary>R11: the longest the wait between two people leaving the keep can roll, in real seconds at 1x (TEMPORARY placeholder).</summary>
        public const string KeepExitIntervalMaxSecondsSettingId = "setting.people.keep_exit_interval_max_seconds";

        /// <summary>R13: how many game days it takes a full person's hunger to drain to zero (TEMPORARY placeholder).</summary>
        public const string HungerDrainDaysSettingId = "setting.people.hunger_drain_days";

        /// <summary>R13: below this hunger value, a person goes to eat at the next action boundary (TEMPORARY placeholder).</summary>
        public const string HungerEatThresholdSettingId = "setting.people.hunger_eat_threshold";

        /// <summary>R13: how long eating one grub from a stockpile or home stash takes, in game minutes (TEMPORARY placeholder).</summary>
        public const string EatingDurationMinutesSettingId = "setting.people.eating_duration_minutes";

        /// <summary>R13: the home stash grub count below which a person tops it up after eating at a mound (TEMPORARY placeholder).</summary>
        public const string HomeStashMinimumGrubsSettingId = "setting.people.home_stash_minimum_grubs";

        /// <summary>R13: about how many game years of full-time work it takes to go from skill 1 to the cap (TEMPORARY placeholder).</summary>
        public const string SkillYearsToMasterSettingId = "setting.people.skill_years_to_master";

        /// <summary>R13: how many game hours a day counts as "full-time work" for the experience curve (TEMPORARY placeholder).</summary>
        public const string SkillWorkHoursPerDaySettingId = "setting.people.skill_work_hours_per_day";

        /// <summary>R13: how many times longer each skill level takes than the one before it (TEMPORARY placeholder).</summary>
        public const string SkillLevelGrowthFactorSettingId = "setting.people.skill_level_growth_factor";

        /// <summary>R13: how many kinds of work each person rolls as liked at creation (TEMPORARY placeholder).</summary>
        public const string LikedWorkCountSettingId = "setting.people.liked_work_count";

        /// <summary>R13: how many kinds of work each person rolls as disliked at creation (TEMPORARY placeholder).</summary>
        public const string DislikedWorkCountSettingId = "setting.people.disliked_work_count";

        /// <summary>R13: how many times more likely liked work is chosen over an unrated kind (TEMPORARY placeholder).</summary>
        public const string LikedWorkChoiceWeightSettingId = "setting.people.liked_work_choice_weight";

        /// <summary>R13: how many times as likely disliked work is chosen, compared to an unrated kind (TEMPORARY placeholder).</summary>
        public const string DislikedWorkChoiceWeightSettingId = "setting.people.disliked_work_choice_weight";

        /// <summary>R13: how much faster (fraction) experience builds in liked work (TEMPORARY placeholder).</summary>
        public const string LikedWorkExperienceBonusSettingId = "setting.people.liked_work_experience_bonus";

        /// <summary>R13b: the shortest a person waits, after finding no free spot at a resource or a stockpile, before trying again (TEMPORARY placeholder).</summary>
        public const string SpotWaitMinSecondsSettingId = "setting.people.spot_wait_min_seconds";

        /// <summary>R13b: the longest a person waits, after finding no free spot at a resource or a stockpile, before trying again (TEMPORARY placeholder).</summary>
        public const string SpotWaitMaxSecondsSettingId = "setting.people.spot_wait_max_seconds";

        /// <summary>R13b: debug - logs each person's goal, chosen target (and why) and any failure reason every time they decide their next action. On by default in the Editor.</summary>
        public const string LogDecisionsSettingId = "setting.people.log_decisions";

        /// <summary>R17: how many game days it takes a full person's thirst to drain to zero (TEMPORARY placeholder).</summary>
        public const string ThirstDrainDaysSettingId = "setting.people.thirst_drain_days";

        /// <summary>R17: below this thirst value, a person goes to drink at the next action boundary (TEMPORARY placeholder).</summary>
        public const string ThirstDrinkThresholdSettingId = "setting.people.thirst_drink_threshold";

        /// <summary>R17: how long drinking at a pond's edge takes, in game minutes (TEMPORARY placeholder).</summary>
        public const string DrinkingDurationMinutesSettingId = "setting.people.drinking_duration_minutes";

        /// <summary>R17: the "Make everyone thirsty" cheat sets every thirst meter to this value (TEMPORARY placeholder).</summary>
        public const string MakeEveryoneThirstyMeterSettingId = "setting.people.make_everyone_thirsty_meter";

        /// <summary>R17: owned by ponds_settings.json, not by the Ponds module - People reads it for pathfinding cost.</summary>
        public const string PondPathCostMultiplierSettingId = "setting.ponds.path_cost_multiplier";

        /// <summary>R29: owned by time_settings.json, not by any module - every "real seconds at 1x" placeholder in this module converts to ticks through this, the same 1x speed the presentation layer's tick rate uses.</summary>
        private const string Speed1GameMinutesPerRealSecondSettingId = "setting.time.speed_1x_game_minutes_per_real_second";

        private const string RollsStreamName = "people.rolls";
        private const string ActionsStreamName = "people.actions";
        private const string ActionSystemId = "people.actions";

        /// <summary>R14: posted whenever a person digs, carries or eats an item - feeds the discovery system.</summary>
        private const string ItemHeldEventId = "event.people.item_held";

        /// <summary>R14: posted whenever a person finishes harvesting from a resource - feeds the discovery system.</summary>
        private const string ResourceHarvestedEventId = "event.people.resource_harvested";

        /// <summary>R14: posted whenever a person starts a new action - feeds the discovery system.</summary>
        private const string ActionPerformedEventId = "event.people.action_performed";

        /// <summary>The six skills every founder (and the Advisor) is good at by design - not a setting, the design names these specific skills.</summary>
        private static readonly HashSet<string> CoreTradeSkillIds = new HashSet<string>
        {
            "skill.logging", "skill.quarrying", "skill.farming", "skill.foraging", "skill.hauling", "skill.construction"
        };

        private const string LeadershipSkillId = "skill.leadership";
        private const string SpeechSkillId = "skill.speech";

        /// <summary>R13: the one skill digging grubs builds, for food or for stockpile work - not a setting, the design names this specific skill. R27: public so JobsModule can check it against DislikedSkillIds/LikedSkillIds without this module knowing Jobs exists.</summary>
        public const string ForagingSkillId = "skill.foraging";

        /// <summary>R23: the skill picking up and hauling a loose item builds - not a setting, the design names this specific skill. R27: public, see ForagingSkillId.</summary>
        public const string HaulingSkillId = "skill.hauling";

        /// <summary>R26: the skill scouting builds - not a setting, the design names this specific skill. R27: public, see ForagingSkillId.</summary>
        public const string ScoutingSkillId = "skill.scouting";

        /// <summary>R28: the skill building a construction site builds - not a setting, the design names this specific skill. Public, see ForagingSkillId.</summary>
        public const string ConstructionSkillId = "skill.construction";

        /// <summary>R23: how far (in meters) a loose item may be from a person for fair-game work to consider it (TEMPORARY placeholder).</summary>
        public const string LooseItemHaulReachMetersSettingId = "setting.people.loose_item_haul_reach_meters";

        /// <summary>R23: how long picking up a loose item takes at skill 1, in game minutes (TEMPORARY placeholder).</summary>
        public const string HaulingPickupTimeUnskilledMinutesSettingId = "setting.people.hauling_pickup_time_unskilled_minutes";

        /// <summary>R23: how long picking up a loose item takes at the midpoint skill level, in game minutes (TEMPORARY placeholder).</summary>
        public const string HaulingPickupTimeSkilledMinutesSettingId = "setting.people.hauling_pickup_time_skilled_minutes";

        /// <summary>R23: how long picking up a loose item takes at skill 20, in game minutes (TEMPORARY placeholder).</summary>
        public const string HaulingPickupTimeMasterMinutesSettingId = "setting.people.hauling_pickup_time_master_minutes";

        /// <summary>R25: the chance, rolled once per person at creation, of being a Night owl instead of Day (TEMPORARY placeholder).</summary>
        public const string NightOwlChanceSettingId = "setting.people.night_owl_chance";

        /// <summary>R25: the chance, rolled once per person at creation, of preferring to own rather than rent a home (TEMPORARY placeholder).</summary>
        public const string OwnPreferenceChanceSettingId = "setting.people.own_preference_chance";

        /// <summary>R25: the chance, rolled once per person at creation, of being a rough sleeper (TEMPORARY placeholder).</summary>
        public const string RoughSleeperChanceSettingId = "setting.people.rough_sleeper_chance";

        /// <summary>R25: every person's starting comfort meter value (TEMPORARY placeholder).</summary>
        public const string StartingComfortSettingId = "setting.people.starting_comfort";

        /// <summary>R25: how many game days it takes a full person's energy meter to drain to zero while awake (TEMPORARY placeholder).</summary>
        public const string EnergyDrainDaysSettingId = "setting.people.energy_drain_days";

        /// <summary>R25: the hour (0-23) a Day-preference person's sleep window starts (TEMPORARY placeholder).</summary>
        public const string DaySleepStartHourSettingId = "setting.people.day_sleep_start_hour";

        /// <summary>R25: the hour (0-23) a Day-preference person's sleep window ends - their wake time (TEMPORARY placeholder).</summary>
        public const string DaySleepEndHourSettingId = "setting.people.day_sleep_end_hour";

        /// <summary>R25: the hour (0-23) a Night owl's sleep window starts (TEMPORARY placeholder).</summary>
        public const string NightOwlSleepStartHourSettingId = "setting.people.night_owl_sleep_start_hour";

        /// <summary>R25: the hour (0-23) a Night owl's sleep window ends - their wake time (TEMPORARY placeholder).</summary>
        public const string NightOwlSleepEndHourSettingId = "setting.people.night_owl_sleep_end_hour";

        /// <summary>R25: during a person's own sleep hours, they go to sleep once energy drops below this value (TEMPORARY placeholder).</summary>
        public const string EnergySleepThresholdInHoursSettingId = "setting.people.energy_sleep_threshold_in_hours";

        /// <summary>R25: outside a person's own sleep hours, they go to sleep once energy drops below this value (TEMPORARY placeholder).</summary>
        public const string EnergySleepThresholdOutHoursSettingId = "setting.people.energy_sleep_threshold_out_hours";

        /// <summary>R25: how many game hours a full sleep (empty to full energy) takes at a home; ground sleep restores at half this rate (TEMPORARY placeholder).</summary>
        public const string FullSleepHoursSettingId = "setting.people.full_sleep_hours";

        /// <summary>R25: a homeless person sleeps on a free, non-stockpile cell within this many meters of the keep (TEMPORARY placeholder).</summary>
        public const string GroundSleepRadiusMetersSettingId = "setting.people.ground_sleep_radius_meters";

        /// <summary>R25: for a homeless person with home want 100, how many game days comfort takes to drain from full to zero; scales down linearly with a lower home want (TEMPORARY placeholder).</summary>
        public const string ComfortDrainDaysAtMaxHomeWantSettingId = "setting.people.comfort_drain_days_at_max_home_want";

        /// <summary>R25: comfort lost per ground sleep, unless the sleeper is a rough sleeper (TEMPORARY placeholder).</summary>
        public const string GroundSleepComfortCostSettingId = "setting.people.ground_sleep_comfort_cost";

        /// <summary>R25: comfort gained per home sleep (TEMPORARY placeholder).</summary>
        public const string HomeSleepComfortGainSettingId = "setting.people.home_sleep_comfort_gain";

        /// <summary>R25: below this comfort value, timed work takes longer (TEMPORARY placeholder).</summary>
        public const string ComfortWorkSlowdownThresholdSettingId = "setting.people.comfort_work_slowdown_threshold";

        /// <summary>R25: below the work slowdown threshold, timed work takes this many times as long (TEMPORARY placeholder).</summary>
        public const string ComfortWorkSlowdownMultiplierSettingId = "setting.people.comfort_work_slowdown_multiplier";

        /// <summary>R25: the "Make everyone tired" cheat sets every energy meter to this value (TEMPORARY placeholder).</summary>
        public const string MakeEveryoneTiredMeterSettingId = "setting.people.make_everyone_tired_meter";

        /// <summary>R25: the "Set everyone's comfort to 20" cheat sets every comfort meter to this value (TEMPORARY placeholder).</summary>
        public const string MakeEveryoneLowComfortMeterSettingId = "setting.people.make_everyone_low_comfort_meter";

        /// <summary>R26: the chance, rolled once per person (never the Monarch) at creation, of having the adventure ambition (TEMPORARY placeholder).</summary>
        public const string AdventureAmbitionChanceSettingId = "setting.people.adventure_ambition_chance";

        /// <summary>R28: the chance, rolled once per person (never the Monarch) at creation, of having the construction interest needed to qualify for the Builder job (TEMPORARY placeholder).</summary>
        public const string ConstructionInterestChanceSettingId = "setting.people.construction_interest_chance";

        /// <summary>R28: how much Unskilled-equivalent work one finished Build chunk is worth (TEMPORARY placeholder).</summary>
        public const string WorkChunkMinutesSettingId = "setting.construction.work_chunk_minutes";

        /// <summary>R26: a scout keeps scouting as long as some resource type within this many meters of the keep hasn't been found yet (TEMPORARY placeholder).</summary>
        public const string ScoutRangeMetersSettingId = "setting.people.scout_range_meters";

        /// <summary>R26: coming within this many meters of a not-yet-found resource type finds it (TEMPORARY placeholder).</summary>
        public const string ScoutFoundRadiusMetersSettingId = "setting.people.scout_found_radius_meters";

        /// <summary>R26: each full loop around the keep, a scout's search radius grows by this many meters (TEMPORARY placeholder).</summary>
        public const string ScoutLoopStepMetersSettingId = "setting.people.scout_loop_step_meters";

        /// <summary>R26: how many degrees a scout's search sweeps forward, at its current loop radius, between one walk leg and the next (TEMPORARY placeholder).</summary>
        public const string ScoutLoopAngleStepDegreesSettingId = "setting.people.scout_loop_angle_step_degrees";

        /// <summary>R27a: a walk covering no distance at all for this many real seconds is dropped - the person waits for a spot to free up and re-decides instead of standing still forever (TEMPORARY placeholder).</summary>
        public const string WalkStuckSecondsSettingId = "setting.people.walk_stuck_seconds";

        /// <summary>R27a: a homeless person never sleeps within this many cells of any stockpile, on top of never sleeping inside one (TEMPORARY placeholder).</summary>
        public const string GroundSleepStockpileBufferCellsSettingId = "setting.people.ground_sleep_stockpile_buffer_cells";

        /// <summary>R27a: the "List stuck people" cheat flags anyone whose walk has covered no distance for this many real seconds (TEMPORARY placeholder).</summary>
        public const string StuckCheatSecondsSettingId = "setting.people.stuck_cheat_seconds";

        /// <summary>R13: the one resource kind hunger and foraging dig from, for now - not a setting, the design names grubs and grub mounds specifically.</summary>
        private const string GrubMoundResourceId = "resource.grub_mound";

        /// <summary>R15: the two resources sticks and rocks are gathered nearby - not settings, the design names these specific resources.</summary>
        private const string TreeResourceId = "resource.tree";

        private const string StoneResourceId = "resource.stone";

        private static readonly string[] GatherableResourceIds = { TreeResourceId, StoneResourceId };

        /// <summary>R15: how much copper the crown treasury starts a new game with (placeholder).</summary>
        public const string CrownStartingTreasuryCopperSettingId = "setting.people.crown_starting_treasury_copper";

        /// <summary>R13: skills stop here - a fixed design fact (not itself a placeholder), matching the existing 1-20 roll ranges.</summary>
        private const int MaxSkillLevel = 20;

        /// <summary>R13: hunger's own maximum - a full person.</summary>
        private const double FullHunger = 100.0;

        /// <summary>R17: thirst's own maximum - a fully-watered person.</summary>
        private const double FullThirst = 100.0;

        /// <summary>R25: energy's own maximum - a fully rested person.</summary>
        private const double FullEnergy = 100.0;

        /// <summary>R25: comfort's own maximum.</summary>
        private const double FullComfort = 100.0;

        /// <summary>R25: old saves roll time preference, home want, own/rent and rough sleeper on load from this stream, kept separate from RollsStreamName (used only at founding) purely for isolation.</summary>
        private const string LegacyHomeRollsStreamName = "people.legacy_home_rolls";

        /// <summary>R26: old saves roll the adventure ambition on load from this stream, kept separate from every other stream purely for isolation.</summary>
        private const string LegacyAdventureAmbitionStreamName = "people.legacy_adventure_ambition";

        /// <summary>R26: the adventure ambition is rolled at creation from this own dedicated stream, not RollsStreamName - adding it must never shift the sequence every earlier roll (identity, skills, R25 traits) already depends on for determinism.</summary>
        private const string AdventureAmbitionStreamName = "people.adventure_ambition";

        /// <summary>R28: old saves roll the construction interest on load from this stream, kept separate from every other stream purely for isolation.</summary>
        private const string LegacyConstructionInterestStreamName = "people.legacy_construction_interest";

        /// <summary>R28: the construction interest is rolled at creation from this own dedicated stream, not RollsStreamName - see AdventureAmbitionStreamName.</summary>
        private const string ConstructionInterestStreamName = "people.construction_interest";

        /// <summary>R17: the one resource kind thirst drinks from - not a setting, the design names ponds specifically.</summary>
        private const string PondResourceId = "resource.pond";

        /// <summary>R17: how many chunk-rings outward to search for the nearest reachable non-dry pond before giving up.</summary>
        private const int PondSearchMaxChunkRadius = 8;

        /// <summary>Placeholder for "a few meters apart" - cells and meters are the same at the default 1 m cell size.</summary>
        private const int FounderSpacingCells = 3;

        private const int MaxSearchRadiusCells = 256;
        private const int WanderTargetAttempts = 20;

        /// <summary>R13: how many chunk-rings outward to search for the nearest grub mound before giving up.</summary>
        private const int MoundSearchMaxChunkRadius = 8;

        /// <summary>R26: how many different loop targets a scout tries (advancing the loop angle/radius each time) before giving up for this decision and waiting a tick to try again.</summary>
        private const int MaxScoutLoopAttempts = 24;

        /// <summary>R26: how many chunk-rings outward of a scout's own position to check for a not-yet-found resource within ScoutFoundRadiusMetersSettingId - always small, since that radius is itself small next to a chunk.</summary>
        private const int ScoutFoundSearchChunkRadius = 1;


        private readonly MapModule _mapModule;
        private readonly BuildingsModule _buildingsModule;
        private readonly ZonesModule _zonesModule;
        private readonly PondsModule _pondsModule;
        private readonly LooseItemsModule _looseItemsModule;
        private readonly ResourcesModule _resourcesModule;
        private EntityRegistry _entities;
        private SettingsRegistry _settings;
        private RandomService _randomService;
        private ContentDatabase _content;
        private ModuleContext _context;
        private EntityTable<PersonState> _people;

        /// <summary>The one cell each reserving person currently holds - their standing cell while Idle, or the cell they're walking to while Walk. People waiting InsideBuilding hold none. Rebuilt from each person's own ReservedCell on load.</summary>
        private readonly Dictionary<CellCoord, EntityId> _reservedCells = new Dictionary<CellCoord, EntityId>();

        /// <summary>R13b: each home building's own shared stash, by item content Id - for now, every founder's home is the keep, so everyone shares one pantry.</summary>
        private readonly Dictionary<EntityId, Dictionary<string, int>> _homeStashesByBuilding = new Dictionary<EntityId, Dictionary<string, int>>();

        private static readonly Dictionary<string, int> EmptyHomeStash = new Dictionary<string, int>();

        /// <summary>R11: the tick the next person waiting inside a building should try to come out. Meaningless (and never checked) while nobody is inside.</summary>
        private long _nextExitTick;

        /// <summary>R15: the crown treasury's current balance, in tenths of a copper (see PersonState.WalletTenthCopper for why).</summary>
        private int _treasuryTenthCopper;

        /// <summary>R13b: where LogDecision sends its lines, set by the presentation layer; null (the default) means decisions are never logged, regardless of the setting.</summary>
        private Action<string> _decisionLogSink;

        public PeopleModule(MapModule mapModule, BuildingsModule buildingsModule, ZonesModule zonesModule, PondsModule pondsModule, LooseItemsModule looseItemsModule, ResourcesModule resourcesModule)
        {
            _mapModule = mapModule ?? throw new ArgumentNullException(nameof(mapModule));
            _buildingsModule = buildingsModule ?? throw new ArgumentNullException(nameof(buildingsModule));
            _zonesModule = zonesModule ?? throw new ArgumentNullException(nameof(zonesModule));
            _pondsModule = pondsModule ?? throw new ArgumentNullException(nameof(pondsModule));
            _looseItemsModule = looseItemsModule ?? throw new ArgumentNullException(nameof(looseItemsModule));
            _resourcesModule = resourcesModule ?? throw new ArgumentNullException(nameof(resourcesModule));
        }

        public string Id => ModuleId;
        public int Version => 1;
        public IReadOnlyList<string> Dependencies { get; } = new[] { MapModule.ModuleId, BuildingsModule.ModuleId, ZonesModule.ModuleId, PondsModule.ModuleId, LooseItemsModule.ModuleId, ResourcesModule.ModuleId };
        public int SectionVersion => 14;

        /// <summary>Every current person's Id and state, in ascending entity index order.</summary>
        public IEnumerable<KeyValuePair<EntityId, PersonState>> People => _people.Rows();

        public bool TryGetPerson(EntityId id, out PersonState person) => _people.TryGet(id, out person);

        /// <summary>R13b: where to send each logged decision line (see LogDecisionsSettingId); set by the presentation layer, which decides how (or whether) to show it.</summary>
        public void SetDecisionLogSink(Action<string> sink) => _decisionLogSink = sink;

        /// <summary>R13b: a home building's own shared stash (everyone living there draws from, and tops up, the same pantry); empty if nothing has ever been stored there.</summary>
        public IReadOnlyDictionary<string, int> GetHomeStash(EntityId buildingId) =>
            _homeStashesByBuilding.TryGetValue(buildingId, out Dictionary<string, int> stash) ? stash : EmptyHomeStash;

        /// <summary>R13b: adds to a home building's shared stash - public so a future trade/delivery system (and tests) can top it up the same way foraging does.</summary>
        public void DepositIntoHomeStash(EntityId buildingId, string itemContentId, int amount)
        {
            if (amount <= 0 || string.IsNullOrEmpty(itemContentId))
            {
                return;
            }

            if (!_homeStashesByBuilding.TryGetValue(buildingId, out Dictionary<string, int> stash))
            {
                stash = new Dictionary<string, int>();
                _homeStashesByBuilding[buildingId] = stash;
            }

            stash.TryGetValue(itemContentId, out int current);
            stash[itemContentId] = current + amount;
        }

        private void RemoveFromHomeStash(EntityId buildingId, string itemContentId, int amount)
        {
            if (!_homeStashesByBuilding.TryGetValue(buildingId, out Dictionary<string, int> stash) || !stash.TryGetValue(itemContentId, out int current))
            {
                return;
            }

            int remaining = Math.Max(0, current - amount);
            if (remaining <= 0)
            {
                stash.Remove(itemContentId);
            }
            else
            {
                stash[itemContentId] = remaining;
            }
        }

        private int HomeStashGrubCount(PersonState person)
        {
            if (!person.HomeBuildingId.HasValue)
            {
                return 0;
            }

            IReadOnlyDictionary<string, int> stash = GetHomeStash(person.HomeBuildingId.Value);
            return stash.TryGetValue(GrubItemId(), out int count) ? count : 0;
        }

        /// <summary>R13b: logs name, goal, the chosen target (and why) or a failure reason - a no-op unless both a sink is wired up and LogDecisionsSettingId is on.</summary>
        private void LogDecision(PersonState person, string message)
        {
            if (_decisionLogSink == null || _settings.Get(LogDecisionsSettingId) == 0)
            {
                return;
            }

            _decisionLogSink($"{person.Name} ({person.Goal}): {message}");
        }

        /// <summary>R14: a person now holds (dug, carries, or is eating) this item - feeds the discovery system.</summary>
        private void PostItemHeld(string itemContentId)
        {
            _context.Events.Post(ItemHeldEventId, _context.CurrentTick, new EventData().SetString("contentId", itemContentId));
        }

        /// <summary>R14: a person just finished harvesting from this resource - feeds the discovery system.</summary>
        private void PostResourceHarvested(string resourceContentId)
        {
            _context.Events.Post(ResourceHarvestedEventId, _context.CurrentTick, new EventData().SetString("contentId", resourceContentId));
        }

        /// <summary>R14: a person just started a new action of this kind - feeds the discovery system. Any new ActionKind only needs a mapping here and a matching action_definition entry in data; the discovery system itself never changes.</summary>
        private void PostActionPerformed(ActionKind kind)
        {
            _context.Events.Post(ActionPerformedEventId, _context.CurrentTick, new EventData().SetString("contentId", ActionContentId(kind)));
        }

        private static string ActionContentId(ActionKind kind)
        {
            switch (kind)
            {
                case ActionKind.Idle: return "action.idle";
                case ActionKind.Walk: return "action.walk";
                case ActionKind.InsideBuilding: return "action.inside_building";
                case ActionKind.Eating: return "action.eating";
                case ActionKind.Digging: return "action.digging";
                case ActionKind.Gathering: return "action.gathering";
                case ActionKind.Drinking: return "action.drinking";
                case ActionKind.Sleeping: return "action.sleeping";
                case ActionKind.SleepingInside: return "action.sleeping";
                case ActionKind.Build: return "action.build";
                default: return "action.unknown";
            }
        }

        /// <summary>R13: the live hunger-eat-threshold value, for the info window's hunger bar color.</summary>
        public double HungerEatThreshold => _settings.Get(HungerEatThresholdSettingId);

        /// <summary>R17: the live thirst-drink-threshold value, for the info window's thirst bar color.</summary>
        public double ThirstDrinkThreshold => _settings.Get(ThirstDrinkThresholdSettingId);

        /// <summary>R25: the live (outside-sleep-hours) energy-sleep-threshold value, for the info window's energy bar color - the lower of the two thresholds, used as a simple approximation since the real one depends on time of day and preference.</summary>
        public double EnergySleepThresholdOutHours => _settings.Get(EnergySleepThresholdOutHoursSettingId);

        /// <summary>R25: the live comfort-work-slowdown-threshold value, for the info window's comfort bar color.</summary>
        public double ComfortWorkSlowdownThreshold => _settings.Get(ComfortWorkSlowdownThresholdSettingId);

        /// <summary>R17: the "Make everyone thirsty" cheat - sets every current person's thirst to the placeholder value, immediately.</summary>
        public void MakeEveryoneThirsty()
        {
            double meter = _settings.Get(MakeEveryoneThirstyMeterSettingId);
            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                row.Value.Thirst = meter;
            }
        }

        /// <summary>R25: the "Make everyone tired" cheat - sets every current person's energy to the placeholder value, immediately.</summary>
        public void MakeEveryoneTired()
        {
            double meter = _settings.Get(MakeEveryoneTiredMeterSettingId);
            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                row.Value.Energy = meter;
            }
        }

        /// <summary>R25: the "Set everyone's comfort to 20" cheat - sets every current person's comfort to the placeholder value, immediately.</summary>
        public void MakeEveryoneLowComfort()
        {
            double meter = _settings.Get(MakeEveryoneLowComfortMeterSettingId);
            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                row.Value.Comfort = meter;
            }
        }

        /// <summary>R27a debug: lists everyone whose walk has covered no distance for at least setting.people.stuck_cheat_seconds real seconds, with who or what blocks their target cell - lets the hand-tester confirm nobody is wedged, and watch for a regression of this bug class. Reuses the same WalkStuckSinceTick tracking the in-sim safety net (ProcessPersonAction) watches at its own, shorter, threshold - so in a healthy game this almost always reports nobody, since that safety net already drops a walk long before this cheat's threshold.</summary>
        public string ListStuckPeopleReport()
        {
            long tick = _context.CurrentTick;
            long thresholdTicks = RealSecondsToTicksAt1x(_settings.Get(StuckCheatSecondsSettingId));

            var lines = new List<string>();
            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                PersonState person = row.Value;
                if (!person.WalkStuckSinceTick.HasValue || tick - person.WalkStuckSinceTick.Value < thresholdTicks
                    || person.CurrentAction.Kind != ActionKind.Walk)
                {
                    continue;
                }

                PersonAction action = person.CurrentAction;
                CellCoord targetCell = action.TargetCell;
                string blocker = DescribeWhatBlocksCell(targetCell, row.Key);
                lines.Add($"{person.Name}: {action.Kind}, \"{action.Thought}\", target {targetCell}, blocked by {blocker}.");
            }

            return lines.Count == 0 ? "Nobody is stuck." : string.Join("\n", lines);
        }

        /// <summary>R27a debug: who or what currently occupies cell, for ListStuckPeopleReport - another person's name, "a building", "the terrain", or a note that it's actually free (a slow-progress case unrelated to occupancy, e.g. a misconfigured walk speed).</summary>
        private string DescribeWhatBlocksCell(CellCoord cell, EntityId selfId)
        {
            if (_reservedCells.TryGetValue(cell, out EntityId owner) && owner != selfId)
            {
                return _people.TryGet(owner, out PersonState blocker) ? blocker.Name : $"person {owner}";
            }

            if (_buildingsModule.IsCellBlocked(cell))
            {
                return "a building";
            }

            if (!_mapModule.IsCellFree(cell))
            {
                return "the terrain";
            }

            return "nothing - it's actually free";
        }

        /// <summary>R27: who currently holds the Scout/Hauler/Forager job - set by ModuleCatalog once JobsModule exists, so this module never references Jobs by name. Null (the default, used by isolated tests that build PeopleModule without Jobs) falls back to the old R26 ambition/stand-in rule for Scout, and to "nobody" for Hauler/Forager.</summary>
        public Func<EntityId, bool> ScoutJobHolderPredicate { get; set; }
        public Func<EntityId, bool> HaulerJobHolderPredicate { get; set; }
        public Func<EntityId, bool> ForagerJobHolderPredicate { get; set; }

        /// <summary>R27: the Forager priority list (rank order), for a Forager job holder to choose what to gather next.</summary>
        public Func<IReadOnlyList<string>> ForagerPriorityItemsProvider { get; set; }

        /// <summary>R28: who currently holds the Builder job - set by ModuleCatalog once JobsModule exists, same pattern as the other job-holder predicates.</summary>
        public Func<EntityId, bool> BuilderJobHolderPredicate { get; set; }

        /// <summary>R28: set by ModuleCatalog to ConstructionModule's TryGetOrAssignBuilderSite - finds (or keeps) a site for this Builder to work, up to its own per-site cap; null if none needs one right now.</summary>
        public Func<EntityId, EntityId?> BuilderWorkSiteProvider { get; set; }

        /// <summary>R28: set by ModuleCatalog - a site's footprint (min cell, width, depth), so People can find a free cell next to it for a Builder to stand on or a Hauler to deliver from. Null once the site no longer exists.</summary>
        public Func<EntityId, (CellCoord MinCell, int Width, int Depth)?> ConstructionSiteFootprintProvider { get; set; }

        /// <summary>R28: set by ModuleCatalog - a site's building type's work hours at each skill tier (Unskilled, Skilled, Master), for StartBuildingAction's skill blend. Null once the site no longer exists.</summary>
        public Func<EntityId, (double Unskilled, double Skilled, double Master)?> ConstructionWorkHoursProvider { get; set; }

        /// <summary>R28: set by ModuleCatalog - every outstanding (site, item) delivery need, oldest site first, for a Hauler's dispatch search.</summary>
        public Func<IReadOnlyList<ConstructionDeliveryNeed>> ConstructionDeliveryNeedsProvider { get; set; }

        /// <summary>R28: set by ModuleCatalog - called once a Build action chunk finishes, with the site and how many Unskilled-equivalent minutes of work to apply (Construction itself decides whether the current stage can actually use it right now).</summary>
        public Action<EntityId, double> ConstructionWorkCompletedHandler { get; set; }

        /// <summary>R28: set by ModuleCatalog - called the moment a Hauler delivers a carried item to a site (site, item, amount).</summary>
        public Action<EntityId, string, int> ConstructionMaterialDeliveredHandler { get; set; }

        /// <summary>R28: set by ModuleCatalog - called when a Builder stops working a site for any reason other than the site itself finishing, so Construction can free up the slot.</summary>
        public Action<EntityId> ConstructionBuilderStoppedHandler { get; set; }

        /// <summary>R27: lets another module (Jobs) leave a short note on someone's personal log, the same way skill-ups and deliveries do.</summary>
        public void AddPersonNote(EntityId personId, string text, long tick)
        {
            if (TryGetPerson(personId, out PersonState person))
            {
                PushNote(person, text, tick);
            }
        }

        /// <summary>R15: the crown treasury's current balance, in tenths of a copper - for the HUD.</summary>
        public int TreasuryTenthCopper => _treasuryTenthCopper;

        /// <summary>R15b: the Treasury cheat (and tests) set the treasury directly; never allowed below zero.</summary>
        public void SetTreasuryTenthCopper(int tenthCopper) => _treasuryTenthCopper = Math.Max(0, tenthCopper);

        /// <summary>R15: formats a tenth-copper amount the way the HUD, info window and payment notes show it - a whole number of copper when it divides exactly, one decimal place otherwise (so a lone 0.2 copper stick never silently rounds to "0 copper").</summary>
        public static string FormatTenthCopper(int tenthCopper)
        {
            return tenthCopper % 10 == 0 ? $"{tenthCopper / 10} copper" : $"{tenthCopper / 10.0:0.#} copper";
        }

        /// <summary>R13: this skill's current accumulated hours toward its next level, and how many hours that level needs - for the info window's progress bar. (0, 0) once the skill is already at the cap.</summary>
        public (double AccumulatedHours, double HoursNeeded) GetSkillProgress(PersonState person, string skillId)
        {
            int level = person.Skills.TryGetValue(skillId, out int lvl) ? lvl : 1;
            if (level >= MaxSkillLevel)
            {
                return (0.0, 0.0);
            }

            double accumulated = person.SkillExperienceHours.TryGetValue(skillId, out double hours) ? hours : 0.0;

            double yearsToMaster = _settings.Get(SkillYearsToMasterSettingId);
            double workHoursPerDay = _settings.Get(SkillWorkHoursPerDaySettingId);
            double growthFactor = _settings.Get(SkillLevelGrowthFactorSettingId);
            double daysPerYear = CalendarConstants.DaysPerMonth * CalendarConstants.MonthsPerYear;
            double baseHours = SkillProgressionMath.BaseHoursForFirstLevel(yearsToMaster, workHoursPerDay, daysPerYear, growthFactor, MaxSkillLevel);
            double hoursNeeded = SkillProgressionMath.HoursForLevel(level, baseHours, growthFactor);

            return (accumulated, hoursNeeded);
        }

        public void Initialize(ModuleContext context)
        {
            _entities = context.Entities;
            _settings = context.Settings;
            _randomService = context.RandomService;
            _content = context.Content;
            _context = context;
            _people = new EntityTable<PersonState>(_entities);

            context.RegisterSystem(new PersonActionSystem(this), interval: 1, offset: 0, order: 0);

            if (!context.IsLoading)
            {
                _treasuryTenthCopper = (int)Math.Round(_settings.Get(CrownStartingTreasuryCopperSettingId) * 10.0);
            }

            // R11: a new game starts with nobody on the map - people exist only once the kingdom is founded (see SpawnFoundersInside), whether this is a new game or a load.
        }

        public void Shutdown()
        {
        }

        /// <summary>Spawns a Founder on the nearest free cell to a world position (the Spawn cheat's "at the camera center"); null if none could be found.</summary>
        public EntityId? TrySpawnPersonNear(double worldX, double worldZ)
        {
            CellCoord center = _mapModule.WorldToCell(worldX, worldZ);
            List<CellCoord> cells = FindFreeCells(center, 1, minSpacingCells: 0);
            if (cells.Count == 0)
            {
                return null;
            }

            SimRandom random = _randomService.GetStream(RollsStreamName);
            PersonState state = RollPerson(random, PersonRole.Founder, cells[0]);
            return SpawnPersonWithState(state, _context.CurrentTick);
        }

        public void RemovePerson(EntityId id)
        {
            if (_people.TryGet(id, out PersonState state))
            {
                _reservedCells.Remove(state.ReservedCell);
                _entities.Destroy(id);
            }
        }

        /// <summary>
        /// R11/R16: founding only. Rolls the Monarch and the founders
        /// (Advisor, then plain Founders), creating them all waiting
        /// inside the given building, not drawn, with the thought
        /// "Waiting to head out." Also rolls the Commoners, who appear
        /// standing just outside on free cells near the door, at the same
        /// moment - they have no home. Starts the keep-exit timer so the
        /// Monarch and founders come out one at a time afterward.
        /// </summary>
        public void SpawnFoundersInside(EntityId buildingId)
        {
            if (!_buildingsModule.TryGetBuilding(buildingId, out BuildingState building))
            {
                return;
            }

            long tick = _context.CurrentTick;
            int founderCount = (int)_settings.Get(FounderCountSettingId);
            int commonerCount = (int)_settings.Get(CommonerCountSettingId);
            SimRandom random = _randomService.GetStream(RollsStreamName);

            // The Monarch (always exactly 1) plus founderCount founders (the first of whom is the Advisor), all waiting inside the keep.
            for (int i = 0; i < founderCount + 1; i++)
            {
                PersonRole role = i == 0 ? PersonRole.Monarch : i == 1 ? PersonRole.Advisor : PersonRole.Founder;
                PersonState state = RollPerson(random, role, building.DoorCell);
                state.ReservedCell = building.DoorCell;
                state.HomeBuildingId = buildingId;
                state.CurrentAction = new PersonAction
                {
                    Kind = ActionKind.InsideBuilding,
                    Thought = "Waiting to head out.",
                    StartTick = tick,
                    BuildingId = buildingId,
                    CurrentTickForProgress = tick
                };

                EntityId id = _entities.Create(EntityKind.Person);
                _people.Add(id, state);
                PostActionPerformed(ActionKind.InsideBuilding);
            }

            // Commoners appear just outside, on free cells near the door, at the same moment - no home, so they skip the keep-exit queue entirely.
            List<CellCoord> outsideCells = FindFreeCells(building.DoorCell, commonerCount, FounderSpacingCells);
            foreach (CellCoord outsideCell in outsideCells)
            {
                PersonState state = RollPerson(random, PersonRole.Commoner, outsideCell);
                SpawnPersonWithState(state, tick);
            }

            RollNextExitTick(tick);
        }

        /// <summary>Every person currently waiting inside the given building, in ascending entity order - for the keep's info window.</summary>
        public IEnumerable<PersonState> GetPeopleInside(EntityId buildingId)
        {
            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                PersonAction action = row.Value.CurrentAction;
                if (action != null && action.Kind == ActionKind.InsideBuilding && action.BuildingId == buildingId)
                {
                    yield return row.Value;
                }
            }
        }

        private EntityId SpawnPersonWithState(PersonState state, long tick)
        {
            EntityId id = _entities.Create(EntityKind.Person);
            _people.Add(id, state);

            CellCoord cell = _mapModule.WorldToCell(state.WorldX, state.WorldZ);
            state.ReservedCell = cell;
            _reservedCells[cell] = id;
            StartIdle(id, state, tick, "Just arrived.");

            return id;
        }

        /// <summary>
        /// Rolls a new person's identity and stats. The Advisor is a
        /// founder and rolls like one (R8) - only the Monarch and (R16)
        /// Commoners use different ranges. Every roll comes from the
        /// given stream, in a fixed order, so the same world seed always
        /// gives the same people.
        /// </summary>
        private PersonState RollPerson(SimRandom random, PersonRole role, CellCoord cell)
        {
            List<SkillDefinition> skills = BuiltInContentTypes.OrderedSkills(_content);
            List<AttributeDefinition> attributes = BuiltInContentTypes.OrderedAttributes(_content);

            PersonSex sex = random.Chance(0.5f) ? PersonSex.Male : PersonSex.Female;
            string name = PickName(random, sex);

            bool isMonarch = role == PersonRole.Monarch;
            bool isCommoner = role == PersonRole.Commoner;

            string ageMinSettingId = isMonarch ? MonarchAgeMinSettingId : isCommoner ? CommonerAgeMinSettingId : FounderAgeMinSettingId;
            string ageMaxSettingId = isMonarch ? MonarchAgeMaxSettingId : isCommoner ? CommonerAgeMaxSettingId : FounderAgeMaxSettingId;
            int ageMin = (int)_settings.Get(ageMinSettingId);
            int ageMax = (int)_settings.Get(ageMaxSettingId);
            int age = random.NextInt(ageMin, ageMax + 1);

            var skillValues = new Dictionary<string, int>();
            var attributeValues = new Dictionary<string, int>();
            string specialtyId = string.Empty;

            if (isMonarch)
            {
                int leadershipSpeechMin = (int)_settings.Get(MonarchLeadershipSpeechMinSettingId);
                int leadershipSpeechMax = (int)_settings.Get(MonarchLeadershipSpeechMaxSettingId);
                int otherMin = (int)_settings.Get(MonarchOtherSkillMinSettingId);
                int otherMax = (int)_settings.Get(MonarchOtherSkillMaxSettingId);

                foreach (SkillDefinition skill in skills)
                {
                    bool isLeadershipOrSpeech = skill.Id == LeadershipSkillId || skill.Id == SpeechSkillId;
                    skillValues[skill.Id] = isLeadershipOrSpeech
                        ? random.NextInt(leadershipSpeechMin, leadershipSpeechMax + 1)
                        : random.NextInt(otherMin, otherMax + 1);
                }

                int attrMin = (int)_settings.Get(MonarchAttributeMinSettingId);
                int attrMax = (int)_settings.Get(MonarchAttributeMaxSettingId);
                foreach (AttributeDefinition attribute in attributes)
                {
                    attributeValues[attribute.Id] = random.NextInt(attrMin, attrMax + 1);
                }
            }
            else if (isCommoner)
            {
                int skillMin = (int)_settings.Get(CommonerSkillMinSettingId);
                int skillMax = (int)_settings.Get(CommonerSkillMaxSettingId);
                int tradeMin = (int)_settings.Get(CommonerTradeSkillMinSettingId);
                int tradeMax = (int)_settings.Get(CommonerTradeSkillMaxSettingId);

                SkillDefinition trade = skills[random.NextInt(0, skills.Count)];
                specialtyId = trade.Id;

                foreach (SkillDefinition skill in skills)
                {
                    skillValues[skill.Id] = skill.Id == specialtyId
                        ? random.NextInt(tradeMin, tradeMax + 1)
                        : random.NextInt(skillMin, skillMax + 1);
                }

                int attrMin = (int)_settings.Get(CommonerAttributeMinSettingId);
                int attrMax = (int)_settings.Get(CommonerAttributeMaxSettingId);
                foreach (AttributeDefinition attribute in attributes)
                {
                    attributeValues[attribute.Id] = random.NextInt(attrMin, attrMax + 1);
                }
            }
            else
            {
                int coreMin = (int)_settings.Get(FounderCoreTradeMinSettingId);
                int coreMax = (int)_settings.Get(FounderCoreTradeMaxSettingId);
                int specialtyMin = (int)_settings.Get(FounderSpecialtyMinSettingId);
                int specialtyMax = (int)_settings.Get(FounderSpecialtyMaxSettingId);
                int otherMin = (int)_settings.Get(FounderOtherSkillMinSettingId);
                int otherMax = (int)_settings.Get(FounderOtherSkillMaxSettingId);

                List<SkillDefinition> nonCoreSkills = skills.Where(s => !CoreTradeSkillIds.Contains(s.Id)).ToList();
                SkillDefinition specialty = nonCoreSkills[random.NextInt(0, nonCoreSkills.Count)];
                specialtyId = specialty.Id;

                foreach (SkillDefinition skill in skills)
                {
                    int value;
                    if (CoreTradeSkillIds.Contains(skill.Id))
                    {
                        value = random.NextInt(coreMin, coreMax + 1);
                    }
                    else if (skill.Id == specialtyId)
                    {
                        value = random.NextInt(specialtyMin, specialtyMax + 1);
                    }
                    else
                    {
                        value = random.NextInt(otherMin, otherMax + 1);
                    }

                    skillValues[skill.Id] = value;
                }

                int attrMin = (int)_settings.Get(FounderAttributeMinSettingId);
                int attrMax = (int)_settings.Get(FounderAttributeMaxSettingId);
                foreach (AttributeDefinition attribute in attributes)
                {
                    attributeValues[attribute.Id] = random.NextInt(attrMin, attrMax + 1);
                }
            }

            double cellSize = _mapModule.CellSizeMeters;
            double worldX = (cell.X + 0.5) * cellSize;
            double worldZ = (cell.Z + 0.5) * cellSize;

            var state = new PersonState(PersonUnitContentId, worldX, worldZ, name, sex, age, role, specialtyId, skillValues, attributeValues);

            (List<string> likes, List<string> dislikes) = RollLikesAndDislikes(random, skills);
            state.LikedSkillIds.AddRange(likes);
            state.DislikedSkillIds.AddRange(dislikes);

            RollHomeAndSleepTraits(random, state);
            state.Energy = ComputeStartingEnergy(state, _context.CurrentTick);
            state.Comfort = _settings.Get(StartingComfortSettingId);

            if (isCommoner)
            {
                int walletMin = (int)_settings.Get(CommonerWalletMinCopperSettingId);
                int walletMax = (int)_settings.Get(CommonerWalletMaxCopperSettingId);
                state.WalletTenthCopper = random.NextInt(walletMin, walletMax + 1) * 10;
            }

            // R26: never for the Monarch - its own dedicated stream, not the shared one above, so adding this roll never shifts anyone else's (it would, sharing one sequential stream across every person founded together).
            SimRandom adventureRandom = _randomService.GetStream(AdventureAmbitionStreamName);
            state.AdventureAmbition = !isMonarch && adventureRandom.Chance((float)_settings.Get(AdventureAmbitionChanceSettingId));

            // R28: never for the Monarch - its own dedicated stream, same reasoning as AdventureAmbition above.
            SimRandom constructionInterestRandom = _randomService.GetStream(ConstructionInterestStreamName);
            state.ConstructionInterest = !isMonarch && constructionInterestRandom.Chance((float)_settings.Get(ConstructionInterestChanceSettingId));

            return state;
        }

        /// <summary>R13: rolls liked and disliked kinds of work from the full skills list - never the same skill in both, from the same roll stream as the rest of this person's identity.</summary>
        private (List<string> Likes, List<string> Dislikes) RollLikesAndDislikes(SimRandom random, List<SkillDefinition> skills)
        {
            var pool = skills.Select(s => s.Id).ToList();

            int likedCount = Math.Max(0, Math.Min((int)_settings.Get(LikedWorkCountSettingId), pool.Count));
            var likes = new List<string>();
            for (int i = 0; i < likedCount; i++)
            {
                int index = random.NextInt(0, pool.Count);
                likes.Add(pool[index]);
                pool.RemoveAt(index);
            }

            int dislikedCount = Math.Max(0, Math.Min((int)_settings.Get(DislikedWorkCountSettingId), pool.Count));
            var dislikes = new List<string>();
            for (int i = 0; i < dislikedCount; i++)
            {
                int index = random.NextInt(0, pool.Count);
                dislikes.Add(pool[index]);
                pool.RemoveAt(index);
            }

            return (likes, dislikes);
        }

        /// <summary>R25: rolls time preference, home want, own/rent preference and rough sleeper, in that order, from the given stream. Used both at creation (RollPerson) and, for an old save, once per person on load.</summary>
        private void RollHomeAndSleepTraits(SimRandom random, PersonState state)
        {
            bool nightOwl = random.Chance((float)_settings.Get(NightOwlChanceSettingId));
            state.TimePreference = nightOwl ? TimePreference.NightOwl : TimePreference.Day;

            state.HomeWant = random.NextInt(0, 101);

            bool preferOwn = random.Chance((float)_settings.Get(OwnPreferenceChanceSettingId));
            state.OwnOrRent = preferOwn ? OwnOrRent.Own : OwnOrRent.Rent;

            state.RoughSleeper = random.Chance((float)_settings.Get(RoughSleeperChanceSettingId));
        }

        /// <summary>R26: an old save's skills never included Scouting at all (it didn't exist yet) - rolled now, in the same range any role's "other" (non-specialty, non-core-trade) skill would get, since there's no sensible way to redo that person's long-settled specialty pick.</summary>
        private void RollMissingScoutingSkillForOldSave(SimRandom random, PersonState state)
        {
            if (state.Skills.ContainsKey(ScoutingSkillId))
            {
                return;
            }

            string minId = state.Role == PersonRole.Monarch ? MonarchOtherSkillMinSettingId
                : state.Role == PersonRole.Commoner ? CommonerSkillMinSettingId
                : FounderOtherSkillMinSettingId;
            string maxId = state.Role == PersonRole.Monarch ? MonarchOtherSkillMaxSettingId
                : state.Role == PersonRole.Commoner ? CommonerSkillMaxSettingId
                : FounderOtherSkillMaxSettingId;

            int min = (int)_settings.Get(minId);
            int max = (int)_settings.Get(maxId);
            state.SetSkillLevel(ScoutingSkillId, random.NextInt(min, max + 1));
        }

        /// <summary>R25: this time preference's (start, end) sleep hours, as settings.</summary>
        private (int Start, int End) SleepHoursFor(TimePreference preference)
        {
            return preference == TimePreference.NightOwl
                ? ((int)_settings.Get(NightOwlSleepStartHourSettingId), (int)_settings.Get(NightOwlSleepEndHourSettingId))
                : ((int)_settings.Get(DaySleepStartHourSettingId), (int)_settings.Get(DaySleepEndHourSettingId));
        }

        /// <summary>Whether hourFraction (0-24, inclusive of fractional minutes) falls inside the [startHour, endHour) window, wrapping past midnight when startHour > endHour (e.g. 22 to 6).</summary>
        private static bool IsHourWithinRange(double hourFraction, int startHour, int endHour)
        {
            if (startHour == endHour)
            {
                return false;
            }

            return startHour < endHour
                ? hourFraction >= startHour && hourFraction < endHour
                : hourFraction >= startHour || hourFraction < endHour;
        }

        /// <summary>R25: as if this person woke at their preferred wake time and has been awake (draining energy at the normal rate) ever since - so a night owl created mid-sleep-window starts sleepy.</summary>
        private double ComputeStartingEnergy(PersonState state, long tick)
        {
            (int startHour, int endHour) = SleepHoursFor(state.TimePreference);
            double wakeHour = endHour;

            GameDate date = GameDate.FromTick(tick);
            double currentHourFraction = date.Hour + date.Minute / 60.0;

            double hoursAwake = currentHourFraction - wakeHour;
            if (hoursAwake < 0)
            {
                hoursAwake += CalendarConstants.HoursPerDay;
            }

            double drainDays = _settings.Get(EnergyDrainDaysSettingId);
            double hoursToEmpty = Math.Max(0.0001, drainDays * CalendarConstants.HoursPerDay);

            double energy = FullEnergy - hoursAwake / hoursToEmpty * FullEnergy;
            return Math.Max(0.0, Math.Min(FullEnergy, energy));
        }

        /// <summary>R25: during this person's own sleep hours, the (lower) in-hours threshold applies; otherwise the (higher) out-of-hours one.</summary>
        private double SleepEnergyThreshold(PersonState person, long tick)
        {
            (int startHour, int endHour) = SleepHoursFor(person.TimePreference);
            GameDate date = GameDate.FromTick(tick);
            double currentHourFraction = date.Hour + date.Minute / 60.0;

            bool inSleepHours = IsHourWithinRange(currentHourFraction, startHour, endHour);
            return inSleepHours ? _settings.Get(EnergySleepThresholdInHoursSettingId) : _settings.Get(EnergySleepThresholdOutHoursSettingId);
        }

        private string PickName(SimRandom random, PersonSex sex)
        {
            NameListKind firstNameKind = sex == PersonSex.Male ? NameListKind.MaleFirstName : NameListKind.FemaleFirstName;
            List<string> firstNames = BuiltInContentTypes.NamesOfKind(_content, firstNameKind);
            List<string> familyNames = BuiltInContentTypes.NamesOfKind(_content, NameListKind.FamilyName);

            string first = firstNames.Count > 0 ? firstNames[random.NextInt(0, firstNames.Count)] : "Unnamed";
            string last = familyNames.Count > 0 ? familyNames[random.NextInt(0, familyNames.Count)] : string.Empty;

            return string.IsNullOrEmpty(last) ? first : $"{first} {last}";
        }

        /// <summary>
        /// Free cells (not on a tree, stone or mound, and not already held
        /// by another person), nearest to center first, at least
        /// minSpacingCells apart from each other - an expanding ring
        /// search, so the result is fully deterministic (no random rolls
        /// needed to place founders a few meters apart).
        /// </summary>
        private List<CellCoord> FindFreeCells(CellCoord center, int count, int minSpacingCells)
        {
            var accepted = new List<CellCoord>();

            for (int radius = 0; radius <= MaxSearchRadiusCells && accepted.Count < count; radius++)
            {
                foreach (CellCoord candidate in RingCells(center, radius))
                {
                    if (accepted.Count >= count)
                    {
                        break;
                    }

                    if (!IsCellFreeForPerson(candidate))
                    {
                        continue;
                    }

                    if (IsTooCloseToAny(candidate, accepted, minSpacingCells))
                    {
                        continue;
                    }

                    accepted.Add(candidate);
                }
            }

            return accepted;
        }

        private static bool IsTooCloseToAny(CellCoord candidate, List<CellCoord> accepted, int minSpacingCells)
        {
            foreach (CellCoord other in accepted)
            {
                if (Math.Max(Math.Abs(other.X - candidate.X), Math.Abs(other.Z - candidate.Z)) < minSpacingCells)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The square ring of cells exactly radius cells from center (radius 0 is just center itself).</summary>
        private static IEnumerable<CellCoord> RingCells(CellCoord center, int radius)
        {
            if (radius == 0)
            {
                yield return center;
                yield break;
            }

            for (int dx = -radius; dx <= radius; dx++)
            {
                yield return new CellCoord(center.X + dx, center.Z - radius);
                yield return new CellCoord(center.X + dx, center.Z + radius);
            }

            for (int dz = -radius + 1; dz <= radius - 1; dz++)
            {
                yield return new CellCoord(center.X - radius, center.Z + dz);
                yield return new CellCoord(center.X + radius, center.Z + dz);
            }
        }

        #region Actions, movement and idle milling (R10)

        /// <summary>Free of any map placement and of any building's footprint (its door cell excepted), and not reserved by a different person; a person's own reservation never blocks themselves.</summary>
        private bool IsCellFreeForPerson(CellCoord cell, EntityId? selfId = null)
        {
            if (!_mapModule.IsCellFree(cell) || _buildingsModule.IsCellBlocked(cell))
            {
                return false;
            }

            return !_reservedCells.TryGetValue(cell, out EntityId owner) || owner == selfId;
        }

        /// <summary>What a path may step on: free of map placements and of any building's blocking cells (its door cell excepted) - never blocked by another person, who may be passed through.</summary>
        private bool IsWalkable(CellCoord cell)
        {
            return _mapModule.IsCellFree(cell) && !_buildingsModule.IsCellBlocked(cell);
        }

        /// <summary>
        /// R17: the one thing every pathfinding call passes to CellPathFinder
        /// - double.PositiveInfinity for a blocked cell, PondPathCostMultiplierSettingId
        /// (placeholder 10x) for a pond's water, 1.0 for ordinary ground.
        /// Nobody drowns wading through a pond; it's just avoided when a
        /// reasonable detour exists, since A* always prefers the cheaper
        /// total path.
        /// </summary>
        private double CellTraversalCost(CellCoord cell)
        {
            if (!IsWalkable(cell))
            {
                return double.PositiveInfinity;
            }

            return _pondsModule.TryGetPondAt(cell, out PondState _) ? _settings.Get(PondPathCostMultiplierSettingId) : 1.0;
        }

        /// <summary>R29: the 1x speed setting converted into ticks per real second - the shared basis every "real seconds at 1x" placeholder in this module converts through.</summary>
        private double TicksPerSecondAt1x()
        {
            double gameMinutesPerRealSecondAt1x = _settings.Get(Speed1GameMinutesPerRealSecondSettingId);
            return gameMinutesPerRealSecondAt1x > 0 ? gameMinutesPerRealSecondAt1x * CalendarConstants.TicksPerMinute : 0;
        }

        /// <summary>How many meters a Walk action covers in one tick at 1x - a tick is always the same slice of in-game time, so running more ticks per real second (2x, 3x) is the entire "scaled by game speed" effect; this value itself never changes with speed.</summary>
        private double ComputeMetersPerTick()
        {
            double walkSpeedMps = _settings.Get(WalkSpeedMpsSettingId);
            double ticksPerSecondAt1x = TicksPerSecondAt1x();
            return ticksPerSecondAt1x > 0 ? walkSpeedMps / ticksPerSecondAt1x : 0;
        }

        /// <summary>R27a: converts a "real seconds at 1x" placeholder (the same convention as every other wait duration in this module) into a tick count, for the stuck-walk watchdog and the "List stuck people" cheat.</summary>
        private long RealSecondsToTicksAt1x(double seconds)
        {
            return Math.Max(1, (long)Math.Round(seconds * TicksPerSecondAt1x()));
        }

        private void UpdateActions(long tick)
        {
            double metersPerTick = ComputeMetersPerTick();
            double cellSizeMeters = _mapModule.CellSizeMeters;

            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                ProcessPersonAction(row.Key, row.Value, tick, metersPerTick, cellSizeMeters);
            }

            UpdateKeepExits(tick);
        }

        /// <summary>
        /// R11: once due, releases the first person still waiting inside a
        /// building (ascending entity order - Monarch, Advisor, then
        /// Founders), as long as that building's door cell is currently
        /// free; otherwise tries again next tick at the same due time. A
        /// fresh interval is rolled only once someone actually comes out.
        /// </summary>
        private void UpdateKeepExits(long tick)
        {
            if (tick < _nextExitTick)
            {
                return;
            }

            EntityId waitingId = default;
            PersonState waitingPerson = null;
            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                if (row.Value.CurrentAction?.Kind == ActionKind.InsideBuilding)
                {
                    waitingId = row.Key;
                    waitingPerson = row.Value;
                    break;
                }
            }

            if (waitingPerson == null)
            {
                return;
            }

            if (!_buildingsModule.TryGetBuilding(waitingPerson.CurrentAction.BuildingId, out BuildingState building) ||
                !IsCellFreeForPerson(building.DoorCell, waitingId))
            {
                return;
            }

            PersonAction insideAction = waitingPerson.CurrentAction;
            PushHistory(waitingPerson, new PersonActionHistoryEntry(insideAction.Kind, insideAction.Thought, insideAction.StartTick, tick - insideAction.StartTick));

            _reservedCells[building.DoorCell] = waitingId;
            waitingPerson.ReservedCell = building.DoorCell;
            StartIdle(waitingId, waitingPerson, tick, "Outside at last.");

            RollNextExitTick(tick);
        }

        private void RollNextExitTick(long tick)
        {
            SimRandom random = _randomService.GetStream(ActionsStreamName);
            double minSeconds = _settings.Get(KeepExitIntervalMinSecondsSettingId);
            double maxSeconds = _settings.Get(KeepExitIntervalMaxSecondsSettingId);

            double intervalSeconds = maxSeconds <= minSeconds ? minSeconds : minSeconds + random.NextFloat() * (maxSeconds - minSeconds);
            long intervalTicks = Math.Max(1, (long)Math.Round(intervalSeconds * TicksPerSecondAt1x()));

            _nextExitTick = tick + intervalTicks;
        }

        private void ProcessPersonAction(EntityId id, PersonState person, long tick, double metersPerTick, double cellSizeMeters)
        {
            PersonAction action = person.CurrentAction;
            if (action == null)
            {
                StartIdle(id, person, tick, "Taking it all in.");
                return;
            }

            // R16: the safety-net half of the central check (see StartTimedIdle for the half that stops a new Idle/Waiting action from ever being created inside a stockpile in the first place). Checked every tick, so a person loaded from an old save already idling in one steps out within one tick, instead of needing a special load-time case.
            if (action.Kind == ActionKind.Idle)
            {
                CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
                if (IsInsideAnyStockpile(currentCell) && TryFindCellOutsideAnyStockpile(currentCell, id, out CellCoord exitCell))
                {
                    long interruptedDuration = tick - action.StartTick;
                    PushHistory(person, new PersonActionHistoryEntry(action.Kind, action.Thought, action.StartTick, interruptedDuration));
                    LogDecision(person, $"stepping out of the stockpile to {exitCell}.");
                    StartWalk(id, person, exitCell, "Stepping out of the stockpile.", tick);
                    return;
                }
            }

            if (action.Kind == ActionKind.SleepingInside)
            {
                // R27a: SleepingInside returns before the Walk-stuck watchdog below ever runs, so clear it directly here - otherwise a tracker left over from an earlier Walk would sit untouched (and stale) for as long as this person sleeps, surfacing as a false positive in ListStuckPeopleReport.
                person.WalkStuckSinceTick = null;
                ProcessSleepingInside(id, person, action, tick);
                return;
            }

            if (action.Kind != ActionKind.InsideBuilding)
            {
                ApplyHungerDrain(person);
                ApplyThirstDrain(person);
                ApplyEnergyDrain(person, action.Kind);
                ApplyComfortDrain(person);
            }

            bool currentGoalIsFood = person.Goal == PersonGoal.SeekingFood || person.Goal == PersonGoal.ToppingUpHomeStash;
            bool currentGoalIsWater = person.Goal == PersonGoal.SeekingWater;
            bool currentGoalIsSleep = person.Goal == PersonGoal.Sleeping;
            bool hungerCritical = person.Hunger <= 0.0 && !currentGoalIsFood;
            bool thirstCritical = person.Thirst <= 0.0 && !currentGoalIsWater;
            bool energyCritical = person.Energy <= 0.0 && !currentGoalIsSleep;

            if ((hungerCritical || thirstCritical || energyCritical) && action.Kind != ActionKind.InsideBuilding)
            {
                long interruptedDuration = tick - action.StartTick;
                PushHistory(person, new PersonActionHistoryEntry(action.Kind, action.Thought, action.StartTick, interruptedDuration));
                GrantExperienceIfApplicable(person, action, interruptedDuration, tick);
                DecideNextAction(id, person, tick);
                return;
            }

            CellCoord cellBeforeWalkAdvance = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
            if (action.Kind == ActionKind.Walk)
            {
                AdvanceWalk(person, action, metersPerTick, cellSizeMeters);
            }

            // R27a: a general safety net under every other walk fix - whatever the cause, a Walk covering no distance at all (not even a single tick's worth) for too long drops itself and re-decides, rather than ever standing still forever. WalkStuckSinceTick (and the position recorded alongside it) only advance while a Walk makes zero progress; any real movement, or leaving Walk entirely, resets it.
            if (action.Kind == ActionKind.Walk)
            {
                if (!person.WalkStuckSinceTick.HasValue || person.WorldX != person.WalkStuckAtWorldX || person.WorldZ != person.WalkStuckAtWorldZ)
                {
                    person.WalkStuckSinceTick = tick;
                    person.WalkStuckAtWorldX = person.WorldX;
                    person.WalkStuckAtWorldZ = person.WorldZ;
                }
                else if (tick - person.WalkStuckSinceTick.Value >= RealSecondsToTicksAt1x(_settings.Get(WalkStuckSecondsSettingId)))
                {
                    person.WalkStuckSinceTick = null;
                    long stuckDuration = tick - action.StartTick;
                    PushHistory(person, new PersonActionHistoryEntry(action.Kind, action.Thought, action.StartTick, stuckDuration));
                    GrantExperienceIfApplicable(person, action, stuckDuration, tick);
                    LogDecision(person, "walk made no progress for too long - giving up and waiting for a spot to free up.");
                    StartWaitingForSpot(id, person, tick);
                    return;
                }
            }
            else if (person.WalkStuckSinceTick.HasValue)
            {
                person.WalkStuckSinceTick = null;
            }

            // R26: while scouting, checked only on a tick that actually enters a new cell (not every single tick mid-cell, which would mean a chunk scan this expensive on every one of thousands of ticks) - so coming close to something mid-leg still finds it right away, cell by cell.
            bool enteredNewCell = action.Kind != ActionKind.Walk || _mapModule.WorldToCell(person.WorldX, person.WorldZ) != cellBeforeWalkAdvance;
            if (person.Goal == PersonGoal.Scouting && enteredNewCell && TryFindUnfoundResourceNearby(person.WorldX, person.WorldZ, out string foundResourceId))
            {
                RecordScoutingFind(person, foundResourceId, tick);

                long interruptedDuration = tick - action.StartTick;
                PushHistory(person, new PersonActionHistoryEntry(action.Kind, action.Thought, action.StartTick, interruptedDuration));
                GrantExperienceIfApplicable(person, action, interruptedDuration, tick);
                DecideNextAction(id, person, tick);
                return;
            }

            action.CurrentTickForProgress = tick;

            if (!action.HasEnded)
            {
                return;
            }

            long duration = tick - action.StartTick;
            PushHistory(person, new PersonActionHistoryEntry(action.Kind, action.Thought, action.StartTick, duration));
            GrantExperienceIfApplicable(person, action, duration, tick);
            ApplyActionCompletionEffects(person, action);

            DecideNextAction(id, person, tick);
        }

        /// <summary>
        /// R26a: home sleep's own tick handling - hunger and thirst still
        /// drain (and can wake a sleeper early, exactly like ground sleep);
        /// energy is restored, not drained, on completion rather than
        /// per-tick. Once resting is over (the duration's up, or hunger or
        /// thirst hit zero), the sleeper doesn't just step out - they wait,
        /// still inside, until the door is actually free, then appear
        /// there and continue, so two people never share it. Tried again
        /// next tick if the door isn't free yet.
        /// </summary>
        private void ProcessSleepingInside(EntityId id, PersonState person, PersonAction action, long tick)
        {
            ApplyHungerDrain(person);
            ApplyThirstDrain(person);
            action.CurrentTickForProgress = tick;

            bool restDone = action.HasEnded;
            bool mustWakeEarly = person.Hunger <= 0.0 || person.Thirst <= 0.0;

            if (!restDone && !mustWakeEarly)
            {
                return;
            }

            if (!person.HomeBuildingId.HasValue ||
                !_buildingsModule.TryGetBuilding(person.HomeBuildingId.Value, out BuildingState home) ||
                !IsCellFreeForPerson(home.DoorCell, id))
            {
                return;
            }

            long duration = tick - action.StartTick;
            PushHistory(person, new PersonActionHistoryEntry(action.Kind, action.Thought, action.StartTick, duration));
            GrantExperienceIfApplicable(person, action, duration, tick);

            _reservedCells[home.DoorCell] = id;
            person.ReservedCell = home.DoorCell;
            double cellSize = _mapModule.CellSizeMeters;
            person.WorldX = (home.DoorCell.X + 0.5) * cellSize;
            person.WorldZ = (home.DoorCell.Z + 0.5) * cellSize;

            if (restDone)
            {
                ApplyActionCompletionEffects(person, action);
            }

            DecideNextAction(id, person, tick);
        }

        private static void AdvanceWalk(PersonState person, PersonAction action, double metersPerTick, double cellSizeMeters)
        {
            double remaining = metersPerTick;
            while (remaining > 1e-9 && action.NextPathIndex < action.Path.Count)
            {
                CellCoord waypoint = action.Path[action.NextPathIndex];
                double targetX = (waypoint.X + 0.5) * cellSizeMeters;
                double targetZ = (waypoint.Z + 0.5) * cellSizeMeters;
                double dx = targetX - person.WorldX;
                double dz = targetZ - person.WorldZ;
                double distance = Math.Sqrt(dx * dx + dz * dz);

                if (distance <= remaining || distance < 1e-9)
                {
                    person.WorldX = targetX;
                    person.WorldZ = targetZ;
                    action.DistanceTraveledMeters += distance;
                    remaining -= distance;
                    action.NextPathIndex++;
                }
                else
                {
                    double t = remaining / distance;
                    person.WorldX += dx * t;
                    person.WorldZ += dz * t;
                    action.DistanceTraveledMeters += remaining;
                    remaining = 0;
                }
            }
        }

        private void PushHistory(PersonState person, PersonActionHistoryEntry entry)
        {
            int cap = Math.Max(1, (int)_settings.Get(ActionHistoryCountSettingId));
            person.History.Insert(0, entry);
            while (person.History.Count > cap)
            {
                person.History.RemoveAt(person.History.Count - 1);
            }
        }

        private void StartIdle(EntityId id, PersonState person, long tick, string thought)
        {
            StartTimedIdle(id, person, tick, thought, IdleWaitMinSecondsSettingId, IdleWaitMaxSecondsSettingId);
        }

        /// <summary>R13b: when a spot (a mound slot, a stockpile cell) is taken everywhere this person looked - wait a short while, with no stored "what I was trying," then try the exact same goal again. Never retries the same failed spot immediately in a loop.</summary>
        private void StartWaitingForSpot(EntityId id, PersonState person, long tick)
        {
            StartTimedIdle(id, person, tick, "Waiting for a spot to free up.", SpotWaitMinSecondsSettingId, SpotWaitMaxSecondsSettingId);
        }

        /// <summary>R16: the other half of the single central check (see ProcessPersonAction) - every Idle/Waiting action is created here, so checking right here, before it's ever assigned, means nobody is ever even momentarily idle inside a stockpile when a goal, a give-up path or a failed walk starts one. ProcessPersonAction's per-tick check remains as the safety net for a state that bypassed this (loaded from an old save). R31a: also reconciles the held cell first - the R27a stuck-walk watchdog calls StartWaitingForSpot directly, without going through DecideNextAction, so this is the one place that path's own abandoned Walk target gets released.</summary>
        private void StartTimedIdle(EntityId id, PersonState person, long tick, string thought, string minSecondsSettingId, string maxSecondsSettingId)
        {
            ReconcileReservedCellToCurrentPosition(id, person);

            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
            if (IsInsideAnyStockpile(currentCell) && TryFindCellOutsideAnyStockpile(currentCell, id, out CellCoord exitCell))
            {
                LogDecision(person, $"stepping out of the stockpile to {exitCell} instead of idling there.");
                StartWalk(id, person, exitCell, "Stepping out of the stockpile.", tick);
                return;
            }

            SimRandom random = _randomService.GetStream(ActionsStreamName);
            double minSeconds = _settings.Get(minSecondsSettingId);
            double maxSeconds = _settings.Get(maxSecondsSettingId);

            double waitSeconds = maxSeconds <= minSeconds ? minSeconds : minSeconds + random.NextFloat() * (maxSeconds - minSeconds);
            long durationTicks = Math.Max(1, (long)Math.Round(waitSeconds * TicksPerSecondAt1x()));

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Idle,
                Thought = thought,
                StartTick = tick,
                DurationTicks = durationTicks,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.Idle);
        }

        /// <summary>R12/R25: idle people mill around nearby (the Living Area zone that used to give them somewhere preferred to wander was removed in R25; housing zones will replace it later).</summary>
        private void StartWander(EntityId id, PersonState person, long tick)
        {
            SimRandom random = _randomService.GetStream(ActionsStreamName);
            double cellSize = _mapModule.CellSizeMeters;
            CellCoord current = _mapModule.WorldToCell(person.WorldX, person.WorldZ);

            double radiusMeters = _settings.Get(IdleWanderRadiusMetersSettingId);
            CellCoord? target = TryPickWanderTarget(random, current, radiusMeters, cellSize, id);

            if (!target.HasValue)
            {
                StartIdle(id, person, tick, "Nowhere free to wander right now.");
                return;
            }

            StartWalk(id, person, target.Value, "Nothing to do, stretching my legs.", tick);
        }

        /// <summary>R20: the approach cell for a delivery of this item to this stockpile - next to the spot it would actually go to (ZonesModule.TryFindDeliverySpot), falling back to any free cell in the zone if that spot's approach cell is unavailable (occupied, reserved) or no spot can take it at all.</summary>
        private CellCoord? TryPickApproachCellForDelivery(EntityId zoneId, ZoneState zone, string itemContentId, SimRandom random, double cellSizeMeters, EntityId selfId)
        {
            if (_zonesModule.TryFindDeliverySpot(zoneId, itemContentId, out StockSpot spot) &&
                _zonesModule.TryGetApproachCellForSpot(zoneId, spot, out CellCoord approachCell) &&
                IsCellFreeForPerson(approachCell, selfId))
            {
                return approachCell;
            }

            return TryPickCellInZone(random, zone, cellSizeMeters, selfId);
        }

        /// <summary>R20: the approach cell for eating this item from this stockpile - next to the spot RemoveItemFromStockpile would actually take from (ZonesModule.TryFindTakeSpot), with the same fallback as delivery.</summary>
        private CellCoord? TryPickApproachCellForEating(EntityId zoneId, ZoneState zone, string itemContentId, SimRandom random, double cellSizeMeters, EntityId selfId)
        {
            if (_zonesModule.TryFindTakeSpot(zoneId, itemContentId, out StockSpot spot) &&
                _zonesModule.TryGetApproachCellForSpot(zoneId, spot, out CellCoord approachCell) &&
                IsCellFreeForPerson(approachCell, selfId))
            {
                return approachCell;
            }

            return TryPickCellInZone(random, zone, cellSizeMeters, selfId);
        }

        /// <summary>R18b: a random painted cell of this zone (which may be several separate pieces) that's currently free to stand on.</summary>
        private CellCoord? TryPickCellInZone(SimRandom random, ZoneState area, double cellSizeMeters, EntityId selfId)
        {
            if (area.Cells.Count == 0)
            {
                return null;
            }

            CellCoord[] cells = area.Cells.ToArray();
            for (int attempt = 0; attempt < WanderTargetAttempts; attempt++)
            {
                CellCoord candidate = cells[random.NextInt(0, cells.Length)];
                if (IsCellFreeForPerson(candidate, selfId))
                {
                    return candidate;
                }
            }

            return null;
        }

        private static double DistanceSquared(double x1, double z1, double x2, double z2)
        {
            double dx = x1 - x2;
            double dz = z1 - z2;
            return dx * dx + dz * dz;
        }

        /// <summary>R24: compares two cell-distances (loose pickup vs Move-order hauling work) on the same footing, without needing a path length for either.</summary>
        private double DistanceSquaredBetweenCells(CellCoord a, CellCoord b)
        {
            double cellSize = _mapModule.CellSizeMeters;
            return DistanceSquared((a.X + 0.5) * cellSize, (a.Z + 0.5) * cellSize, (b.X + 0.5) * cellSize, (b.Z + 0.5) * cellSize);
        }

        /// <summary>
        /// R31a: whether cell is a slot a mound's, a tree's or a stone's
        /// own worker-limit gate would count against it - a mound's 8
        /// neighbor cells (IsAdjacentToMound, the same set
        /// TryFindApproachCellAdjacentTo counts), or any cell within a
        /// tree's or a stone's own gather radius (IsWithinGatherRadius,
        /// the same area TryFindNearestReachableGatherSite counts). An
        /// idle wander (or anything else with no reason to be at this
        /// resource) must never land here: holding the cell for an
        /// unrelated reason counts against the limit exactly as holding
        /// it to work would, silently crowding out a real worker.
        /// </summary>
        private bool IsWithinAnyLimitedResourceSlot(CellCoord cell)
        {
            if (IsAdjacentToMound(cell))
            {
                return true;
            }

            foreach (string resourceId in GatherableResourceIds)
            {
                ResourceContent resource = ResourceContentById(resourceId);
                PlacementKind? kind = PlacementKindForResourceId(resourceId);
                if (resource == null || !kind.HasValue)
                {
                    continue;
                }

                if (IsWithinGatherRadius(cell, kind.Value, resource.FootprintWidth, resource.GatherRadiusMeters))
                {
                    return true;
                }
            }

            return false;
        }

        private CellCoord? TryPickWanderTarget(SimRandom random, CellCoord current, double radiusMeters, double cellSizeMeters, EntityId selfId)
        {
            int radiusCells = Math.Max(1, (int)Math.Round(radiusMeters / cellSizeMeters));

            for (int attempt = 0; attempt < WanderTargetAttempts; attempt++)
            {
                int dx = random.NextInt(-radiusCells, radiusCells + 1);
                int dz = random.NextInt(-radiusCells, radiusCells + 1);
                if (dx == 0 && dz == 0)
                {
                    continue;
                }

                if (dx * dx + dz * dz > radiusCells * radiusCells)
                {
                    continue;
                }

                var candidate = new CellCoord(current.X + dx, current.Z + dz);
                if (IsCellFreeForPerson(candidate, selfId) && !IsInsideAnyStockpile(candidate) && !IsWithinAnyLimitedResourceSlot(candidate))
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>R13b: stockpiles are drop-off and pick-up only - an idle wander target never lands inside one.</summary>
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

        #endregion

        #region Hunger, foraging, experience and likes (R13)

        private void ApplyHungerDrain(PersonState person)
        {
            double drainDays = _settings.Get(HungerDrainDaysSettingId);
            if (drainDays <= 0)
            {
                return;
            }

            double drainPerTick = FullHunger / (drainDays * CalendarConstants.TicksPerDay);
            person.Hunger = Math.Max(0.0, person.Hunger - drainPerTick);
        }

        /// <summary>R17: thirst drains exactly like hunger, just on its own setting and over its own (shorter) placeholder span.</summary>
        private void ApplyThirstDrain(PersonState person)
        {
            double drainDays = _settings.Get(ThirstDrainDaysSettingId);
            if (drainDays <= 0)
            {
                return;
            }

            double drainPerTick = FullThirst / (drainDays * CalendarConstants.TicksPerDay);
            person.Thirst = Math.Max(0.0, person.Thirst - drainPerTick);
        }

        /// <summary>R25: energy drains like hunger and thirst while awake; never drains while actually Sleeping (it's being restored instead - see ApplyActionCompletionEffects).</summary>
        private void ApplyEnergyDrain(PersonState person, ActionKind actionKind)
        {
            if (actionKind == ActionKind.Sleeping)
            {
                return;
            }

            double drainDays = _settings.Get(EnergyDrainDaysSettingId);
            if (drainDays <= 0)
            {
                return;
            }

            double drainPerTick = FullEnergy / (drainDays * CalendarConstants.TicksPerDay);
            person.Energy = Math.Max(0.0, person.Energy - drainPerTick);
        }

        /// <summary>R25: comfort drains slowly while homeless, faster the higher this person's home want (0 home want never drains); unaffected by anything else here - the one-shot ground/home sleep deltas are applied separately, in ApplyActionCompletionEffects.</summary>
        private void ApplyComfortDrain(PersonState person)
        {
            if (person.HomeBuildingId.HasValue)
            {
                return;
            }

            double drainDaysAtMaxWant = _settings.Get(ComfortDrainDaysAtMaxHomeWantSettingId);
            if (drainDaysAtMaxWant <= 0)
            {
                return;
            }

            double drainPerTickAtMaxWant = FullComfort / (drainDaysAtMaxWant * CalendarConstants.TicksPerDay);
            double drainPerTick = drainPerTickAtMaxWant * (person.HomeWant / 100.0);
            person.Comfort = Math.Max(0.0, person.Comfort - drainPerTick);
        }

        /// <summary>R25: below the comfort work slowdown threshold, timed work (digging, gathering, hauling) takes longer.</summary>
        private double ApplyComfortWorkSlowdown(double minutes, PersonState person)
        {
            double threshold = _settings.Get(ComfortWorkSlowdownThresholdSettingId);
            if (person.Comfort >= threshold)
            {
                return minutes;
            }

            return minutes * _settings.Get(ComfortWorkSlowdownMultiplierSettingId);
        }

        private void GrantExperienceIfApplicable(PersonState person, PersonAction action, long durationTicks, long tick)
        {
            if (string.IsNullOrEmpty(action.SkillId) || durationTicks <= 0)
            {
                return;
            }

            double hours = durationTicks / (double)CalendarConstants.TicksPerHour;
            if (person.LikedSkillIds.Contains(action.SkillId))
            {
                hours *= 1.0 + _settings.Get(LikedWorkExperienceBonusSettingId);
            }

            double accumulated = person.SkillExperienceHours.TryGetValue(action.SkillId, out double existing) ? existing : 0.0;
            accumulated += hours;

            int currentLevel = person.Skills.TryGetValue(action.SkillId, out int level) ? level : 1;

            double yearsToMaster = _settings.Get(SkillYearsToMasterSettingId);
            double workHoursPerDay = _settings.Get(SkillWorkHoursPerDaySettingId);
            double growthFactor = _settings.Get(SkillLevelGrowthFactorSettingId);
            double daysPerYear = CalendarConstants.DaysPerMonth * CalendarConstants.MonthsPerYear;
            double baseHours = SkillProgressionMath.BaseHoursForFirstLevel(yearsToMaster, workHoursPerDay, daysPerYear, growthFactor, MaxSkillLevel);

            while (currentLevel < MaxSkillLevel)
            {
                double hoursNeeded = SkillProgressionMath.HoursForLevel(currentLevel, baseHours, growthFactor);
                if (hoursNeeded <= 0 || accumulated < hoursNeeded)
                {
                    break;
                }

                accumulated -= hoursNeeded;
                currentLevel++;
                person.SetSkillLevel(action.SkillId, currentLevel);
                PushNote(person, $"{DisplayNameForSkill(action.SkillId)} rose to {currentLevel}.", tick);
            }

            person.SkillExperienceHours[action.SkillId] = accumulated;
        }

        private void PushNote(PersonState person, string text, long tick)
        {
            int cap = Math.Max(1, (int)_settings.Get(ActionHistoryCountSettingId));
            person.Notes.Insert(0, new PersonNote(text, tick));
            while (person.Notes.Count > cap)
            {
                person.Notes.RemoveAt(person.Notes.Count - 1);
            }
        }

        private string DisplayNameForSkill(string skillId)
        {
            if (_content.TryGet(BuiltInContentTypes.SkillDefinitionTypeName, skillId, out ContentEntry entry) && entry.Definition is SkillDefinition skill)
            {
                return skill.DisplayName;
            }

            return skillId;
        }

        /// <summary>Applies the result of a just-finished (not interrupted) Eating or Digging action - which grub pile shrinks, whose hunger rises, or what gets added to carried goods, depending on the goal it served.</summary>
        private void ApplyActionCompletionEffects(PersonState person, PersonAction action)
        {
            string grubItemId = GrubItemId();

            if (action.Kind == ActionKind.Eating)
            {
                PostItemHeld(grubItemId);

                if (person.EatingFromCarried)
                {
                    person.RemoveCarried(grubItemId, 1);
                }
                else if (person.TargetIsHome && person.HomeBuildingId.HasValue)
                {
                    RemoveFromHomeStash(person.HomeBuildingId.Value, grubItemId, 1);
                }
                else if (person.TargetZoneId.HasValue)
                {
                    _zonesModule.RemoveItemFromStockpile(person.TargetZoneId.Value, grubItemId, 1);
                }
                else if (person.TargetLooseItemId.HasValue)
                {
                    _looseItemsModule.RemoveAmount(person.TargetLooseItemId.Value, 1);
                    person.TargetLooseItemId = null;
                }

                person.Hunger = Math.Min(FullHunger, person.Hunger + ItemFoodValue(grubItemId));
                person.LastAteFromMound = false;
                person.EatingFromCarried = false;
                return;
            }

            if (action.Kind == ActionKind.Digging)
            {
                PostResourceHarvested(GrubMoundResourceId);
                PostItemHeld(grubItemId);

                if (person.Goal == PersonGoal.SeekingFood)
                {
                    person.Hunger = Math.Min(FullHunger, person.Hunger + ItemFoodValue(grubItemId));
                    person.LastAteFromMound = true;
                }
                else if (person.Goal == PersonGoal.ToppingUpHomeStash || person.Goal == PersonGoal.ForagingForStockpile)
                {
                    person.AddCarried(grubItemId, 1);
                }

                return;
            }

            if (action.Kind == ActionKind.Gathering)
            {
                if (!string.IsNullOrEmpty(action.ResourceContentId))
                {
                    PostResourceHarvested(action.ResourceContentId);
                }

                PostItemHeld(action.GatherItemId);
                person.AddCarried(action.GatherItemId, 1);

                // R26/R27: a bonus item (e.g. flint while gathering rock) is only ever picked up once it's been found - gathering the primary item itself is unaffected.
                if (!string.IsNullOrEmpty(action.BonusItemId) && action.BonusChance > 0 && _resourcesModule.IsFound(action.BonusItemId))
                {
                    SimRandom bonusRandom = _randomService.GetStream(ActionsStreamName);
                    if (bonusRandom.Chance((float)action.BonusChance))
                    {
                        PostItemHeld(action.BonusItemId);
                        person.AddCarried(action.BonusItemId, 1);
                    }
                }

                return;
            }

            if (action.Kind == ActionKind.Drinking)
            {
                PostResourceHarvested(PondResourceId);

                if (person.TargetPondId.HasValue)
                {
                    _pondsModule.Drink(person.TargetPondId.Value);
                }

                person.Thirst = FullThirst;
                person.TargetPondId = null;
                return;
            }

            if (action.Kind == ActionKind.Sleeping)
            {
                // R26a: ground sleep only now - home sleep (SleepingInside, below) never reaches this branch.
                person.Energy = FullEnergy;

                if (!person.RoughSleeper)
                {
                    person.Comfort = Math.Max(0.0, person.Comfort - _settings.Get(GroundSleepComfortCostSettingId));
                }

                return;
            }

            if (action.Kind == ActionKind.SleepingInside)
            {
                person.Energy = FullEnergy;
                person.Comfort = Math.Min(FullComfort, person.Comfort + _settings.Get(HomeSleepComfortGainSettingId));
                return;
            }

            if (action.Kind == ActionKind.Haul)
            {
                if (person.MoveOrderSourceZoneId.HasValue)
                {
                    // R24: taking from a Move order's source stockpile - unlike the loose-item case below, ForagingItemId and ForagingDeliveryZoneId (already preset to this order's target) are kept, so DecideNextAction's default case hands this straight to ForagingForStockpile with its delivery target already chosen.
                    string itemId = person.ForagingItemId;
                    if (!string.IsNullOrEmpty(itemId))
                    {
                        int wantToTake = Math.Max(0, ItemCarryAmount(itemId) - person.CarriedAmountOf(itemId));
                        int taken = wantToTake > 0 ? _zonesModule.RemoveItemFromStockpile(person.MoveOrderSourceZoneId.Value, itemId, wantToTake) : 0;

                        if (taken > 0)
                        {
                            person.AddCarried(itemId, taken);
                            PostItemHeld(itemId);
                        }
                    }

                    person.MoveOrderSourceZoneId = null;
                }
                else if (person.HaulingLooseItemId.HasValue && _looseItemsModule.TryGetItem(person.HaulingLooseItemId.Value, out LooseItemState pile) && pile.Amount > 0)
                {
                    int carryCapacity = ItemCarryAmount(pile.ItemContentId);
                    int alreadyCarried = person.CarriedAmountOf(pile.ItemContentId);
                    int amountToTake = Math.Min(Math.Max(0, carryCapacity - alreadyCarried), pile.Amount);

                    if (amountToTake > 0)
                    {
                        _looseItemsModule.RemoveAmount(person.HaulingLooseItemId.Value, amountToTake);
                        person.AddCarried(pile.ItemContentId, amountToTake);
                        PostItemHeld(pile.ItemContentId);
                    }

                    // Clearing ForagingItemId (and leaving Goal at None) is enough - DecideNextAction's default case already hands anything now carried off to ForagingForStockpile, picking the right item itself.
                    person.HaulingLooseItemId = null;
                    person.ForagingItemId = string.Empty;
                }
                else if (person.ConstructionSourceZoneId.HasValue)
                {
                    // R28: taking locked stock from a site's delivery source - Goal stays HaulingToConstructionSite, and ForagingItemId/ConstructionSiteId (already preset to this delivery's item and destination) are kept, so DecideHaulingToConstructionSite walks the carried goods to the site next.
                    string itemId = person.ForagingItemId;
                    if (!string.IsNullOrEmpty(itemId))
                    {
                        int wantToTake = Math.Max(0, ItemCarryAmount(itemId) - person.CarriedAmountOf(itemId));
                        int taken = wantToTake > 0 ? _zonesModule.ConsumeLockedAmount(person.ConstructionSourceZoneId.Value, itemId, wantToTake) : 0;

                        if (taken > 0)
                        {
                            person.AddCarried(itemId, taken);
                            PostItemHeld(itemId);
                        }
                    }

                    person.ConstructionSourceZoneId = null;
                }

                return;
            }

            if (action.Kind == ActionKind.Build)
            {
                if (person.ConstructionSiteId.HasValue)
                {
                    double chunkMinutes = _settings.Get(WorkChunkMinutesSettingId);
                    ConstructionWorkCompletedHandler?.Invoke(person.ConstructionSiteId.Value, chunkMinutes);
                }
            }
        }

        /// <summary>
        /// R17/R25: "whichever need is lowest goes first" - pass
        /// double.MaxValue for any need that isn't actually in play right
        /// now (not critical, or not below its soft threshold), so it's
        /// never picked. Ties favor food, then water, then sleep, the
        /// same bias as always checking hunger first elsewhere in this
        /// file.
        /// </summary>
        private static PersonGoal LowestNeedGoal(double hunger, double thirst, double energy)
        {
            if (hunger <= thirst && hunger <= energy)
            {
                return PersonGoal.SeekingFood;
            }

            return thirst <= energy ? PersonGoal.SeekingWater : PersonGoal.Sleeping;
        }

        /// <summary>
        /// R13: re-decided from scratch every time an action ends (or
        /// hunger forces an early stop) - never a stored "what step am I
        /// on," so an interrupted trip (hunger, mainly) always resumes
        /// correctly from wherever the person actually ended up.
        /// R31a: also the one common point every abandoned Walk passes
        /// through (finished, a critical need, the R27a stuck-walk
        /// watchdog, a scouting find) before anything else runs, so this
        /// is where a held cell is brought back in line with reality - see
        /// ReconcileReservedCellToCurrentPosition.
        /// </summary>
        private void DecideNextAction(EntityId id, PersonState person, long tick)
        {
            ReconcileReservedCellToCurrentPosition(id, person);

            double eatThreshold = _settings.Get(HungerEatThresholdSettingId);
            double drinkThreshold = _settings.Get(ThirstDrinkThresholdSettingId);
            double sleepThreshold = SleepEnergyThreshold(person, tick);

            bool currentGoalIsFood = person.Goal == PersonGoal.SeekingFood || person.Goal == PersonGoal.ToppingUpHomeStash;
            bool currentGoalIsWater = person.Goal == PersonGoal.SeekingWater;
            bool currentGoalIsSleep = person.Goal == PersonGoal.Sleeping;

            // Whichever need is lowest is served first - but a goal already under way keeps going (no thrashing) unless another need has become critical (0), which drops everything, the same as hunger at 0. Energy never reaches 0 while actually Sleeping (see ApplyEnergyDrain), so a sleeper is only ever dropped here by hunger or thirst.
            bool hungerIsCritical = person.Hunger <= 0.0 && !currentGoalIsFood;
            bool thirstIsCritical = person.Thirst <= 0.0 && !currentGoalIsWater;
            bool energyIsCritical = person.Energy <= 0.0 && !currentGoalIsSleep;

            if (hungerIsCritical || thirstIsCritical || energyIsCritical)
            {
                person.Goal = LowestNeedGoal(
                    hungerIsCritical ? person.Hunger : double.MaxValue,
                    thirstIsCritical ? person.Thirst : double.MaxValue,
                    energyIsCritical ? person.Energy : double.MaxValue);
            }
            else if (!currentGoalIsFood && !currentGoalIsWater && !currentGoalIsSleep)
            {
                bool hungry = person.Hunger < eatThreshold;
                bool thirsty = person.Thirst < drinkThreshold;
                bool sleepy = person.Energy < sleepThreshold;

                if (hungry || thirsty || sleepy)
                {
                    person.Goal = LowestNeedGoal(
                        hungry ? person.Hunger : double.MaxValue,
                        thirsty ? person.Thirst : double.MaxValue,
                        sleepy ? person.Energy : double.MaxValue);
                }
            }

            switch (person.Goal)
            {
                case PersonGoal.SeekingFood:
                    DecideSeekingFood(id, person, tick);
                    return;

                case PersonGoal.SeekingWater:
                    DecideSeekingWater(id, person, tick);
                    return;

                case PersonGoal.ToppingUpHomeStash:
                    DecideToppingUpHomeStash(id, person, tick);
                    return;

                case PersonGoal.ForagingForStockpile:
                    DecideForagingForStockpile(id, person, tick);
                    return;

                case PersonGoal.HaulingLooseItem:
                    DecideHaulingLooseItem(id, person, tick);
                    return;

                case PersonGoal.HaulingStockpileMove:
                    DecideHaulingStockpileMove(id, person, tick);
                    return;

                case PersonGoal.Sleeping:
                    DecideSleeping(id, person, tick);
                    return;

                case PersonGoal.Scouting:
                    DecideScouting(id, person, tick);
                    return;

                case PersonGoal.Building:
                    DecideBuilding(id, person, tick);
                    return;

                case PersonGoal.HaulingToConstructionSite:
                    DecideHaulingToConstructionSite(id, person, tick);
                    return;

                default:
                    if (person.IsCarryingAnything)
                    {
                        if (string.IsNullOrEmpty(person.ForagingItemId) || !person.CarriedItems.ContainsKey(person.ForagingItemId))
                        {
                            person.ForagingItemId = person.CarriedItems.Keys.OrderBy(k => k, StringComparer.Ordinal).First();
                        }

                        person.Goal = PersonGoal.ForagingForStockpile;
                        DecideNextAction(id, person, tick);
                        return;
                    }

                    // R26: a scout (real or, lacking one, the quiet stand-in) answers that call before anything else, as long as there's still something within range nobody's found.
                    if (ShouldThisPersonScout(id, person) && AnyUnfoundResourceWithinRange())
                    {
                        person.Goal = PersonGoal.Scouting;
                        LogDecision(person, "nothing more pressing - scouting for anything nobody's found yet.");
                        DecideNextAction(id, person, tick);
                        return;
                    }

                    // R27/R28: a Hauler looks for loose pickups, Move-order hauling and construction deliveries, nearest first (a tie favors the loose pickup, then the move order); a Forager looks for the top-ranked item some stockpile can take. None of these is anyone's job unless the crown hired them for it.
                    if (ShouldThisPersonHaul(id))
                    {
                        CellCoord haulSearchCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
                        bool foundLoose = TryFindNearestLooseItemForHauling(id, haulSearchCell, out EntityId looseItemToHaul, out CellCoord looseItemCell);
                        bool foundMove = TryFindNearestMoveOrderHaulingWork(id, haulSearchCell, out EntityId moveSourceZoneId, out EntityId moveTargetZoneId, out string moveItemId, out CellCoord moveApproachCell);
                        bool foundConstruction = TryFindNearestConstructionDeliveryWork(id, haulSearchCell, out EntityId deliverySourceZoneId, out EntityId deliverySiteId, out string deliveryItemId, out CellCoord deliveryApproachCell);

                        double looseDistance = foundLoose ? DistanceSquaredBetweenCells(haulSearchCell, looseItemCell) : double.PositiveInfinity;
                        double moveDistance = foundMove ? DistanceSquaredBetweenCells(haulSearchCell, moveApproachCell) : double.PositiveInfinity;
                        double constructionDistance = foundConstruction ? DistanceSquaredBetweenCells(haulSearchCell, deliveryApproachCell) : double.PositiveInfinity;

                        if (foundLoose && looseDistance <= moveDistance && looseDistance <= constructionDistance)
                        {
                            person.HaulingLooseItemId = looseItemToHaul;
                            person.Goal = PersonGoal.HaulingLooseItem;
                            LogDecision(person, $"a loose item at {looseItemCell} is fair game - hauling it before gathering anything.");
                            DecideNextAction(id, person, tick);
                            return;
                        }

                        if (foundMove && moveDistance <= constructionDistance)
                        {
                            person.MoveOrderSourceZoneId = moveSourceZoneId;
                            person.ForagingDeliveryZoneId = moveTargetZoneId;
                            person.ForagingItemId = moveItemId;
                            person.Goal = PersonGoal.HaulingStockpileMove;
                            LogDecision(person, $"stockpile {moveSourceZoneId} has a move order needing {moveItemId} hauled to {moveTargetZoneId} - taking it on before gathering anything.");
                            DecideNextAction(id, person, tick);
                            return;
                        }

                        if (foundConstruction)
                        {
                            person.ConstructionSourceZoneId = deliverySourceZoneId;
                            person.ConstructionSiteId = deliverySiteId;
                            person.ForagingItemId = deliveryItemId;
                            person.Goal = PersonGoal.HaulingToConstructionSite;
                            LogDecision(person, $"site {deliverySiteId} needs {deliveryItemId} hauled from stockpile {deliverySourceZoneId} - taking it on before gathering anything.");
                            DecideNextAction(id, person, tick);
                            return;
                        }
                    }

                    if (ShouldThisPersonForage(id))
                    {
                        string itemToForage = ChooseForagerPriorityItem();
                        if (!string.IsNullOrEmpty(itemToForage))
                        {
                            person.ForagingItemId = itemToForage;
                            person.Goal = PersonGoal.ForagingForStockpile;
                            DecideNextAction(id, person, tick);
                            return;
                        }
                    }

                    // R28: a Builder takes (or keeps) whatever site Construction currently has open for them.
                    if (ShouldThisPersonBuild(id))
                    {
                        EntityId? siteToBuild = BuilderWorkSiteProvider?.Invoke(id);
                        if (siteToBuild.HasValue)
                        {
                            person.ConstructionSiteId = siteToBuild;
                            person.Goal = PersonGoal.Building;
                            LogDecision(person, $"site {siteToBuild.Value} needs building - taking it on.");
                            DecideNextAction(id, person, tick);
                            return;
                        }
                    }

                    if (person.CurrentAction != null && person.CurrentAction.Kind == ActionKind.Idle)
                    {
                        StartWander(id, person, tick);
                    }
                    else
                    {
                        StartIdle(id, person, tick, "Resting for a moment.");
                    }

                    return;
            }
        }

        /// <summary>How far the stockpile-exit check will search, ring by ring, for a free cell outside every stockpile - generous, since a stockpile is never more than a few cells across.</summary>
        private const int StockpileExitSearchMaxRadiusCells = 12;

        /// <summary>
        /// R16: the one place that decides whether a free, non-stockpile
        /// cell exists nearby to step out to. Used by the single central
        /// check in ProcessPersonAction - stockpiles are drop-off and
        /// pick-up only, so nobody's Idle (or Waiting) action is ever
        /// allowed to actually run while they're standing inside one,
        /// no matter which goal, give-up path or failed walk put them
        /// there, and no matter whether that happened just now or was
        /// loaded from a save.
        /// </summary>
        private bool TryFindCellOutsideAnyStockpile(CellCoord from, EntityId selfId, out CellCoord exitCell)
        {
            exitCell = default;

            for (int radius = 1; radius <= StockpileExitSearchMaxRadiusCells; radius++)
            {
                foreach (CellCoord candidate in RingCells(from, radius))
                {
                    if (IsCellFreeForPerson(candidate, selfId) && !IsInsideAnyStockpile(candidate))
                    {
                        exitCell = candidate;
                        return true;
                    }
                }
            }

            return false;
        }

        private void DecideSeekingFood(EntityId id, PersonState person, long tick)
        {
            if (person.Hunger >= FullHunger)
            {
                int homeStashMinimum = (int)_settings.Get(HomeStashMinimumGrubsSettingId);
                if (person.LastAteFromMound && person.HomeBuildingId.HasValue && HomeStashGrubCount(person) < homeStashMinimum)
                {
                    LogDecision(person, "full after eating at a mound, and the home stash is low - topping it up.");
                    person.Goal = PersonGoal.ToppingUpHomeStash;
                    DecideNextAction(id, person, tick);
                    return;
                }

                LogDecision(person, "full - back to whatever comes next.");
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            string grubItemId = GrubItemId();
            if (person.CarriedAmountOf(grubItemId) > 0)
            {
                LogDecision(person, "eating from carried grubs, wherever I am.");
                person.EatingFromCarried = true;
                StartEatingAction(id, person, tick, "Eating a grub I'm carrying.");
                return;
            }

            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);

            if (person.TargetIsHome && IsAtHome(person, currentCell))
            {
                LogDecision(person, "eating from the home stash.");
                StartEatingAction(id, person, tick, "Eating from the home stash.");
                return;
            }

            if (!person.TargetIsHome && person.TargetZoneId.HasValue && IsInsideZone(currentCell, person.TargetZoneId.Value))
            {
                LogDecision(person, "eating from the stockpile.");
                StartEatingAction(id, person, tick, "Eating from the stockpile.");
                return;
            }

            if (person.TargetIsMound && IsAdjacentToMound(currentCell))
            {
                LogDecision(person, "digging up a grub to eat (adjacent to mound).");
                StartDiggingAction(id, person, tick, "Digging up a grub to eat.");
                return;
            }

            if (person.TargetLooseItemId.HasValue && _looseItemsModule.TryGetItem(person.TargetLooseItemId.Value, out LooseItemState targetLoosePile) && currentCell == targetLoosePile.Cell)
            {
                LogDecision(person, "eating a loose grub off the ground.");
                StartEatingAction(id, person, tick, "Eating a loose grub off the ground.");
                return;
            }

            if (!TryFindNearestFoodSource(id, person, currentCell, out CellCoord approachCell, out EntityId? zoneId, out bool isHome, out bool isMound, out EntityId? looseItemId))
            {
                LogDecision(person, "hungry, but no free food source right now - waiting for a spot to free up.");
                StartWaitingForSpot(id, person, tick);
                return;
            }

            person.TargetZoneId = zoneId;
            person.TargetIsHome = isHome;
            person.TargetIsMound = isMound;
            person.TargetLooseItemId = looseItemId;

            bool starving = person.Hunger <= 0.0;
            string thought = isHome
                ? (starving ? "Starving - rushing home to eat." : "Heading home to eat.")
                : isMound
                    ? (starving ? "Starving - digging up anything to eat." : "Off to dig up something to eat.")
                    : looseItemId.HasValue
                        ? (starving ? "Starving - rushing to a loose grub on the ground." : "Off to grab a loose grub off the ground.")
                        : (starving ? "Starving - rushing to the stockpile." : "Off to the stockpile to find something to eat.");
            LogDecision(person, $"heading to {(isHome ? "home" : isMound ? "a mound" : looseItemId.HasValue ? "a loose grub" : "a stockpile")} ({approachCell}) to eat - {thought}");
            StartWalk(id, person, approachCell, thought, tick);
        }

        /// <summary>R17: no carrying water and no home/stockpile source - the whole trip is just "walk to a free edge cell next to a non-dry pond, then drink," mirroring DecideSeekingFood without the home/stockpile/mound branches it doesn't need.</summary>
        private void DecideSeekingWater(EntityId id, PersonState person, long tick)
        {
            if (person.Thirst >= FullThirst)
            {
                LogDecision(person, "no longer thirsty - back to whatever comes next.");
                person.Goal = PersonGoal.None;
                person.TargetPondId = null;
                DecideNextAction(id, person, tick);
                return;
            }

            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);

            if (person.TargetPondId.HasValue && _pondsModule.TryGetPond(person.TargetPondId.Value, out PondState targetPond) &&
                targetPond.DrinksCurrent > 0 && IsAdjacentToPondWater(currentCell, targetPond))
            {
                LogDecision(person, "drinking.");
                StartDrinkingAction(id, person, tick, "Drinking.");
                return;
            }

            double maxDistanceMeters = _settings.Get(PathfindingMaxDistanceMetersSettingId);
            if (!TryFindNearestReachablePond(id, currentCell, maxDistanceMeters, out EntityId pondId, out CellCoord approachCell))
            {
                LogDecision(person, "thirsty, but no free pond right now - waiting for a spot to free up.");
                person.TargetPondId = null;
                StartWaitingForSpot(id, person, tick);
                return;
            }

            person.TargetPondId = pondId;

            bool parched = person.Thirst <= 0.0;
            string thought = parched ? "Parched - rushing to drink." : "Thirsty, going to drink.";
            LogDecision(person, $"heading to {approachCell} to drink - {thought}");
            StartWalk(id, person, approachCell, thought, tick);
        }

        /// <summary>
        /// R25/R26a: sleep, at home (founders and the Monarch sleep
        /// inside the keep - never on its door) or, with no home, on a
        /// free ground cell near the keep - at zero energy, wherever
        /// they're already standing, no matter what (unless that's
        /// exactly the home door, which still goes inside rather than
        /// stopping there). Ends once energy is full, or earlier if
        /// hunger or thirst reaches zero.
        /// </summary>
        private void DecideSleeping(EntityId id, PersonState person, long tick)
        {
            if (person.Energy >= FullEnergy)
            {
                LogDecision(person, "well rested - back to whatever comes next.");
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
            bool atHomeNow = IsAtHome(person, currentCell);

            if (person.Energy <= 0.0)
            {
                if (atHomeNow)
                {
                    LogDecision(person, "out of energy - heading inside to sleep.");
                    StartSleepingInsideAction(id, person, tick);
                }
                else
                {
                    LogDecision(person, "out of energy - sleeping right where I am.");
                    StartSleepingAction(id, person, tick, "Sleeping rough.");
                }

                return;
            }

            if (person.HomeBuildingId.HasValue && _buildingsModule.TryGetBuilding(person.HomeBuildingId.Value, out BuildingState home))
            {
                if (atHomeNow)
                {
                    LogDecision(person, "heading inside to sleep.");
                    StartSleepingInsideAction(id, person, tick);
                    return;
                }

                LogDecision(person, $"walking home ({home.DoorCell}) to sleep.");
                StartWalk(id, person, home.DoorCell, "Heading home to sleep.", tick);
                return;
            }

            if (IsValidGroundSleepCell(currentCell))
            {
                LogDecision(person, "sleeping on the ground.");
                StartSleepingAction(id, person, tick, "Sleeping rough.");
                return;
            }

            if (TryFindGroundSleepCell(id, out CellCoord groundCell))
            {
                LogDecision(person, $"walking to {groundCell} to sleep on the ground.");
                StartWalk(id, person, groundCell, "Off to sleep on the ground.", tick);
                return;
            }

            LogDecision(person, "nowhere to sleep right now - waiting for a spot to free up.");
            StartWaitingForSpot(id, person, tick);
        }

        #region R26: scouting

        /// <summary>R26: true if this person is the one who should be scouting right now - either they genuinely have the adventure ambition, or nobody alive does and they're the quiet stand-in (see GetActingScoutId).</summary>
        private bool ShouldThisPersonScout(EntityId id, PersonState person)
        {
            if (ScoutJobHolderPredicate != null)
            {
                return ScoutJobHolderPredicate(id);
            }

            return person.AdventureAmbition || GetActingScoutId() == id;
        }

        private bool ShouldThisPersonHaul(EntityId id) => HaulerJobHolderPredicate != null && HaulerJobHolderPredicate(id);

        private bool ShouldThisPersonForage(EntityId id) => ForagerJobHolderPredicate != null && ForagerJobHolderPredicate(id);

        private bool ShouldThisPersonBuild(EntityId id) => BuilderJobHolderPredicate != null && BuilderJobHolderPredicate(id);

        /// <summary>R27: the highest-ranked item on the Forager priority list that some crown stockpile currently has room for; null if none of them do.</summary>
        private string ChooseForagerPriorityItem()
        {
            IReadOnlyList<string> priority = ForagerPriorityItemsProvider?.Invoke();
            if (priority == null)
            {
                return null;
            }

            foreach (string itemId in priority)
            {
                foreach (KeyValuePair<EntityId, ZoneState> row in _zonesModule.Stockpiles)
                {
                    if (_zonesModule.GetRemainingRoomForItem(row.Key, itemId) > 0)
                    {
                        return itemId;
                    }
                }
            }

            return null;
        }

        /// <summary>R26: with nobody alive holding the real adventure ambition, the one person (never the Monarch) quietly standing in for it - the lowest entity Id among the living, for a deterministic, stable choice nobody else could also land on. Null once a real adventurer exists.</summary>
        private EntityId? GetActingScoutId()
        {
            EntityId? standIn = null;

            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                if (row.Value.AdventureAmbition)
                {
                    return null;
                }

                if (row.Value.Role != PersonRole.Monarch && (!standIn.HasValue || row.Key.Index < standIn.Value.Index))
                {
                    standIn = row.Key;
                }
            }

            return standIn;
        }

        /// <summary>R26: the item(s) finding this resource type reveals - a tree gives sticks; a stone gives rocks and flint, found together; a grub mound gives grubs; a pond gives water (ResourcesModule.WaterItemId - a placeholder, never a real carryable item). Empty for anything else.</summary>
        private string[] GivingItemsForResource(string resourceId)
        {
            if (resourceId == TreeResourceId)
            {
                ResourceContent tree = ResourceContentById(TreeResourceId);
                return tree != null && !tree.GatherItem.IsEmpty ? new[] { tree.GatherItem.Id } : Array.Empty<string>();
            }

            if (resourceId == StoneResourceId)
            {
                ResourceContent stone = ResourceContentById(StoneResourceId);
                if (stone == null)
                {
                    return Array.Empty<string>();
                }

                var items = new List<string>();
                if (!stone.GatherItem.IsEmpty)
                {
                    items.Add(stone.GatherItem.Id);
                }

                if (!stone.GatherBonusItem.IsEmpty)
                {
                    items.Add(stone.GatherBonusItem.Id);
                }

                return items.ToArray();
            }

            if (resourceId == GrubMoundResourceId)
            {
                ResourceContent mound = GrubMoundResourceContent();
                return mound != null && !mound.YieldedItem.IsEmpty ? new[] { mound.YieldedItem.Id } : Array.Empty<string>();
            }

            if (resourceId == PondResourceId)
            {
                return new[] { ResourcesModule.WaterItemId };
            }

            return Array.Empty<string>();
        }

        /// <summary>R26: true once every item this resource type gives has been found - also true (nothing to find) for a resource type that gives nothing at all.</summary>
        private bool IsResourceTypeFound(string resourceId)
        {
            string[] items = GivingItemsForResource(resourceId);
            if (items.Length == 0)
            {
                return true;
            }

            foreach (string itemId in items)
            {
                if (!_resourcesModule.IsFound(itemId))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>R26: whether any tree, stone, grub mound or pond within ScoutRangeMetersSettingId of the keep still has something unfound - the gate on whether anyone should be scouting at all.</summary>
        private bool AnyUnfoundResourceWithinRange()
        {
            if (!TryGetKeepDoorCell(out CellCoord keepDoor))
            {
                return false;
            }

            double rangeMeters = _settings.Get(ScoutRangeMetersSettingId);
            double cellSize = _mapModule.CellSizeMeters;
            double keepWorldX = (keepDoor.X + 0.5) * cellSize;
            double keepWorldZ = (keepDoor.Z + 0.5) * cellSize;
            double rangeSq = rangeMeters * rangeMeters;

            ChunkCoord keepChunk = _mapModule.CellToChunk(keepDoor);
            int chunkRadius = (int)Math.Ceiling(rangeMeters / _mapModule.ChunkSizeMeters) + 1;

            for (int radius = 0; radius <= chunkRadius; radius++)
            {
                foreach (ChunkCoord chunkCoord in ChunkRing(keepChunk, radius))
                {
                    ChunkData chunk = _mapModule.GetOrCreateChunk(chunkCoord);
                    foreach (ChunkPlacement placement in chunk.Placements)
                    {
                        string resourceId = ResourceIdForPlacementKind(placement.Kind);
                        if (IsResourceTypeFound(resourceId))
                        {
                            continue;
                        }

                        double placementWorldX = (placement.Cell.X + 0.5) * cellSize;
                        double placementWorldZ = (placement.Cell.Z + 0.5) * cellSize;
                        if (DistanceSquared(keepWorldX, keepWorldZ, placementWorldX, placementWorldZ) <= rangeSq)
                        {
                            return true;
                        }
                    }

                    foreach (EntityId pondId in _pondsModule.GetOrCreatePondsForChunk(chunkCoord))
                    {
                        if (IsResourceTypeFound(PondResourceId) || !_pondsModule.TryGetPond(pondId, out PondState pond))
                        {
                            continue;
                        }

                        if (DistanceSquared(keepWorldX, keepWorldZ, pond.CenterX, pond.CenterZ) <= rangeSq)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        private static string ResourceIdForPlacementKind(PlacementKind kind)
        {
            switch (kind)
            {
                case PlacementKind.Tree: return TreeResourceId;
                case PlacementKind.Stone: return StoneResourceId;
                case PlacementKind.GrubMound: return GrubMoundResourceId;
                default: return string.Empty;
            }
        }

        /// <summary>
        /// R26: a scout who isn't busy with their own needs - find anything
        /// close by nobody's found yet (checked every tick while walking,
        /// not just here - see ProcessPersonAction), or, with nothing left
        /// within range, stand down back to whatever comes next; otherwise
        /// walk the next leg of the widening loop outward from the keep.
        /// </summary>
        private void DecideScouting(EntityId id, PersonState person, long tick)
        {
            if (!TryGetKeepDoorCell(out CellCoord keepDoor))
            {
                person.Goal = PersonGoal.None;
                StartIdle(id, person, tick, "Nothing to scout from yet.");
                return;
            }

            if (!AnyUnfoundResourceWithinRange())
            {
                LogDecision(person, "nothing left nearby that nobody's found - back to whatever comes next.");
                person.Goal = PersonGoal.None;
                person.ScoutLoopRadiusMeters = 0.0;
                person.ScoutLoopAngleDegrees = 0.0;
                DecideNextAction(id, person, tick);
                return;
            }

            CellCoord target = NextScoutLoopTarget(person, keepDoor);
            LogDecision(person, $"scouting outward to {target}.");
            StartWalk(id, person, target, "Scouting.", tick);
            person.CurrentAction.SkillId = ScoutingSkillId;
        }

        /// <summary>R26: the next leg of this scout's widening loop around the keep - a fixed angle step at the current radius, growing the radius by a fixed step once a full sweep completes, wrapping back to the first ring past the scout range so a spot a previous sweep couldn't reach (someone else was there, say) gets retried.</summary>
        private CellCoord NextScoutLoopTarget(PersonState person, CellCoord keepDoor)
        {
            double stepMeters = Math.Max(1.0, _settings.Get(ScoutLoopStepMetersSettingId));
            double angleStepDegrees = Math.Max(1.0, _settings.Get(ScoutLoopAngleStepDegreesSettingId));
            double rangeMeters = _settings.Get(ScoutRangeMetersSettingId);
            double cellSize = _mapModule.CellSizeMeters;

            if (person.ScoutLoopRadiusMeters <= 0.0)
            {
                person.ScoutLoopRadiusMeters = stepMeters;
                person.ScoutLoopAngleDegrees = 0.0;
            }

            double keepWorldX = (keepDoor.X + 0.5) * cellSize;
            double keepWorldZ = (keepDoor.Z + 0.5) * cellSize;

            CellCoord lastCandidate = keepDoor;

            for (int attempt = 0; attempt < MaxScoutLoopAttempts; attempt++)
            {
                double angleRadians = person.ScoutLoopAngleDegrees * Math.PI / 180.0;
                double targetWorldX = Math.Clamp(keepWorldX + person.ScoutLoopRadiusMeters * Math.Cos(angleRadians), 0.0, _mapModule.WorldWidthMeters - cellSize * 0.5);
                double targetWorldZ = Math.Clamp(keepWorldZ + person.ScoutLoopRadiusMeters * Math.Sin(angleRadians), 0.0, _mapModule.WorldDepthMeters - cellSize * 0.5);
                CellCoord candidate = _mapModule.WorldToCell(targetWorldX, targetWorldZ);
                lastCandidate = candidate;

                person.ScoutLoopAngleDegrees += angleStepDegrees;
                if (person.ScoutLoopAngleDegrees >= 360.0)
                {
                    person.ScoutLoopAngleDegrees -= 360.0;
                    person.ScoutLoopRadiusMeters += stepMeters;
                    if (person.ScoutLoopRadiusMeters > rangeMeters)
                    {
                        person.ScoutLoopRadiusMeters = stepMeters;
                    }
                }

                if (IsCellFreeForPerson(candidate))
                {
                    return candidate;
                }
            }

            return lastCandidate;
        }

        /// <summary>R26: the first not-yet-found resource type within ScoutFoundRadiusMetersSettingId of worldX/worldZ, if any - checked every tick a scout is walking (see ProcessPersonAction), not just at each waypoint, so passing close by something finds it even mid-leg.</summary>
        private bool TryFindUnfoundResourceNearby(double worldX, double worldZ, out string foundResourceId)
        {
            foundResourceId = null;
            double radiusMeters = _settings.Get(ScoutFoundRadiusMetersSettingId);
            double radiusSq = radiusMeters * radiusMeters;
            CellCoord here = _mapModule.WorldToCell(worldX, worldZ);
            ChunkCoord hereChunk = _mapModule.CellToChunk(here);
            double cellSize = _mapModule.CellSizeMeters;

            for (int radius = 0; radius <= ScoutFoundSearchChunkRadius; radius++)
            {
                foreach (ChunkCoord chunkCoord in ChunkRing(hereChunk, radius))
                {
                    ChunkData chunk = _mapModule.GetOrCreateChunk(chunkCoord);
                    foreach (ChunkPlacement placement in chunk.Placements)
                    {
                        string resourceId = ResourceIdForPlacementKind(placement.Kind);
                        if (IsResourceTypeFound(resourceId))
                        {
                            continue;
                        }

                        double placementWorldX = (placement.Cell.X + 0.5) * cellSize;
                        double placementWorldZ = (placement.Cell.Z + 0.5) * cellSize;
                        if (DistanceSquared(worldX, worldZ, placementWorldX, placementWorldZ) <= radiusSq)
                        {
                            foundResourceId = resourceId;
                            return true;
                        }
                    }

                    foreach (EntityId pondId in _pondsModule.GetOrCreatePondsForChunk(chunkCoord))
                    {
                        if (IsResourceTypeFound(PondResourceId) || !_pondsModule.TryGetPond(pondId, out PondState pond))
                        {
                            continue;
                        }

                        if (DistanceSquared(worldX, worldZ, pond.CenterX, pond.CenterZ) <= radiusSq)
                        {
                            foundResourceId = PondResourceId;
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>R26: records every one of resourceId's giving items as found by this person right now - a decision log line, the matching Resources discovery entry (reusing the existing discovery hookup), and (once, for every item newly found together) the ResourceFoundByScouting popup.</summary>
        private void RecordScoutingFind(PersonState person, string resourceId, long tick)
        {
            var newlyFoundDisplayNames = new List<string>();

            foreach (string itemId in GivingItemsForResource(resourceId))
            {
                if (_resourcesModule.TryRecordFind(itemId, person.Name, tick))
                {
                    newlyFoundDisplayNames.Add(DisplayNameForItem(itemId));
                    PostResourceHarvested(resourceId);
                }
            }

            if (newlyFoundDisplayNames.Count == 0)
            {
                return;
            }

            string resourceDisplayName = ResourceContentById(resourceId)?.DisplayName ?? resourceId;
            LogDecision(person, $"found {resourceDisplayName}: {string.Join(" and ", newlyFoundDisplayNames)} can now be harvested.");
            ResourceFoundByScouting?.Invoke(person.Name, resourceDisplayName, newlyFoundDisplayNames.ToArray());
        }

        /// <summary>R26: fired once per resource a scout finds (never for a later find of the same resource) - the finder's name, the resource's own display name, and the display names of every item newly found with it (e.g. "Stone" -> ["Rock", "Flint"]). The Presentation layer's popup comes from this.</summary>
        public event Action<string, string, string[]> ResourceFoundByScouting;

        #endregion

        private void DecideToppingUpHomeStash(EntityId id, PersonState person, long tick)
        {
            string grubItemId = GrubItemId();
            int carryCapacity = ItemCarryAmount(grubItemId);
            int carriedGrubs = person.CarriedAmountOf(grubItemId);
            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);

            if (carriedGrubs < carryCapacity)
            {
                if (IsAdjacentToMound(currentCell))
                {
                    LogDecision(person, "digging extra grubs to take home (adjacent to mound).");
                    StartDiggingAction(id, person, tick, "Digging extra grubs to take home.");
                    return;
                }

                double maxDistanceMeters = _settings.Get(PathfindingMaxDistanceMetersSettingId);
                if (TryFindNearestReachableMound(id, currentCell, maxDistanceMeters, out CellCoord moundApproach))
                {
                    LogDecision(person, $"walking to mound approach {moundApproach} to dig extra grubs for home.");
                    StartWalk(id, person, moundApproach, "Off to dig extra grubs to take home.", tick);
                    return;
                }

                LogDecision(person, "no free mound spot to top up the home stash - waiting for a spot to free up.");
                StartWaitingForSpot(id, person, tick);
                return;
            }

            if (!person.HomeBuildingId.HasValue || !_buildingsModule.TryGetBuilding(person.HomeBuildingId.Value, out BuildingState home))
            {
                LogDecision(person, "no home to take grubs to - giving up on topping up.");
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            if (currentCell == home.DoorCell)
            {
                LogDecision(person, $"depositing {carriedGrubs} {grubItemId} into the home stash.");
                DepositIntoHomeStash(person.HomeBuildingId.Value, grubItemId, carriedGrubs);
                person.RemoveCarried(grubItemId, carriedGrubs);
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            LogDecision(person, $"walking home ({home.DoorCell}) to drop off {carriedGrubs} {grubItemId}.");
            StartWalk(id, person, home.DoorCell, "Taking grubs home.", tick);
        }

        private void DecideForagingForStockpile(EntityId id, PersonState person, long tick)
        {
            string itemId = person.ForagingItemId;
            if (string.IsNullOrEmpty(itemId))
            {
                // Shouldn't happen (ForagingItemId is set whenever this goal starts), but fall back to grub rather than get stuck.
                itemId = GrubItemId();
                person.ForagingItemId = itemId;
            }

            double maxDistanceMeters = _settings.Get(PathfindingMaxDistanceMetersSettingId);
            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);

            int carryCapacity = ItemCarryAmount(itemId);

            bool haveValidTarget = person.ForagingDeliveryZoneId.HasValue && _zonesModule.TryGetZone(person.ForagingDeliveryZoneId.Value, out ZoneState _);
            if (!haveValidTarget)
            {
                if (!TryFindNearestStockpileWithRoom(id, currentCell, itemId, maxDistanceMeters, out EntityId zoneId, out CellCoord _))
                {
                    // R23: no stockpile anywhere will take it right now (Don't store, full, or none exist) - unlike the treasury-can't-pay case above, there is no home fallback here; drop it as a loose item and carry on with the day.
                    if (person.IsCarryingAnything)
                    {
                        DropAllCarriedItemsAsLoose(person, currentCell);
                        LogDecision(person, $"no stockpile will take {itemId} - dropped it here and moving on.");
                        person.Goal = PersonGoal.None;
                        person.ForagingItemId = string.Empty;
                        DecideNextAction(id, person, tick);
                        return;
                    }

                    LogDecision(person, $"no stockpile needs {itemId} right now.");
                    person.Goal = PersonGoal.None;
                    person.ForagingItemId = string.Empty;
                    StartIdle(id, person, tick, "No stockpile needs anything I could gather right now.");
                    return;
                }

                person.ForagingDeliveryZoneId = zoneId;
                LogDecision(person, $"chose stockpile {zoneId} as the delivery target for {itemId}.");
            }

            EntityId targetZoneId = person.ForagingDeliveryZoneId.Value;
            int remainingRoom = _zonesModule.GetRemainingRoomForItem(targetZoneId, itemId);
            int stillWantToGather = Math.Max(0, Math.Min(carryCapacity - person.CarriedAmountOf(itemId), remainingRoom));

            if (stillWantToGather > 0)
            {
                bool startedGathering = itemId == GrubItemId()
                    ? TryStartOrWalkToMound(id, person, currentCell, maxDistanceMeters, tick)
                    : TryStartOrWalkToGatherSite(id, person, currentCell, maxDistanceMeters, itemId, tick);

                if (startedGathering)
                {
                    return;
                }

                if (!person.IsCarryingAnything)
                {
                    LogDecision(person, $"no free spot to gather {itemId} - waiting for a spot to free up.");
                    StartWaitingForSpot(id, person, tick);
                    return;
                }

                // No spot reachable, but carrying something already - deliver what we have instead of giving up entirely.
            }

            if (IsInsideZone(currentCell, targetZoneId))
            {
                DeliverCarriedGoods(person, targetZoneId, tick);
                person.ForagingDeliveryZoneId = null;
                person.Goal = PersonGoal.None;
                person.ForagingItemId = string.Empty;
                DecideNextAction(id, person, tick);
                return;
            }

            if (!_zonesModule.TryGetZone(targetZoneId, out ZoneState targetZone))
            {
                // R23: the stockpile vanished out from under this trip (deleted mid-walk) - clear the target and immediately retry, the same as any other refusal; this method's own search above will either find another stockpile or, finding none, drop the load as a loose item.
                LogDecision(person, "the stockpile is gone - looking for another.");
                person.ForagingDeliveryZoneId = null;
                DecideForagingForStockpile(id, person, tick);
                return;
            }

            CellCoord? deliverCell = TryPickApproachCellForDelivery(targetZoneId, targetZone, itemId, _randomService.GetStream(ActionsStreamName), _mapModule.CellSizeMeters, id);
            if (!deliverCell.HasValue)
            {
                LogDecision(person, "no free cell at the stockpile - waiting for a spot to free up.");
                person.ForagingDeliveryZoneId = null;
                StartWaitingForSpot(id, person, tick);
                return;
            }

            LogDecision(person, $"walking to stockpile cell {deliverCell.Value} to drop off carried goods.");
            StartWalk(id, person, deliverCell.Value, "Carrying goods to the stockpile.", tick);
        }

        /// <summary>R23: drops every carried item on the ground near cell (LooseItemsModule picks the exact spot) and clears what was carried - the last resort when no stockpile anywhere will take a delivery.</summary>
        private void DropAllCarriedItemsAsLoose(PersonState person, CellCoord cell)
        {
            foreach (KeyValuePair<string, int> carried in person.CarriedItems)
            {
                if (carried.Value > 0)
                {
                    _looseItemsModule.DropItem(carried.Key, carried.Value, cell);
                }
            }

            person.CarriedItems.Clear();
        }

        /// <summary>
        /// R23: fair-game hauling work - the nearest loose item, within
        /// the haul-reach setting, that some stockpile currently has room
        /// for and nobody else is already headed to (one person per pile
        /// at a time, via the same _reservedCells registry every other
        /// goal's target cell uses).
        /// </summary>
        private bool TryFindNearestLooseItemForHauling(EntityId selfId, CellCoord startCell, out EntityId looseItemId, out CellCoord pileCell)
        {
            looseItemId = default;
            pileCell = default;

            double maxDistanceMeters = _settings.Get(LooseItemHaulReachMetersSettingId);
            double cellSize = _mapModule.CellSizeMeters;
            double startWorldX = (startCell.X + 0.5) * cellSize;
            double startWorldZ = (startCell.Z + 0.5) * cellSize;

            List<KeyValuePair<EntityId, LooseItemState>> ordered = _looseItemsModule.Items
                .Where(row => row.Value.Amount > 0
                    && !(_reservedCells.TryGetValue(row.Value.Cell, out EntityId reservedBy) && reservedBy != selfId)
                    && _zonesModule.Stockpiles.Any(z => _zonesModule.GetRemainingRoomForItem(z.Key, row.Value.ItemContentId) > 0))
                .OrderBy(row => DistanceSquared(startWorldX, startWorldZ, (row.Value.Cell.X + 0.5) * cellSize, (row.Value.Cell.Z + 0.5) * cellSize))
                .ToList();

            foreach (KeyValuePair<EntityId, LooseItemState> row in ordered)
            {
                double worldX = (row.Value.Cell.X + 0.5) * cellSize;
                double worldZ = (row.Value.Cell.Z + 0.5) * cellSize;
                if (DistanceSquared(startWorldX, startWorldZ, worldX, worldZ) > maxDistanceMeters * maxDistanceMeters)
                {
                    break;
                }

                List<CellCoord> path = CellPathFinder.FindPath(startCell, row.Value.Cell, maxDistanceMeters, cellSize, CellTraversalCost);
                if (path == null)
                {
                    continue;
                }

                looseItemId = row.Key;
                pileCell = row.Value.Cell;
                return true;
            }

            return false;
        }

        private void DecideHaulingLooseItem(EntityId id, PersonState person, long tick)
        {
            if (!person.HaulingLooseItemId.HasValue || !_looseItemsModule.TryGetItem(person.HaulingLooseItemId.Value, out LooseItemState pile) || pile.Amount <= 0)
            {
                LogDecision(person, "the loose item is gone - back to whatever comes next.");
                person.HaulingLooseItemId = null;
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
            if (currentCell == pile.Cell)
            {
                LogDecision(person, "picking up the loose item.");
                StartHaulingAction(id, person, tick, "Picking up a loose item.");
                return;
            }

            LogDecision(person, $"walking to {pile.Cell} to pick up a loose item.");
            StartWalk(id, person, pile.Cell, "Off to pick up a loose item.", tick);
        }

        private void StartHaulingAction(EntityId id, PersonState person, long tick, string thought)
        {
            int skillLevel = person.Skills.TryGetValue(HaulingSkillId, out int level) ? level : 1;
            double unskilledMinutes = _settings.Get(HaulingPickupTimeUnskilledMinutesSettingId);
            double skilledMinutes = _settings.Get(HaulingPickupTimeSkilledMinutesSettingId);
            double masterMinutes = _settings.Get(HaulingPickupTimeMasterMinutesSettingId);
            double minutes = HarvestTimeBlend.BlendMinutes(skillLevel, unskilledMinutes, skilledMinutes, masterMinutes);
            minutes = ApplyComfortWorkSlowdown(minutes, person);
            long durationTicks = Math.Max(1, (long)Math.Round(minutes * CalendarConstants.TicksPerMinute));

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Haul,
                Thought = thought,
                StartTick = tick,
                DurationTicks = durationTicks,
                SkillId = HaulingSkillId,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.Haul);
        }

        /// <summary>
        /// R24: fair-game Move-order hauling work - the nearest active
        /// (not held) Move order this person can reach, that still holds
        /// an item its target currently accepts, picking that item and an
        /// approach cell next to the source spot RemoveItemFromStockpile
        /// would actually take from (same rule as eating from a
        /// stockpile). Nearest by the source zone's centroid, same as
        /// TryFindNearestStockpileWithRoom.
        /// </summary>
        private bool TryFindNearestMoveOrderHaulingWork(EntityId selfId, CellCoord startCell, out EntityId sourceZoneId, out EntityId targetZoneId, out string itemContentId, out CellCoord approachCell)
        {
            sourceZoneId = default;
            targetZoneId = default;
            itemContentId = null;
            approachCell = default;

            double maxDistanceMeters = _settings.Get(PathfindingMaxDistanceMetersSettingId);
            double cellSize = _mapModule.CellSizeMeters;
            double startWorldX = (startCell.X + 0.5) * cellSize;
            double startWorldZ = (startCell.Z + 0.5) * cellSize;
            SimRandom random = _randomService.GetStream(ActionsStreamName);

            List<KeyValuePair<EntityId, ZoneState>> ordered = _zonesModule.Stockpiles
                .Where(row => row.Value.MoveOrder != null && row.Value.MoveOrder.HoldReason == null)
                .OrderBy(row => DistanceSquared(startWorldX, startWorldZ, row.Value.CenterX, row.Value.CenterZ))
                .ToList();

            foreach (KeyValuePair<EntityId, ZoneState> row in ordered)
            {
                EntityId candidateTargetId = row.Value.MoveOrder.TargetZoneId;
                if (!_zonesModule.TryFindMovableItem(row.Key, candidateTargetId, out string candidateItemId))
                {
                    continue;
                }

                CellCoord? cell = TryPickApproachCellForEating(row.Key, row.Value, candidateItemId, random, cellSize, selfId);
                if (!cell.HasValue)
                {
                    continue;
                }

                List<CellCoord> path = CellPathFinder.FindPath(startCell, cell.Value, maxDistanceMeters, cellSize, CellTraversalCost);
                if (path == null)
                {
                    continue;
                }

                sourceZoneId = row.Key;
                targetZoneId = candidateTargetId;
                itemContentId = candidateItemId;
                approachCell = cell.Value;
                return true;
            }

            return false;
        }

        private void DecideHaulingStockpileMove(EntityId id, PersonState person, long tick)
        {
            string itemId = person.ForagingItemId;

            // R24: MoveOrderSourceZoneId is cleared the instant a pickup Haul action completes (see ApplyActionCompletionEffects), on the way to handing off to ForagingForStockpile for delivery - reaching here right after that, now carrying the item, means exactly that handoff: Goal drops to None (keeping ForagingItemId/ForagingDeliveryZoneId, already preset to this order's target) and DecideNextAction's default case picks ForagingForStockpile straight back up. Reaching here with nothing carried means the source/order was never usable to begin with - a genuine give-up, clearing every field.
            if (!person.MoveOrderSourceZoneId.HasValue)
            {
                if (!string.IsNullOrEmpty(itemId) && person.CarriedAmountOf(itemId) > 0)
                {
                    person.Goal = PersonGoal.None;
                    DecideNextAction(id, person, tick);
                    return;
                }

                LogDecision(person, "the stockpile move's source has nothing left to take - back to whatever comes next.");
                person.ForagingItemId = string.Empty;
                person.ForagingDeliveryZoneId = null;
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            if (!_zonesModule.TryGetZone(person.MoveOrderSourceZoneId.Value, out ZoneState source) || string.IsNullOrEmpty(itemId) || _zonesModule.GetStockpileItemInfo(person.MoveOrderSourceZoneId.Value, itemId).Amount <= 0)
            {
                LogDecision(person, "the stockpile move's source is gone - back to whatever comes next.");
                person.MoveOrderSourceZoneId = null;
                person.ForagingItemId = string.Empty;
                person.ForagingDeliveryZoneId = null;
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            EntityId sourceZoneId = person.MoveOrderSourceZoneId.Value;
            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);

            if (IsInsideZone(currentCell, sourceZoneId))
            {
                LogDecision(person, $"taking {itemId} from the stockpile to move it to another stockpile.");
                StartHaulingAction(id, person, tick, "Taking goods to move to another stockpile.");
                return;
            }

            CellCoord? approachCell = TryPickApproachCellForEating(sourceZoneId, source, itemId, _randomService.GetStream(ActionsStreamName), _mapModule.CellSizeMeters, id);
            if (!approachCell.HasValue)
            {
                LogDecision(person, "no free cell at the stockpile to pick up from - waiting for a spot to free up.");
                StartWaitingForSpot(id, person, tick);
                return;
            }

            LogDecision(person, $"walking to {approachCell.Value} to pick up {itemId} to move.");
            StartWalk(id, person, approachCell.Value, "Off to pick up goods to move to another stockpile.", tick);
        }

        /// <summary>
        /// R28: fair-game construction-delivery work - every outstanding
        /// (site, item) need Construction currently reports (oldest site
        /// first), matched against every stockpile currently holding a
        /// lock on that item, picking the nearest reachable one. Nearest
        /// by its approach cell, compared against loose and Move-order
        /// hauling work the same way those two already compare to each
        /// other.
        /// </summary>
        private bool TryFindNearestConstructionDeliveryWork(EntityId selfId, CellCoord startCell, out EntityId sourceZoneId, out EntityId siteId, out string itemContentId, out CellCoord approachCell)
        {
            sourceZoneId = default;
            siteId = default;
            itemContentId = null;
            approachCell = default;

            if (ConstructionDeliveryNeedsProvider == null)
            {
                return false;
            }

            IReadOnlyList<ConstructionDeliveryNeed> needs = ConstructionDeliveryNeedsProvider();
            if (needs == null || needs.Count == 0)
            {
                return false;
            }

            double maxDistanceMeters = _settings.Get(PathfindingMaxDistanceMetersSettingId);
            double cellSize = _mapModule.CellSizeMeters;
            SimRandom random = _randomService.GetStream(ActionsStreamName);

            foreach (ConstructionDeliveryNeed need in needs)
            {
                List<EntityId> candidateZones = _zonesModule.GetZonesWithLockedAmount(need.ItemId).ToList();

                foreach (EntityId candidateZoneId in candidateZones)
                {
                    if (!_zonesModule.TryGetZone(candidateZoneId, out ZoneState zone))
                    {
                        continue;
                    }

                    CellCoord? cell = TryPickApproachCellForEating(candidateZoneId, zone, need.ItemId, random, cellSize, selfId);
                    if (!cell.HasValue)
                    {
                        continue;
                    }

                    List<CellCoord> path = CellPathFinder.FindPath(startCell, cell.Value, maxDistanceMeters, cellSize, CellTraversalCost);
                    if (path == null)
                    {
                        continue;
                    }

                    sourceZoneId = candidateZoneId;
                    siteId = need.SiteId;
                    itemContentId = need.ItemId;
                    approachCell = cell.Value;
                    return true;
                }
            }

            return false;
        }

        private void DecideBuilding(EntityId id, PersonState person, long tick)
        {
            if (!person.ConstructionSiteId.HasValue)
            {
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            EntityId siteId = person.ConstructionSiteId.Value;
            (CellCoord MinCell, int Width, int Depth)? footprint = ConstructionSiteFootprintProvider?.Invoke(siteId);
            if (!footprint.HasValue)
            {
                LogDecision(person, "the building site is gone - back to whatever comes next.");
                ConstructionBuilderStoppedHandler?.Invoke(id);
                person.ConstructionSiteId = null;
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
            if (IsCellAdjacentToFootprint(currentCell, footprint.Value.MinCell, footprint.Value.Width, footprint.Value.Depth))
            {
                LogDecision(person, "working on the building site.");
                StartBuildingAction(id, person, tick);
                return;
            }

            CellCoord? standCell = TryFindFreeCellAdjacentToFootprint(footprint.Value.MinCell, footprint.Value.Width, footprint.Value.Depth, currentCell, id);
            if (!standCell.HasValue)
            {
                LogDecision(person, "no free cell next to the building site - waiting for a spot to free up.");
                StartWaitingForSpot(id, person, tick);
                return;
            }

            LogDecision(person, $"walking to {standCell.Value} to work on the building site.");
            StartWalk(id, person, standCell.Value, "Off to work on a building site.", tick);
        }

        private void StartBuildingAction(EntityId id, PersonState person, long tick)
        {
            int skillLevel = person.Skills.TryGetValue(ConstructionSkillId, out int level) ? level : 1;
            double chunkMinutes = _settings.Get(WorkChunkMinutesSettingId);

            double unskilledMinutes = chunkMinutes;
            double skilledMinutes = chunkMinutes;
            double masterMinutes = chunkMinutes;

            (double Unskilled, double Skilled, double Master)? hours = person.ConstructionSiteId.HasValue ? ConstructionWorkHoursProvider?.Invoke(person.ConstructionSiteId.Value) : null;
            if (hours.HasValue && hours.Value.Unskilled > 0)
            {
                skilledMinutes = chunkMinutes * (hours.Value.Skilled / hours.Value.Unskilled);
                masterMinutes = chunkMinutes * (hours.Value.Master / hours.Value.Unskilled);
            }

            double minutes = HarvestTimeBlend.BlendMinutes(skillLevel, unskilledMinutes, skilledMinutes, masterMinutes);
            minutes = ApplyComfortWorkSlowdown(minutes, person);
            long durationTicks = Math.Max(1, (long)Math.Round(minutes * CalendarConstants.TicksPerMinute));

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Build,
                Thought = "Working on a building site.",
                StartTick = tick,
                DurationTicks = durationTicks,
                SkillId = ConstructionSkillId,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.Build);
        }

        private void DecideHaulingToConstructionSite(EntityId id, PersonState person, long tick)
        {
            string itemId = person.ForagingItemId;

            if (!person.ConstructionSiteId.HasValue)
            {
                LogDecision(person, "the building site is gone - back to whatever comes next.");
                person.ConstructionSourceZoneId = null;
                person.ForagingItemId = string.Empty;
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            EntityId siteId = person.ConstructionSiteId.Value;

            if (person.ConstructionSourceZoneId.HasValue)
            {
                EntityId sourceZoneId = person.ConstructionSourceZoneId.Value;
                if (!_zonesModule.TryGetZone(sourceZoneId, out ZoneState source) || string.IsNullOrEmpty(itemId) || _zonesModule.GetLockedAmount(sourceZoneId, itemId) <= 0)
                {
                    LogDecision(person, "the material to deliver is no longer there - back to whatever comes next.");
                    person.ConstructionSourceZoneId = null;
                    person.ConstructionSiteId = null;
                    person.ForagingItemId = string.Empty;
                    person.Goal = PersonGoal.None;
                    DecideNextAction(id, person, tick);
                    return;
                }

                CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
                if (IsInsideZone(currentCell, sourceZoneId))
                {
                    LogDecision(person, $"taking {itemId} from the stockpile to deliver to a building site.");
                    StartHaulingAction(id, person, tick, "Taking materials to a building site.");
                    return;
                }

                CellCoord? approachCell = TryPickApproachCellForEating(sourceZoneId, source, itemId, _randomService.GetStream(ActionsStreamName), _mapModule.CellSizeMeters, id);
                if (!approachCell.HasValue)
                {
                    LogDecision(person, "no free cell at the stockpile to pick up from - waiting for a spot to free up.");
                    StartWaitingForSpot(id, person, tick);
                    return;
                }

                LogDecision(person, $"walking to {approachCell.Value} to pick up {itemId} for a building site.");
                StartWalk(id, person, approachCell.Value, "Off to pick up materials for a building site.", tick);
                return;
            }

            if (string.IsNullOrEmpty(itemId) || person.CarriedAmountOf(itemId) <= 0)
            {
                LogDecision(person, "nothing left to deliver - back to whatever comes next.");
                person.ConstructionSiteId = null;
                person.ForagingItemId = string.Empty;
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            (CellCoord MinCell, int Width, int Depth)? footprint = ConstructionSiteFootprintProvider?.Invoke(siteId);
            if (!footprint.HasValue)
            {
                LogDecision(person, "the building site is gone - dropping what was being carried.");
                CellCoord dropCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
                DropAllCarriedItemsAsLoose(person, dropCell);
                person.ConstructionSiteId = null;
                person.ForagingItemId = string.Empty;
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            CellCoord current = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
            if (IsCellAdjacentToFootprint(current, footprint.Value.MinCell, footprint.Value.Width, footprint.Value.Depth))
            {
                int amount = person.CarriedAmountOf(itemId);
                person.RemoveCarried(itemId, amount);
                ConstructionMaterialDeliveredHandler?.Invoke(siteId, itemId, amount);
                LogDecision(person, $"delivering {itemId} to the building site.");
                person.ForagingItemId = string.Empty;
                person.ConstructionSiteId = null;
                person.Goal = PersonGoal.None;
                DecideNextAction(id, person, tick);
                return;
            }

            CellCoord? standCell = TryFindFreeCellAdjacentToFootprint(footprint.Value.MinCell, footprint.Value.Width, footprint.Value.Depth, current, id);
            if (!standCell.HasValue)
            {
                LogDecision(person, "no free cell next to the building site to deliver from - waiting for a spot to free up.");
                StartWaitingForSpot(id, person, tick);
                return;
            }

            LogDecision(person, $"walking to {standCell.Value} to deliver {itemId} to the building site.");
            StartWalk(id, person, standCell.Value, "Off to deliver materials to a building site.", tick);
        }

        /// <summary>R28: true for a cell in the one-cell ring just outside a footprint rectangle (where a Builder stands, or a Hauler delivers from) - never a cell the footprint itself covers.</summary>
        private static bool IsCellAdjacentToFootprint(CellCoord cell, CellCoord minCell, int width, int depth)
        {
            bool withinExpandedX = cell.X >= minCell.X - 1 && cell.X <= minCell.X + width;
            bool withinExpandedZ = cell.Z >= minCell.Z - 1 && cell.Z <= minCell.Z + depth;
            bool insideFootprint = cell.X >= minCell.X && cell.X < minCell.X + width && cell.Z >= minCell.Z && cell.Z < minCell.Z + depth;
            return withinExpandedX && withinExpandedZ && !insideFootprint;
        }

        /// <summary>R28: the free perimeter cell (the one-cell ring just outside a footprint) nearest fromCell - where a Builder stands to work, or a Hauler stands to deliver; null if every such cell is taken.</summary>
        private CellCoord? TryFindFreeCellAdjacentToFootprint(CellCoord minCell, int width, int depth, CellCoord fromCell, EntityId selfId)
        {
            CellCoord? best = null;
            double bestDistance = double.PositiveInfinity;

            for (int x = minCell.X - 1; x <= minCell.X + width; x++)
            {
                for (int z = minCell.Z - 1; z <= minCell.Z + depth; z++)
                {
                    var cell = new CellCoord(x, z);
                    if (!IsCellAdjacentToFootprint(cell, minCell, width, depth) || !IsCellFreeForPerson(cell, selfId))
                    {
                        continue;
                    }

                    double distance = DistanceSquaredBetweenCells(fromCell, cell);
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = cell;
                    }
                }
            }

            return best;
        }

        private bool TryStartOrWalkToMound(EntityId id, PersonState person, CellCoord currentCell, double maxDistanceMeters, long tick)
        {
            if (IsAdjacentToMound(currentCell))
            {
                LogDecision(person, "digging grubs for the stockpile (adjacent to mound).");
                StartDiggingAction(id, person, tick, "Digging grubs for the stockpile.");
                return true;
            }

            if (TryFindNearestReachableMound(id, currentCell, maxDistanceMeters, out CellCoord moundApproach))
            {
                LogDecision(person, $"walking to mound approach {moundApproach} to dig grubs for the stockpile.");
                StartWalk(id, person, moundApproach, "Off to dig grubs for the stockpile.", tick);
                return true;
            }

            return false;
        }

        /// <summary>R15: the tree/stone counterpart to TryStartOrWalkToMound - gathers on the spot if already within radius of a matching resource, else walks toward the nearest one with room under its gatherMaxConcurrent limit.</summary>
        private bool TryStartOrWalkToGatherSite(EntityId id, PersonState person, CellCoord currentCell, double maxDistanceMeters, string itemId, long tick)
        {
            if (!TryGetGatherSiteInfo(itemId, out GatherSiteInfo info))
            {
                return false;
            }

            if (IsWithinGatherRadius(currentCell, info.Kind, info.FootprintCells, info.RadiusMeters))
            {
                LogDecision(person, $"gathering {itemId} nearby.");
                StartGatheringAction(id, person, tick, $"Gathering {DisplayNameForItem(itemId)}.", itemId, info);
                return true;
            }

            if (TryFindNearestReachableGatherSite(id, currentCell, maxDistanceMeters, info, out CellCoord approach))
            {
                LogDecision(person, $"walking to {approach} to gather {itemId}.");
                StartWalk(id, person, approach, $"Off to gather {DisplayNameForItem(itemId)}.", tick);
                return true;
            }

            return false;
        }

        private bool TryFindNearestFoodSource(EntityId selfId, PersonState person, CellCoord startCell, out CellCoord approachCell, out EntityId? zoneId, out bool isHome, out bool isMound, out EntityId? looseItemId)
        {
            approachCell = default;
            zoneId = null;
            isHome = false;
            isMound = false;
            looseItemId = null;

            double maxDistanceMeters = _settings.Get(PathfindingMaxDistanceMetersSettingId);
            double cellSize = _mapModule.CellSizeMeters;
            string grubItemId = GrubItemId();
            SimRandom random = _randomService.GetStream(ActionsStreamName);

            double startWorldX = (startCell.X + 0.5) * cellSize;
            double startWorldZ = (startCell.Z + 0.5) * cellSize;

            var candidates = new List<(double DistanceSq, CellCoord Approach, EntityId? ZoneId, bool IsHome, bool IsMound, EntityId? LooseItemId)>();

            foreach (KeyValuePair<EntityId, ZoneState> row in _zonesModule.Stockpiles)
            {
                (int amount, bool storeOnly, _) = _zonesModule.GetStockpileItemInfo(row.Key, grubItemId);
                if (amount <= 0 || storeOnly)
                {
                    continue;
                }

                CellCoord? cell = TryPickApproachCellForEating(row.Key, row.Value, grubItemId, random, cellSize, selfId);
                if (!cell.HasValue)
                {
                    continue;
                }

                candidates.Add((DistanceSquared(startWorldX, startWorldZ, row.Value.CenterX, row.Value.CenterZ), cell.Value, row.Key, false, false, null));
            }

            if (person.HomeBuildingId.HasValue && HomeStashGrubCount(person) > 0 &&
                _buildingsModule.TryGetBuilding(person.HomeBuildingId.Value, out BuildingState homeBuilding) &&
                IsCellFreeForPerson(homeBuilding.DoorCell, selfId))
            {
                double homeWorldX = (homeBuilding.DoorCell.X + 0.5) * cellSize;
                double homeWorldZ = (homeBuilding.DoorCell.Z + 0.5) * cellSize;
                candidates.Add((DistanceSquared(startWorldX, startWorldZ, homeWorldX, homeWorldZ), homeBuilding.DoorCell, null, true, false, null));
            }

            if (TryFindNearestReachableMound(selfId, startCell, maxDistanceMeters, out CellCoord moundApproach))
            {
                double moundWorldX = (moundApproach.X + 0.5) * cellSize;
                double moundWorldZ = (moundApproach.Z + 0.5) * cellSize;
                candidates.Add((DistanceSquared(startWorldX, startWorldZ, moundWorldX, moundWorldZ), moundApproach, null, false, true, null));
            }

            // R23: loose grubs on the ground are food too, competing on distance like every other source - skip one already reserved for someone else.
            foreach (KeyValuePair<EntityId, LooseItemState> row in _looseItemsModule.Items)
            {
                if (row.Value.ItemContentId != grubItemId || row.Value.Amount <= 0)
                {
                    continue;
                }

                if (_reservedCells.TryGetValue(row.Value.Cell, out EntityId reservedBy) && reservedBy != selfId)
                {
                    continue;
                }

                double looseWorldX = (row.Value.Cell.X + 0.5) * cellSize;
                double looseWorldZ = (row.Value.Cell.Z + 0.5) * cellSize;
                candidates.Add((DistanceSquared(startWorldX, startWorldZ, looseWorldX, looseWorldZ), row.Value.Cell, null, false, false, row.Key));
            }

            foreach (var candidate in candidates.OrderBy(c => c.DistanceSq))
            {
                List<CellCoord> path = CellPathFinder.FindPath(startCell, candidate.Approach, maxDistanceMeters, cellSize, CellTraversalCost);
                if (path == null)
                {
                    continue;
                }

                approachCell = candidate.Approach;
                zoneId = candidate.ZoneId;
                isHome = candidate.IsHome;
                isMound = candidate.IsMound;
                looseItemId = candidate.LooseItemId;
                return true;
            }

            return false;
        }

        private bool TryFindNearestStockpileWithRoom(EntityId selfId, CellCoord startCell, string itemContentId, double maxDistanceMeters, out EntityId zoneId, out CellCoord approachCell)
        {
            zoneId = default;
            approachCell = default;

            double cellSize = _mapModule.CellSizeMeters;
            double startWorldX = (startCell.X + 0.5) * cellSize;
            double startWorldZ = (startCell.Z + 0.5) * cellSize;
            SimRandom random = _randomService.GetStream(ActionsStreamName);

            List<KeyValuePair<EntityId, ZoneState>> ordered = _zonesModule.Stockpiles
                .Where(row => _zonesModule.GetRemainingRoomForItem(row.Key, itemContentId) > 0)
                .OrderBy(row => DistanceSquared(startWorldX, startWorldZ, row.Value.CenterX, row.Value.CenterZ))
                .ToList();

            foreach (KeyValuePair<EntityId, ZoneState> row in ordered)
            {
                CellCoord? cell = TryPickApproachCellForDelivery(row.Key, row.Value, itemContentId, random, cellSize, selfId);
                if (!cell.HasValue)
                {
                    continue;
                }

                List<CellCoord> path = CellPathFinder.FindPath(startCell, cell.Value, maxDistanceMeters, cellSize, CellTraversalCost);
                if (path == null)
                {
                    continue;
                }

                zoneId = row.Key;
                approachCell = cell.Value;
                return true;
            }

            return false;
        }

        /// <summary>
        /// The nearest grub mound with a free approach cell this person could
        /// reserve, within its own max-workers limit - another mound, nearer
        /// or farther, is tried next whenever one is already at that limit or
        /// has no walkable neighbor left free. Never the same contested cell
        /// twice: a mound at its limit is skipped outright, not retried.
        /// </summary>
        private bool TryFindNearestReachableMound(EntityId selfId, CellCoord startCell, double maxDistanceMeters, out CellCoord approachCell)
        {
            approachCell = default;
            ChunkCoord startChunk = _mapModule.CellToChunk(startCell);
            double cellSize = _mapModule.CellSizeMeters;
            int maxWorkers = Math.Max(1, GrubMoundResourceContent()?.MaxWorkers ?? 1);

            var candidates = new List<(double DistanceSq, CellCoord Approach)>();

            for (int radius = 0; radius <= MoundSearchMaxChunkRadius; radius++)
            {
                foreach (ChunkCoord chunkCoord in ChunkRing(startChunk, radius))
                {
                    ChunkData chunk = _mapModule.GetOrCreateChunk(chunkCoord);
                    foreach (ChunkPlacement placement in chunk.Placements)
                    {
                        if (placement.Kind != PlacementKind.GrubMound)
                        {
                            continue;
                        }

                        CellCoord? approach = TryFindApproachCellAdjacentTo(placement.Cell, selfId, maxWorkers);
                        if (!approach.HasValue)
                        {
                            continue;
                        }

                        double worldX = (approach.Value.X + 0.5) * cellSize;
                        double worldZ = (approach.Value.Z + 0.5) * cellSize;
                        double startWorldX = (startCell.X + 0.5) * cellSize;
                        double startWorldZ = (startCell.Z + 0.5) * cellSize;
                        candidates.Add((DistanceSquared(startWorldX, startWorldZ, worldX, worldZ), approach.Value));
                    }
                }
            }

            foreach (var candidate in candidates.OrderBy(c => c.DistanceSq))
            {
                List<CellCoord> path = CellPathFinder.FindPath(startCell, candidate.Approach, maxDistanceMeters, cellSize, CellTraversalCost);
                if (path == null)
                {
                    continue;
                }

                approachCell = candidate.Approach;
                return true;
            }

            return false;
        }

        /// <summary>
        /// A free walkable neighbor of this mound this person could reserve -
        /// null if the mound already has maxWorkers people reserving one of
        /// its neighbor cells (treated as unavailable), even if some other
        /// neighbor happens to still be free. A neighbor this person already
        /// reserves counts as free to them, never as one of "the others".
        /// </summary>
        private CellCoord? TryFindApproachCellAdjacentTo(CellCoord moundCell, EntityId selfId, int maxWorkers)
        {
            CellCoord? firstFree = null;
            int reservedByOthers = 0;

            foreach (CellCoord neighbor in Neighbors8(moundCell))
            {
                if (!IsWalkable(neighbor))
                {
                    continue;
                }

                if (_reservedCells.TryGetValue(neighbor, out EntityId owner) && owner != selfId)
                {
                    reservedByOthers++;
                    continue;
                }

                if (!firstFree.HasValue)
                {
                    firstFree = neighbor;
                }
            }

            return reservedByOthers >= maxWorkers ? null : firstFree;
        }

        private bool IsAdjacentToMound(CellCoord cell)
        {
            foreach (CellCoord neighbor in Neighbors8(cell))
            {
                ChunkData chunk = _mapModule.GetOrCreateChunk(_mapModule.CellToChunk(neighbor));
                foreach (ChunkPlacement placement in chunk.Placements)
                {
                    if (placement.Kind == PlacementKind.GrubMound && placement.Cell == neighbor)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>R17: standing right next to (not in) a pond's water - the "edge cell" a person drinks from.</summary>
        private bool IsAdjacentToPondWater(CellCoord cell, PondState pond)
        {
            double cellSize = _mapModule.CellSizeMeters;
            foreach (CellCoord neighbor in Neighbors8(cell))
            {
                double worldX = (neighbor.X + 0.5) * cellSize;
                double worldZ = (neighbor.Z + 0.5) * cellSize;
                if (Distance(worldX, worldZ, pond.CenterX, pond.CenterZ) <= pond.RadiusMeters)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The nearest non-dry pond with a free edge cell this person
        /// could reserve - no crowding cap (R17: "no limit on drinkers at
        /// once"), so unlike mounds, any free, non-water cell within one
        /// step of the water works. Same chunk-ring expansion as
        /// TryFindNearestReachableMound.
        /// </summary>
        private bool TryFindNearestReachablePond(EntityId selfId, CellCoord startCell, double maxDistanceMeters, out EntityId pondId, out CellCoord approachCell)
        {
            pondId = default;
            approachCell = default;
            ChunkCoord startChunk = _mapModule.CellToChunk(startCell);
            double cellSize = _mapModule.CellSizeMeters;

            var candidates = new List<(double DistanceSq, EntityId PondId, CellCoord Approach)>();

            for (int radius = 0; radius <= PondSearchMaxChunkRadius; radius++)
            {
                foreach (ChunkCoord chunkCoord in ChunkRing(startChunk, radius))
                {
                    foreach (EntityId candidatePondId in _pondsModule.GetOrCreatePondsForChunk(chunkCoord))
                    {
                        if (!_pondsModule.TryGetPond(candidatePondId, out PondState pond) || pond.DrinksCurrent <= 0)
                        {
                            continue;
                        }

                        CellCoord? approach = TryFindFreeEdgeCell(pond, selfId);
                        if (!approach.HasValue)
                        {
                            continue;
                        }

                        double worldX = (approach.Value.X + 0.5) * cellSize;
                        double worldZ = (approach.Value.Z + 0.5) * cellSize;
                        double startWorldX = (startCell.X + 0.5) * cellSize;
                        double startWorldZ = (startCell.Z + 0.5) * cellSize;
                        candidates.Add((DistanceSquared(startWorldX, startWorldZ, worldX, worldZ), candidatePondId, approach.Value));
                    }
                }
            }

            foreach (var candidate in candidates.OrderBy(c => c.DistanceSq))
            {
                List<CellCoord> path = CellPathFinder.FindPath(startCell, candidate.Approach, maxDistanceMeters, cellSize, CellTraversalCost);
                if (path == null)
                {
                    continue;
                }

                pondId = candidate.PondId;
                approachCell = candidate.Approach;
                return true;
            }

            return false;
        }

        /// <summary>A free (not reserved by someone else), walkable, non-water cell just outside this pond's edge - null if none is free anywhere around it. No cap on how many people may each hold a different edge cell.</summary>
        private CellCoord? TryFindFreeEdgeCell(PondState pond, EntityId selfId)
        {
            double cellSize = _mapModule.CellSizeMeters;
            int radiusCells = (int)Math.Ceiling(pond.RadiusMeters / cellSize) + 1;
            CellCoord center = _mapModule.WorldToCell(pond.CenterX, pond.CenterZ);

            for (int dx = -radiusCells; dx <= radiusCells; dx++)
            {
                for (int dz = -radiusCells; dz <= radiusCells; dz++)
                {
                    var candidate = new CellCoord(center.X + dx, center.Z + dz);
                    double worldX = (candidate.X + 0.5) * cellSize;
                    double worldZ = (candidate.Z + 0.5) * cellSize;
                    double distance = Distance(worldX, worldZ, pond.CenterX, pond.CenterZ);

                    // Outside the water itself, but with a neighbor inside it - the exact same test DecideSeekingWater uses to confirm someone has actually arrived.
                    if (distance <= pond.RadiusMeters || !IsAdjacentToPondWater(candidate, pond))
                    {
                        continue;
                    }

                    if (IsCellFreeForPerson(candidate, selfId))
                    {
                        return candidate;
                    }
                }
            }

            return null;
        }

        private bool IsAtHome(PersonState person, CellCoord currentCell)
        {
            return person.HomeBuildingId.HasValue
                   && _buildingsModule.TryGetBuilding(person.HomeBuildingId.Value, out BuildingState building)
                   && currentCell == building.DoorCell;
        }

        /// <summary>R25: the keep's door cell, if it's been built yet (founding places exactly one).</summary>
        private bool TryGetKeepDoorCell(out CellCoord doorCell)
        {
            foreach (KeyValuePair<EntityId, BuildingState> row in _buildingsModule.Buildings)
            {
                if (row.Value.ContentId == BuildingsModule.KeepContentId)
                {
                    doorCell = row.Value.DoorCell;
                    return true;
                }
            }

            doorCell = default;
            return false;
        }

        /// <summary>R25/R27a: free to stand on, not inside or within the stockpile buffer of any stockpile, not on or next to any building's door, and within the ground-sleep radius of the keep. The stockpile buffer and door exclusion keep a sleeper, who can hold a ground cell for hours, from ever planting themselves on a cell a carrier must stand on or pass through a doorway to reach.</summary>
        private bool IsValidGroundSleepCell(CellCoord cell)
        {
            if (!TryGetKeepDoorCell(out CellCoord keepDoor))
            {
                return false;
            }

            int stockpileBufferCells = Math.Max(0, (int)_settings.Get(GroundSleepStockpileBufferCellsSettingId));
            if (IsInsideAnyStockpile(cell) || IsNearAnyStockpile(cell, stockpileBufferCells))
            {
                return false;
            }

            if (IsNearAnyBuildingDoor(cell))
            {
                return false;
            }

            double radiusMeters = _settings.Get(GroundSleepRadiusMetersSettingId);
            return DistanceSquaredBetweenCells(cell, keepDoor) <= radiusMeters * radiusMeters;
        }

        /// <summary>R27a: true if cell is within bufferCells (Chebyshev distance) of any cell belonging to any stockpile - a cheap superset of IsInsideAnyStockpile at bufferCells 0.</summary>
        private bool IsNearAnyStockpile(CellCoord cell, int bufferCells)
        {
            foreach (KeyValuePair<EntityId, ZoneState> row in _zonesModule.Stockpiles)
            {
                foreach (CellCoord stockpileCell in row.Value.Cells)
                {
                    if (Math.Max(Math.Abs(cell.X - stockpileCell.X), Math.Abs(cell.Z - stockpileCell.Z)) <= bufferCells)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        /// <summary>R27a: true if cell is a building's door cell, or immediately adjacent to one - a ground sleeper may never plant themselves there, since it's the one cell that building's occupants must stand on to come and go.</summary>
        private bool IsNearAnyBuildingDoor(CellCoord cell)
        {
            foreach (KeyValuePair<EntityId, BuildingState> row in _buildingsModule.Buildings)
            {
                if (Math.Max(Math.Abs(cell.X - row.Value.DoorCell.X), Math.Abs(cell.Z - row.Value.DoorCell.Z)) <= 1)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>R25: the nearest free, non-stockpile cell within the ground-sleep radius of the keep - an expanding ring search centered on the keep's door, same style as FindFreeCells.</summary>
        private bool TryFindGroundSleepCell(EntityId selfId, out CellCoord cell)
        {
            cell = default;

            if (!TryGetKeepDoorCell(out CellCoord keepDoor))
            {
                return false;
            }

            double radiusMeters = _settings.Get(GroundSleepRadiusMetersSettingId);
            double cellSize = _mapModule.CellSizeMeters;
            int radiusCells = Math.Max(1, (int)Math.Round(radiusMeters / cellSize));

            for (int radius = 0; radius <= radiusCells; radius++)
            {
                foreach (CellCoord candidate in RingCells(keepDoor, radius))
                {
                    if (IsCellFreeForPerson(candidate, selfId) && IsValidGroundSleepCell(candidate))
                    {
                        cell = candidate;
                        return true;
                    }
                }
            }

            return false;
        }

        private bool IsInsideZone(CellCoord cell, EntityId zoneId)
        {
            return _zonesModule.TryGetZone(zoneId, out ZoneState zone) && zone.Cells.Contains(cell);
        }

        private static IEnumerable<CellCoord> Neighbors8(CellCoord cell)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0)
                    {
                        continue;
                    }

                    yield return new CellCoord(cell.X + dx, cell.Z + dz);
                }
            }
        }

        private static IEnumerable<ChunkCoord> ChunkRing(ChunkCoord center, int radius)
        {
            if (radius == 0)
            {
                yield return center;
                yield break;
            }

            for (int dx = -radius; dx <= radius; dx++)
            {
                yield return new ChunkCoord(center.X + dx, center.Z - radius);
                yield return new ChunkCoord(center.X + dx, center.Z + radius);
            }

            for (int dz = -radius + 1; dz <= radius - 1; dz++)
            {
                yield return new ChunkCoord(center.X - radius, center.Z + dz);
                yield return new ChunkCoord(center.X + radius, center.Z + dz);
            }
        }

        private void StartEatingAction(EntityId id, PersonState person, long tick, string thought)
        {
            double minutes = _settings.Get(EatingDurationMinutesSettingId);
            long durationTicks = Math.Max(1, (long)Math.Round(minutes * CalendarConstants.TicksPerMinute));

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Eating,
                Thought = thought,
                StartTick = tick,
                DurationTicks = durationTicks,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.Eating);
        }

        /// <summary>R17: drinking at a pond's edge - a short, fixed-duration action, exactly like StartEatingAction.</summary>
        private void StartDrinkingAction(EntityId id, PersonState person, long tick, string thought)
        {
            double minutes = _settings.Get(DrinkingDurationMinutesSettingId);
            long durationTicks = Math.Max(1, (long)Math.Round(minutes * CalendarConstants.TicksPerMinute));

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Drinking,
                Thought = thought,
                StartTick = tick,
                DurationTicks = durationTicks,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.Drinking);
        }

        /// <summary>R25/R26a: ground sleep only now (home sleep is StartSleepingInsideAction, below) - duration is computed once, here, from how much energy needs restoring at the ground (half-speed) restore rate, so the action simply runs out exactly when energy would reach full, mirroring a short fixed-duration action like Eating but sized to the actual gap.</summary>
        private void StartSleepingAction(EntityId id, PersonState person, long tick, string thought)
        {
            double fullSleepHours = _settings.Get(FullSleepHoursSettingId);
            double restoreRatePerHour = (fullSleepHours > 0 ? FullEnergy / fullSleepHours : FullEnergy) * 0.5;

            double energyToRestore = Math.Max(0.0, FullEnergy - person.Energy);
            double hoursNeeded = restoreRatePerHour > 0 ? energyToRestore / restoreRatePerHour : 0.0;
            long durationTicks = Math.Max(1, (long)Math.Round(hoursNeeded * CalendarConstants.TicksPerHour));

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Sleeping,
                Thought = thought,
                StartTick = tick,
                DurationTicks = durationTicks,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.Sleeping);
        }

        /// <summary>
        /// R26a: home sleep - inside the building, not drawn, holding no
        /// cell (released here, exactly like a founder waiting inside at
        /// founding), so the door stays free for everyone else the whole
        /// time they're asleep. Duration is computed the same way as
        /// ground sleep, but at the full (at-home) restore rate.
        /// ProcessSleepingInside brings them back out through the door,
        /// once sleep is over and the door is actually free.
        /// </summary>
        private void StartSleepingInsideAction(EntityId id, PersonState person, long tick)
        {
            _buildingsModule.TryGetBuilding(person.HomeBuildingId.Value, out BuildingState home);

            double fullSleepHours = _settings.Get(FullSleepHoursSettingId);
            double restoreRatePerHour = fullSleepHours > 0 ? FullEnergy / fullSleepHours : FullEnergy;

            double energyToRestore = Math.Max(0.0, FullEnergy - person.Energy);
            double hoursNeeded = restoreRatePerHour > 0 ? energyToRestore / restoreRatePerHour : 0.0;
            long durationTicks = Math.Max(1, (long)Math.Round(hoursNeeded * CalendarConstants.TicksPerHour));

            _reservedCells.Remove(person.ReservedCell);
            person.ReservedCell = home.DoorCell;

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.SleepingInside,
                Thought = "Sleeping.",
                StartTick = tick,
                DurationTicks = durationTicks,
                BuildingId = person.HomeBuildingId.Value,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.SleepingInside);
        }

        private void StartDiggingAction(EntityId id, PersonState person, long tick, string thought)
        {
            ResourceContent mound = GrubMoundResourceContent();
            int skillLevel = person.Skills.TryGetValue(ForagingSkillId, out int level) ? level : 1;

            double minutes = mound != null
                ? HarvestTimeBlend.BlendMinutes(skillLevel, mound.HarvestTimeUnskilledMinutes, mound.HarvestTimeSkilledMinutes, mound.HarvestTimeMasterMinutes)
                : 60.0;
            minutes = ApplyComfortWorkSlowdown(minutes, person);

            long durationTicks = Math.Max(1, (long)Math.Round(minutes * CalendarConstants.TicksPerMinute));

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Digging,
                Thought = thought,
                StartTick = tick,
                DurationTicks = durationTicks,
                SkillId = ForagingSkillId,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.Digging);
        }

        /// <summary>
        /// R15: delivers every carried item to the stockpile, cash on
        /// delivery - the crown pays the base value of whatever actually
        /// fits, right then. An item the treasury can't currently afford
        /// to pay for (the full amount that would otherwise fit) isn't
        /// accepted at all and stays carried, for the caller to take
        /// elsewhere; goods never vanish.
        /// </summary>
        /// <summary>R27: crown work is paid by wages, not by delivery - a Forager or Hauler just puts whatever they're carrying into the stockpile, as much as it has room for.</summary>
        private void DeliverCarriedGoods(PersonState person, EntityId zoneId, long tick)
        {
            foreach (KeyValuePair<string, int> carried in person.CarriedItems.ToList())
            {
                string itemId = carried.Key;
                int carriedAmount = carried.Value;
                if (carriedAmount <= 0)
                {
                    continue;
                }

                int roomAvailable = Math.Min(carriedAmount, _zonesModule.GetRemainingRoomForItem(zoneId, itemId));
                if (roomAvailable <= 0)
                {
                    continue;
                }

                (int added, int _, string _) = _zonesModule.TryAddItemToStockpile(zoneId, itemId, roomAvailable);
                if (added <= 0)
                {
                    continue;
                }

                person.RemoveCarried(itemId, added);
                LogDecision(person, $"delivered {added} {itemId} to the stockpile.");
            }
        }

        private ResourceContent ResourceContentById(string resourceId)
        {
            if (_content.TryGet(BuiltInContentTypes.ResourceTypeName, resourceId, out ContentEntry entry) && entry.Definition is ResourceContent resource)
            {
                return resource;
            }

            return null;
        }

        private ResourceContent GrubMoundResourceContent() => ResourceContentById(GrubMoundResourceId);

        private string GrubItemId()
        {
            ResourceContent resource = GrubMoundResourceContent();
            return resource != null && !resource.YieldedItem.IsEmpty ? resource.YieldedItem.Id : "item.grub";
        }

        private double ItemFoodValue(string itemContentId)
        {
            if (_content.TryGet(BuiltInContentTypes.ItemTypeName, itemContentId, out ContentEntry entry) && entry.Definition is ItemContent item)
            {
                return item.FoodValue;
            }

            return 0.0;
        }

        private int ItemCarryAmount(string itemContentId)
        {
            if (_content.TryGet(BuiltInContentTypes.ItemTypeName, itemContentId, out ContentEntry entry) && entry.Definition is ItemContent item)
            {
                return Math.Max(1, item.CarryAmount);
            }

            return 1;
        }

        private string DisplayNameForItem(string itemContentId)
        {
            if (itemContentId == ResourcesModule.WaterItemId)
            {
                return "Water";
            }

            if (_content.TryGet(BuiltInContentTypes.ItemTypeName, itemContentId, out ContentEntry entry) && entry.Definition is ItemContent item)
            {
                return item.DisplayName;
            }

            return itemContentId;
        }

        /// <summary>R15: one resource's "gather nearby" shape, resolved from content once per lookup - the item it gives, the radius and times, its crowding cap, and any bonus item/chance.</summary>
        private readonly struct GatherSiteInfo
        {
            public PlacementKind Kind { get; }
            public int FootprintCells { get; }
            public double RadiusMeters { get; }
            public int MaxConcurrent { get; }
            public double UnskilledMinutes { get; }
            public double SkilledMinutes { get; }
            public double MasterMinutes { get; }
            public string ResourceContentId { get; }
            public string BonusItemId { get; }
            public double BonusChance { get; }

            public GatherSiteInfo(
                PlacementKind kind,
                int footprintCells,
                double radiusMeters,
                int maxConcurrent,
                double unskilledMinutes,
                double skilledMinutes,
                double masterMinutes,
                string resourceContentId,
                string bonusItemId,
                double bonusChance)
            {
                Kind = kind;
                FootprintCells = footprintCells;
                RadiusMeters = radiusMeters;
                MaxConcurrent = maxConcurrent;
                UnskilledMinutes = unskilledMinutes;
                SkilledMinutes = skilledMinutes;
                MasterMinutes = masterMinutes;
                ResourceContentId = resourceContentId;
                BonusItemId = bonusItemId;
                BonusChance = bonusChance;
            }
        }

        private static PlacementKind? PlacementKindForResourceId(string resourceId)
        {
            if (resourceId == TreeResourceId)
            {
                return PlacementKind.Tree;
            }

            if (resourceId == StoneResourceId)
            {
                return PlacementKind.Stone;
            }

            return null;
        }

        private bool TryGetGatherSiteInfo(string itemId, out GatherSiteInfo info)
        {
            foreach (string resourceId in GatherableResourceIds)
            {
                ResourceContent resource = ResourceContentById(resourceId);
                if (resource == null || resource.GatherItem.IsEmpty || resource.GatherItem.Id != itemId)
                {
                    continue;
                }

                PlacementKind? kind = PlacementKindForResourceId(resourceId);
                if (!kind.HasValue)
                {
                    continue;
                }

                info = new GatherSiteInfo(
                    kind.Value,
                    resource.FootprintWidth,
                    resource.GatherRadiusMeters,
                    Math.Max(1, resource.GatherMaxConcurrent),
                    resource.GatherTimeUnskilledMinutes,
                    resource.GatherTimeSkilledMinutes,
                    resource.GatherTimeMasterMinutes,
                    resourceId,
                    resource.GatherBonusItem.IsEmpty ? string.Empty : resource.GatherBonusItem.Id,
                    resource.GatherBonusChance);
                return true;
            }

            info = default;
            return false;
        }

        private void StartGatheringAction(EntityId id, PersonState person, long tick, string thought, string itemId, GatherSiteInfo info)
        {
            int skillLevel = person.Skills.TryGetValue(ForagingSkillId, out int level) ? level : 1;
            double minutes = HarvestTimeBlend.BlendMinutes(skillLevel, info.UnskilledMinutes, info.SkilledMinutes, info.MasterMinutes);
            minutes = ApplyComfortWorkSlowdown(minutes, person);
            long durationTicks = Math.Max(1, (long)Math.Round(minutes * CalendarConstants.TicksPerMinute));

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Gathering,
                Thought = thought,
                StartTick = tick,
                DurationTicks = durationTicks,
                SkillId = ForagingSkillId,
                GatherItemId = itemId,
                BonusItemId = info.BonusItemId,
                BonusChance = info.BonusChance,
                ResourceContentId = info.ResourceContentId,
                CurrentTickForProgress = tick
            };

            PostActionPerformed(ActionKind.Gathering);
        }

        /// <summary>R15: whether cell is within radius of any placement of this kind - checks that cell's own chunk and its 8 neighbors, which safely covers the placeholder 3 m gather radius even right at a chunk boundary.</summary>
        private bool IsWithinGatherRadius(CellCoord cell, PlacementKind kind, int footprintCells, double radiusMeters)
        {
            double cellSize = _mapModule.CellSizeMeters;
            double cellCenterX = (cell.X + 0.5) * cellSize;
            double cellCenterZ = (cell.Z + 0.5) * cellSize;
            ChunkCoord centerChunk = _mapModule.CellToChunk(cell);

            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    ChunkData chunk = _mapModule.GetOrCreateChunk(new ChunkCoord(centerChunk.X + dx, centerChunk.Z + dz));
                    foreach (ChunkPlacement placement in chunk.Placements)
                    {
                        if (placement.Kind != kind)
                        {
                            continue;
                        }

                        double nodeCenterX = (placement.Cell.X + footprintCells / 2.0) * cellSize;
                        double nodeCenterZ = (placement.Cell.Z + footprintCells / 2.0) * cellSize;
                        if (Distance(cellCenterX, cellCenterZ, nodeCenterX, nodeCenterZ) <= radiusMeters)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>R15: the gather-nearby counterpart to TryFindNearestReachableMound - same chunk-ring search, but the approach cell can be any free, walkable cell within the resource's gather radius, not just one adjacent to it.</summary>
        private bool TryFindNearestReachableGatherSite(EntityId selfId, CellCoord startCell, double maxDistanceMeters, GatherSiteInfo info, out CellCoord approachCell)
        {
            approachCell = default;
            ChunkCoord startChunk = _mapModule.CellToChunk(startCell);
            double cellSize = _mapModule.CellSizeMeters;

            var candidates = new List<(double DistanceSq, CellCoord Approach)>();

            for (int radius = 0; radius <= MoundSearchMaxChunkRadius; radius++)
            {
                foreach (ChunkCoord chunkCoord in ChunkRing(startChunk, radius))
                {
                    ChunkData chunk = _mapModule.GetOrCreateChunk(chunkCoord);
                    foreach (ChunkPlacement placement in chunk.Placements)
                    {
                        if (placement.Kind != info.Kind)
                        {
                            continue;
                        }

                        CellCoord? approach = TryFindApproachCellWithinRadius(placement.Cell, info.FootprintCells, info.RadiusMeters, selfId, info.MaxConcurrent);
                        if (!approach.HasValue)
                        {
                            continue;
                        }

                        double worldX = (approach.Value.X + 0.5) * cellSize;
                        double worldZ = (approach.Value.Z + 0.5) * cellSize;
                        double startWorldX = (startCell.X + 0.5) * cellSize;
                        double startWorldZ = (startCell.Z + 0.5) * cellSize;
                        candidates.Add((DistanceSquared(startWorldX, startWorldZ, worldX, worldZ), approach.Value));
                    }
                }
            }

            foreach (var candidate in candidates.OrderBy(c => c.DistanceSq))
            {
                List<CellCoord> path = CellPathFinder.FindPath(startCell, candidate.Approach, maxDistanceMeters, cellSize, CellTraversalCost);
                if (path == null)
                {
                    continue;
                }

                approachCell = candidate.Approach;
                return true;
            }

            return false;
        }

        /// <summary>
        /// A free, walkable cell within radiusMeters of this resource's
        /// footprint (never on the footprint itself - IsWalkable already
        /// excludes it) this person could reserve - null if maxConcurrent
        /// other people already reserve a cell within that same radius,
        /// even if some other cell in range happens to still be free. A
        /// cell this person already reserves counts as free to them,
        /// never as one of "the others".
        /// </summary>
        private CellCoord? TryFindApproachCellWithinRadius(CellCoord nodeOrigin, int footprintCells, double radiusMeters, EntityId selfId, int maxConcurrent)
        {
            double cellSize = _mapModule.CellSizeMeters;
            int radiusCells = Math.Max(1, (int)Math.Ceiling(radiusMeters / cellSize));
            double nodeCenterX = (nodeOrigin.X + footprintCells / 2.0) * cellSize;
            double nodeCenterZ = (nodeOrigin.Z + footprintCells / 2.0) * cellSize;

            CellCoord? firstFree = null;
            int reservedByOthers = 0;

            int min = -radiusCells;
            int max = radiusCells + footprintCells - 1;
            for (int dx = min; dx <= max; dx++)
            {
                for (int dz = min; dz <= max; dz++)
                {
                    var candidate = new CellCoord(nodeOrigin.X + dx, nodeOrigin.Z + dz);
                    double candidateCenterX = (candidate.X + 0.5) * cellSize;
                    double candidateCenterZ = (candidate.Z + 0.5) * cellSize;
                    if (Distance(candidateCenterX, candidateCenterZ, nodeCenterX, nodeCenterZ) > radiusMeters)
                    {
                        continue;
                    }

                    if (!IsWalkable(candidate))
                    {
                        continue;
                    }

                    if (_reservedCells.TryGetValue(candidate, out EntityId owner) && owner != selfId)
                    {
                        reservedByOthers++;
                        continue;
                    }

                    if (!firstFree.HasValue)
                    {
                        firstFree = candidate;
                    }
                }
            }

            return reservedByOthers >= maxConcurrent ? null : firstFree;
        }

        private static double Distance(double x1, double z1, double x2, double z2) => Math.Sqrt(DistanceSquared(x1, z1, x2, z2));

        #endregion

        #region Movement (R10)

        /// <summary>
        /// R31a: a held cell must always be exactly where this person
        /// actually is. A Walk reserves its target the moment it starts
        /// (StartWalk) and that's correct for as long as the walk runs,
        /// but a Walk can also be abandoned before arriving - a critical
        /// need, the R27a stuck-walk watchdog, a scouting find - and
        /// nothing in those paths used to touch the reservation, so the
        /// unreached target stayed held indefinitely, over-crowding
        /// whatever resource (a mound, say) it happened to be next to by
        /// one worker nobody could see standing there. Called at the two
        /// points every abandoned Walk passes through before anything
        /// else runs (DecideNextAction; StartTimedIdle, for the one path -
        /// the stuck-walk watchdog - that skips DecideNextAction
        /// entirely): a no-op whenever the held cell already matches
        /// (arrived normally, or already idle), otherwise releases the
        /// stale target and holds the cell actually stood on instead.
        /// </summary>
        private void ReconcileReservedCellToCurrentPosition(EntityId id, PersonState person)
        {
            CellCoord currentCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);
            if (person.ReservedCell == currentCell)
            {
                return;
            }

            _reservedCells.Remove(person.ReservedCell);
            _reservedCells[currentCell] = id;
            person.ReservedCell = currentCell;
        }

        /// <summary>
        /// Starts a Walk toward targetCell, reserving it and releasing the
        /// person's old reservation. If the cell isn't free, or no path to
        /// it exists within the pathfinding distance cap, the Walk starts
        /// and ends on the very same tick, with a thought saying why.
        /// </summary>
        private void StartWalk(EntityId id, PersonState person, CellCoord targetCell, string thought, long tick)
        {
            PostActionPerformed(ActionKind.Walk);

            CellCoord startCell = _mapModule.WorldToCell(person.WorldX, person.WorldZ);

            if (startCell == targetCell)
            {
                BeginFailedWalk(person, "Already there.", tick);
                return;
            }

            if (!IsCellFreeForPerson(targetCell, id))
            {
                // R27a: never blindly re-plan to "any nearby free cell" here - a generic ring search has no idea a target's own search already enforced a goal-specific limit (a mound's max concurrent workers, say), and could easily plant a second person right back next to the same resource. Instead, wait a short while (R13b) and let the goal's own search run again from scratch, which naturally finds another free spot, then the next nearest place, then a short wander, all while respecting whatever limits that search already enforces.
                LogDecision(person, $"walk to {targetCell} failed - someone or something is already there; waiting for a spot to free up.");
                StartWaitingForSpot(id, person, tick);
                return;
            }

            double maxDistanceMeters = _settings.Get(PathfindingMaxDistanceMetersSettingId);
            double cellSize = _mapModule.CellSizeMeters;

            List<CellCoord> path = CellPathFinder.FindPath(startCell, targetCell, maxDistanceMeters, cellSize, CellTraversalCost);
            if (path == null || path.Count == 0)
            {
                LogDecision(person, $"walk to {targetCell} failed - no path within range.");
                BeginFailedWalk(person, "Couldn't find a way there.", tick);
                return;
            }

            _reservedCells.Remove(person.ReservedCell);
            _reservedCells[targetCell] = id;
            person.ReservedCell = targetCell;

            double totalDistance = PathLengthMeters(person.WorldX, person.WorldZ, path, cellSize);

            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Walk,
                Thought = thought,
                StartTick = tick,
                TargetCell = targetCell,
                Path = path,
                NextPathIndex = 0,
                DistanceTraveledMeters = 0,
                TotalDistanceMeters = totalDistance,
                CurrentTickForProgress = tick
            };
        }

        /// <summary>A Walk that never actually moves - its own Progress is 1 from the moment it's created, so the next action-system tick notices it has ended and picks what comes next.</summary>
        private static void BeginFailedWalk(PersonState person, string failureReason, long tick)
        {
            person.CurrentAction = new PersonAction
            {
                Kind = ActionKind.Walk,
                Thought = failureReason,
                StartTick = tick,
                TargetCell = person.ReservedCell,
                TotalDistanceMeters = 0,
                CurrentTickForProgress = tick
            };
        }

        private static double PathLengthMeters(double startX, double startZ, List<CellCoord> path, double cellSizeMeters)
        {
            double total = 0;
            double prevX = startX;
            double prevZ = startZ;

            foreach (CellCoord cell in path)
            {
                double x = (cell.X + 0.5) * cellSizeMeters;
                double z = (cell.Z + 0.5) * cellSizeMeters;
                double dx = x - prevX;
                double dz = z - prevZ;
                total += Math.Sqrt(dx * dx + dz * dz);
                prevX = x;
                prevZ = z;
            }

            return total;
        }

        /// <summary>The one scheduled system behind every person's action and movement - registered every tick, so walking is never jerky at any speed.</summary>
        private sealed class PersonActionSystem : ISimSystem
        {
            private readonly PeopleModule _module;

            public PersonActionSystem(PeopleModule module)
            {
                _module = module;
            }

            public string Id => ActionSystemId;

            public void Update(long tick) => _module.UpdateActions(tick);
        }

        #endregion

        public void Write(SaveWriter writer)
        {
            writer.WriteLong(_nextExitTick);
            writer.WriteInt(_treasuryTenthCopper);

            writer.WriteInt(_people.Count);
            foreach (KeyValuePair<EntityId, PersonState> row in _people.Rows())
            {
                writer.WriteEntityId(row.Key);
                PersonState state = row.Value;

                writer.WriteString(state.UnitContentId);
                writer.WriteDouble(state.WorldX);
                writer.WriteDouble(state.WorldZ);
                writer.WriteString(state.Name);
                writer.WriteInt((int)state.Sex);
                writer.WriteInt(state.AgeYears);
                writer.WriteInt((int)state.Role);
                writer.WriteString(state.SpecialtySkillId);
                WriteStringIntMap(writer, state.Skills);
                WriteStringIntMap(writer, state.Attributes);

                writer.WriteInt(state.ReservedCell.X);
                writer.WriteInt(state.ReservedCell.Z);
                WriteAction(writer, state.CurrentAction);
                WriteHistory(writer, state.History);
                WriteNotes(writer, state.Notes);

                writer.WriteDouble(state.Hunger);
                writer.WriteDouble(state.Thirst);
                WriteStringIntMap(writer, state.CarriedItems);
                writer.WriteString(state.ForagingItemId);
                writer.WriteBool(state.EatingFromCarried);
                writer.WriteInt(state.WalletTenthCopper);
                writer.WriteEntityId(state.HomeBuildingId ?? EntityId.None);
                writer.WriteInt((int)state.Goal);
                writer.WriteEntityId(state.TargetZoneId ?? EntityId.None);
                writer.WriteEntityId(state.ForagingDeliveryZoneId ?? EntityId.None);
                writer.WriteBool(state.TargetIsHome);
                writer.WriteBool(state.TargetIsMound);
                writer.WriteEntityId(state.TargetPondId ?? EntityId.None);
                writer.WriteEntityId(state.TargetLooseItemId ?? EntityId.None);
                writer.WriteEntityId(state.HaulingLooseItemId ?? EntityId.None);
                writer.WriteEntityId(state.MoveOrderSourceZoneId ?? EntityId.None);
                writer.WriteBool(state.LastAteFromMound);
                writer.WriteDouble(state.Energy);
                writer.WriteDouble(state.Comfort);
                writer.WriteInt((int)state.TimePreference);
                writer.WriteDouble(state.HomeWant);
                writer.WriteInt((int)state.OwnOrRent);
                writer.WriteBool(state.RoughSleeper);
                writer.WriteBool(state.AdventureAmbition);
                writer.WriteDouble(state.ScoutLoopRadiusMeters);
                writer.WriteDouble(state.ScoutLoopAngleDegrees);
                writer.WriteStringList(state.LikedSkillIds);
                writer.WriteStringList(state.DislikedSkillIds);
                WriteStringDoubleMap(writer, state.SkillExperienceHours);

                writer.WriteBool(state.ConstructionInterest);
                writer.WriteEntityId(state.ConstructionSiteId ?? EntityId.None);
                writer.WriteEntityId(state.ConstructionSourceZoneId ?? EntityId.None);

                writer.WriteBool(state.WalkStuckSinceTick.HasValue);
                if (state.WalkStuckSinceTick.HasValue)
                {
                    writer.WriteLong(state.WalkStuckSinceTick.Value);
                    writer.WriteDouble(state.WalkStuckAtWorldX);
                    writer.WriteDouble(state.WalkStuckAtWorldZ);
                }
            }

            writer.WriteInt(_homeStashesByBuilding.Count);
            foreach (KeyValuePair<EntityId, Dictionary<string, int>> row in _homeStashesByBuilding)
            {
                writer.WriteEntityId(row.Key);
                WriteStringIntMap(writer, row.Value);
            }
        }

        public void Read(SaveReader reader, int savedVersion)
        {
            _nextExitTick = reader.ReadLong();
            _treasuryTenthCopper = reader.ReadInt();

            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                EntityId id = reader.ReadEntityId();
                string unitContentId = reader.ReadString();
                double worldX = reader.ReadDouble();
                double worldZ = reader.ReadDouble();
                string name = reader.ReadString();
                var sex = (PersonSex)reader.ReadInt();
                int age = reader.ReadInt();
                var role = (PersonRole)reader.ReadInt();
                string specialtyId = reader.ReadString();
                Dictionary<string, int> skills = ReadStringIntMap(reader);
                Dictionary<string, int> attributes = ReadStringIntMap(reader);

                var state = new PersonState(unitContentId, worldX, worldZ, name, sex, age, role, specialtyId, skills, attributes);

                var reservedCell = new CellCoord(reader.ReadInt(), reader.ReadInt());
                state.ReservedCell = reservedCell;
                state.CurrentAction = ReadAction(reader);
                state.CurrentAction.CurrentTickForProgress = _context.CurrentTick;
                ReadHistory(reader, state.History);
                ReadNotes(reader, state.Notes);

                state.Hunger = reader.ReadDouble();
                state.Thirst = reader.ReadDouble();
                foreach (KeyValuePair<string, int> carried in ReadStringIntMap(reader))
                {
                    state.CarriedItems[carried.Key] = carried.Value;
                }

                state.ForagingItemId = reader.ReadString();
                state.EatingFromCarried = reader.ReadBool();
                state.WalletTenthCopper = reader.ReadInt();
                EntityId homeBuildingRaw = reader.ReadEntityId();
                state.HomeBuildingId = homeBuildingRaw.IsNone ? (EntityId?)null : homeBuildingRaw;
                state.Goal = (PersonGoal)reader.ReadInt();
                EntityId targetZoneRaw = reader.ReadEntityId();
                state.TargetZoneId = targetZoneRaw.IsNone ? (EntityId?)null : targetZoneRaw;
                EntityId foragingDeliveryZoneRaw = reader.ReadEntityId();
                state.ForagingDeliveryZoneId = foragingDeliveryZoneRaw.IsNone ? (EntityId?)null : foragingDeliveryZoneRaw;
                state.TargetIsHome = reader.ReadBool();
                state.TargetIsMound = reader.ReadBool();
                EntityId targetPondRaw = reader.ReadEntityId();
                state.TargetPondId = targetPondRaw.IsNone ? (EntityId?)null : targetPondRaw;

                if (savedVersion >= 9)
                {
                    EntityId targetLooseRaw = reader.ReadEntityId();
                    state.TargetLooseItemId = targetLooseRaw.IsNone ? (EntityId?)null : targetLooseRaw;
                    EntityId haulingLooseRaw = reader.ReadEntityId();
                    state.HaulingLooseItemId = haulingLooseRaw.IsNone ? (EntityId?)null : haulingLooseRaw;
                }

                if (savedVersion >= 10)
                {
                    EntityId moveOrderSourceRaw = reader.ReadEntityId();
                    state.MoveOrderSourceZoneId = moveOrderSourceRaw.IsNone ? (EntityId?)null : moveOrderSourceRaw;
                }

                state.LastAteFromMound = reader.ReadBool();

                if (savedVersion >= 11)
                {
                    state.Energy = reader.ReadDouble();
                    state.Comfort = reader.ReadDouble();
                    state.TimePreference = (TimePreference)reader.ReadInt();
                    state.HomeWant = reader.ReadDouble();
                    state.OwnOrRent = (OwnOrRent)reader.ReadInt();
                    state.RoughSleeper = reader.ReadBool();
                }
                else
                {
                    // R25: an old save never rolled these - roll them now, from the world seed, and set energy/comfort as if this person had just been created.
                    SimRandom legacyRandom = _randomService.GetStream(LegacyHomeRollsStreamName);
                    RollHomeAndSleepTraits(legacyRandom, state);
                    state.Energy = ComputeStartingEnergy(state, _context.CurrentTick);
                    state.Comfort = _settings.Get(StartingComfortSettingId);
                }

                if (savedVersion >= 12)
                {
                    state.AdventureAmbition = reader.ReadBool();
                    state.ScoutLoopRadiusMeters = reader.ReadDouble();
                    state.ScoutLoopAngleDegrees = reader.ReadDouble();
                }
                else
                {
                    // R26: an old save never rolled this, and its skills never included Scouting at all - roll both now, from the world seed, the same way a loaded old save's R25 traits are rolled (never the adventure ambition for the Monarch).
                    SimRandom legacyAmbitionRandom = _randomService.GetStream(LegacyAdventureAmbitionStreamName);
                    state.AdventureAmbition = state.Role != PersonRole.Monarch && legacyAmbitionRandom.Chance((float)_settings.Get(AdventureAmbitionChanceSettingId));
                    RollMissingScoutingSkillForOldSave(legacyAmbitionRandom, state);
                }

                state.LikedSkillIds.AddRange(reader.ReadStringList());
                state.DislikedSkillIds.AddRange(reader.ReadStringList());
                foreach (KeyValuePair<string, double> kvp in ReadStringDoubleMap(reader))
                {
                    state.SkillExperienceHours[kvp.Key] = kvp.Value;
                }

                if (savedVersion >= 14)
                {
                    state.ConstructionInterest = reader.ReadBool();
                    EntityId constructionSiteRaw = reader.ReadEntityId();
                    state.ConstructionSiteId = constructionSiteRaw.IsNone ? (EntityId?)null : constructionSiteRaw;
                    EntityId constructionSourceZoneRaw = reader.ReadEntityId();
                    state.ConstructionSourceZoneId = constructionSourceZoneRaw.IsNone ? (EntityId?)null : constructionSourceZoneRaw;
                }
                else
                {
                    // R28: an old save never rolled this - roll it now, from the world seed, the same way a loaded old save's adventure ambition is rolled (never for the Monarch). No in-progress construction work to restore; the site/zone fields simply default to null.
                    SimRandom legacyConstructionRandom = _randomService.GetStream(LegacyConstructionInterestStreamName);
                    state.ConstructionInterest = state.Role != PersonRole.Monarch && legacyConstructionRandom.Chance((float)_settings.Get(ConstructionInterestChanceSettingId));
                }

                if (savedVersion >= 13 && reader.ReadBool())
                {
                    state.WalkStuckSinceTick = reader.ReadLong();
                    state.WalkStuckAtWorldX = reader.ReadDouble();
                    state.WalkStuckAtWorldZ = reader.ReadDouble();
                }

                _people.Add(id, state);

                // A person waiting InsideBuilding, or asleep SleepingInside, holds no real reservation (see SpawnFoundersInside / StartSleepingInsideAction) - several of them can share the same ReservedCell (the door), so registering it here for every one of them would hand the door's reservation to whichever was read last, blocking everyone else from ever coming out.
                if (state.CurrentAction.Kind != ActionKind.InsideBuilding && state.CurrentAction.Kind != ActionKind.SleepingInside)
                {
                    _reservedCells[reservedCell] = id;
                }
            }

            int stashCount = reader.ReadInt();
            for (int i = 0; i < stashCount; i++)
            {
                EntityId buildingId = reader.ReadEntityId();
                _homeStashesByBuilding[buildingId] = ReadStringIntMap(reader);
            }
        }

        private static void WriteAction(SaveWriter writer, PersonAction action)
        {
            writer.WriteInt((int)action.Kind);
            writer.WriteString(action.Thought);
            writer.WriteLong(action.StartTick);
            writer.WriteLong(action.DurationTicks);
            writer.WriteInt(action.TargetCell.X);
            writer.WriteInt(action.TargetCell.Z);
            writer.WriteInt(action.Path.Count);
            foreach (CellCoord cell in action.Path)
            {
                writer.WriteInt(cell.X);
                writer.WriteInt(cell.Z);
            }

            writer.WriteInt(action.NextPathIndex);
            writer.WriteDouble(action.DistanceTraveledMeters);
            writer.WriteDouble(action.TotalDistanceMeters);
            writer.WriteEntityId(action.BuildingId);
            writer.WriteString(action.SkillId);
            writer.WriteString(action.GatherItemId);
            writer.WriteString(action.BonusItemId);
            writer.WriteDouble(action.BonusChance);
            writer.WriteString(action.ResourceContentId);
        }

        private static PersonAction ReadAction(SaveReader reader)
        {
            var action = new PersonAction
            {
                Kind = (ActionKind)reader.ReadInt(),
                Thought = reader.ReadString(),
                StartTick = reader.ReadLong(),
                DurationTicks = reader.ReadLong(),
                TargetCell = new CellCoord(reader.ReadInt(), reader.ReadInt())
            };

            int pathCount = reader.ReadInt();
            var path = new List<CellCoord>(pathCount);
            for (int i = 0; i < pathCount; i++)
            {
                path.Add(new CellCoord(reader.ReadInt(), reader.ReadInt()));
            }

            action.Path = path;
            action.NextPathIndex = reader.ReadInt();
            action.DistanceTraveledMeters = reader.ReadDouble();
            action.TotalDistanceMeters = reader.ReadDouble();
            action.BuildingId = reader.ReadEntityId();
            action.SkillId = reader.ReadString();
            action.GatherItemId = reader.ReadString();
            action.BonusItemId = reader.ReadString();
            action.BonusChance = reader.ReadDouble();
            action.ResourceContentId = reader.ReadString();
            return action;
        }

        private static void WriteHistory(SaveWriter writer, List<PersonActionHistoryEntry> history)
        {
            writer.WriteInt(history.Count);
            foreach (PersonActionHistoryEntry entry in history)
            {
                writer.WriteInt((int)entry.Kind);
                writer.WriteString(entry.Thought);
                writer.WriteLong(entry.StartTick);
                writer.WriteLong(entry.DurationTicks);
            }
        }

        private static void ReadHistory(SaveReader reader, List<PersonActionHistoryEntry> history)
        {
            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                var kind = (ActionKind)reader.ReadInt();
                string thought = reader.ReadString();
                long startTick = reader.ReadLong();
                long durationTicks = reader.ReadLong();
                history.Add(new PersonActionHistoryEntry(kind, thought, startTick, durationTicks));
            }
        }

        private static void WriteNotes(SaveWriter writer, List<PersonNote> notes)
        {
            writer.WriteInt(notes.Count);
            foreach (PersonNote note in notes)
            {
                writer.WriteString(note.Text);
                writer.WriteLong(note.Tick);
            }
        }

        private static void ReadNotes(SaveReader reader, List<PersonNote> notes)
        {
            int count = reader.ReadInt();
            for (int i = 0; i < count; i++)
            {
                string text = reader.ReadString();
                long tick = reader.ReadLong();
                notes.Add(new PersonNote(text, tick));
            }
        }

        private static void WriteStringDoubleMap(SaveWriter writer, IReadOnlyDictionary<string, double> map)
        {
            writer.WriteInt(map.Count);
            foreach (KeyValuePair<string, double> kvp in map)
            {
                writer.WriteString(kvp.Key);
                writer.WriteDouble(kvp.Value);
            }
        }

        private static Dictionary<string, double> ReadStringDoubleMap(SaveReader reader)
        {
            int count = reader.ReadInt();
            var map = new Dictionary<string, double>(count);
            for (int i = 0; i < count; i++)
            {
                string key = reader.ReadString();
                double value = reader.ReadDouble();
                map[key] = value;
            }

            return map;
        }

        private static void WriteStringIntMap(SaveWriter writer, IReadOnlyDictionary<string, int> map)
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
            int count = reader.ReadInt();
            var map = new Dictionary<string, int>(count);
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
