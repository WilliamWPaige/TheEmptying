using System;
using System.Collections.Generic;
using System.Linq;
using TheEmptying.Core.Content;
using TheEmptying.Core.Entities;
using TheEmptying.Core.Events;
using TheEmptying.Core.Modules;
using TheEmptying.Core.Saves;
using TheEmptying.Core.Scheduling;
using TheEmptying.Modules.Construction;
using TheEmptying.Modules.People;
using TheEmptying.Modules.Resources;
using TheEmptying.Modules.Zones;

namespace TheEmptying.Modules.Jobs
{
    /// <summary>
    /// R27/R28: crown jobs (Scout, Forager, Hauler, Builder) with wages.
    /// Depends on People (who can hold a job, and to drive their
    /// behavior), Resources (Forager's priority list is built from found
    /// no-tool items), Zones (Hauler needs a stockpile to exist) and
    /// Construction (Builder is available once a buildable building
    /// exists). PeopleModule knows nothing about this module by name - it
    /// only exposes a few delegate properties (ScoutJobHolderPredicate and
    /// friends) that ModuleCatalog wires up to this module's methods after
    /// constructing both, so the dependency only ever runs one way;
    /// ConstructionModule gets the same treatment the other way (its
    /// BuilderJobHolderPredicate is wired to this module's IsBuilderJobHolder).
    /// </summary>
    public sealed class JobsModule : IModule, ISaveableModule
    {
        public const string ModuleId = "module.jobs";

        public const string WageCopperPerDaySettingId = "setting.jobs.wage_copper_per_day";
        public const string DebtGameOverCopperSettingId = "setting.jobs.debt_game_over_copper";
        public const string DefaultWantedScoutSettingId = "setting.jobs.default_wanted_scout";
        public const string DefaultWantedForagerSettingId = "setting.jobs.default_wanted_forager";
        public const string DefaultWantedHaulerSettingId = "setting.jobs.default_wanted_hauler";
        public const string DefaultWantedBuilderSettingId = "setting.jobs.default_wanted_builder";

        private static readonly JobKind[] AllJobs = { JobKind.Scout, JobKind.Forager, JobKind.Hauler, JobKind.Builder };

        /// <summary>R28: an old save (SectionVersion &lt; 2) only ever wrote these three - Builder didn't exist yet.</summary>
        private static readonly JobKind[] LegacyJobs = { JobKind.Scout, JobKind.Forager, JobKind.Hauler };

        private readonly PeopleModule _peopleModule;
        private readonly ResourcesModule _resourcesModule;
        private readonly ZonesModule _zonesModule;
        private readonly ConstructionModule _constructionModule;

        private ModuleContext _context;

        private readonly Dictionary<JobKind, int> _wanted = new Dictionary<JobKind, int>();
        private readonly Dictionary<JobKind, List<EntityId>> _holders = new Dictionary<JobKind, List<EntityId>>();
        private readonly HashSet<EntityId> _pendingRemoval = new HashSet<EntityId>();
        private readonly List<string> _foragerPriority = new List<string>();

        /// <summary>R28: items on the Forager priority list the player has marked Skip - excluded from GetForagerPriorityListForDispatch, but still shown (and still ranked) in GetForagerPriorityList, so the toggle itself stays visible.</summary>
        private readonly HashSet<string> _foragerSkipped = new HashSet<string>(StringComparer.Ordinal);

        private readonly List<DebtEntry> _debts = new List<DebtEntry>();
        private int _totalDebtTenthCopper;
        private bool _gameOverFired;

        public string Id => ModuleId;
        public int Version => 1;
        public IReadOnlyList<string> Dependencies { get; } = new[] { PeopleModule.ModuleId, ResourcesModule.ModuleId, ZonesModule.ModuleId, ConstructionModule.ModuleId };
        public int SectionVersion => 2;

        /// <summary>Fired once, the only time total debt reaches the game-over setting.</summary>
        public event Action GameOverDebtReached;

        public bool IsGameOver { get; private set; }

        public JobsModule(PeopleModule peopleModule, ResourcesModule resourcesModule, ZonesModule zonesModule, ConstructionModule constructionModule)
        {
            _peopleModule = peopleModule;
            _resourcesModule = resourcesModule;
            _zonesModule = zonesModule;
            _constructionModule = constructionModule;
        }

        public void Initialize(ModuleContext context)
        {
            _context = context;

            foreach (JobKind job in AllJobs)
            {
                _holders[job] = new List<EntityId>();
            }

            _wanted[JobKind.Scout] = (int)context.Settings.Get(DefaultWantedScoutSettingId);
            _wanted[JobKind.Forager] = (int)context.Settings.Get(DefaultWantedForagerSettingId);
            _wanted[JobKind.Hauler] = (int)context.Settings.Get(DefaultWantedHaulerSettingId);
            _wanted[JobKind.Builder] = (int)context.Settings.Get(DefaultWantedBuilderSettingId);

            context.RegisterSystem(new JobsUpkeepSystem(this), interval: 1, offset: 0, order: -1);
            context.Subscribe<NewDayEvent>(e => PayWages(e.Tick));

            if (!context.IsLoading)
            {
                FillOpenSlots();
            }
        }

        public void Shutdown()
        {
        }

        // ----- wiring points for PeopleModule's delegate properties (set by ModuleCatalog) -----

        public bool IsScoutJobHolder(EntityId personId) => GetJobOf(personId) == JobKind.Scout;
        public bool IsHaulerJobHolder(EntityId personId) => GetJobOf(personId) == JobKind.Hauler;
        public bool IsForagerJobHolder(EntityId personId) => GetJobOf(personId) == JobKind.Forager;
        public bool IsBuilderJobHolder(EntityId personId) => GetJobOf(personId) == JobKind.Builder;
        /// <summary>R27/R28: the Forager priority list a Forager actually dispatches against - rank order, with every Skip-marked item left out entirely.</summary>
        public IReadOnlyList<string> GetForagerPriorityListForDispatch()
        {
            EnsureForagerPriorityIncludesAllFound();
            return _foragerPriority.Where(id => !_foragerSkipped.Contains(id)).ToList();
        }

        // ----- queries -----

        public int GetWanted(JobKind job) => _wanted[job];

        public IReadOnlyList<EntityId> GetHolders(JobKind job) => _holders[job];

        /// <summary>R27: every item on the Forager priority list, rank order - the player-facing list, including Skip-marked items (see IsForagerSkipped), so the toggle itself stays visible.</summary>
        public IReadOnlyList<string> GetForagerPriorityList()
        {
            EnsureForagerPriorityIncludesAllFound();
            return _foragerPriority;
        }

        /// <summary>R28: whether the player has marked this Forager priority item Skip - a Forager never gathers it, regardless of rank.</summary>
        public bool IsForagerSkipped(string itemId) => _foragerSkipped.Contains(itemId);

        public int TotalDebtTenthCopper => _totalDebtTenthCopper;

        public double WageCopperPerDay => _context.Settings.Get(WageCopperPerDaySettingId);

        public JobKind? GetJobOf(EntityId personId)
        {
            foreach (JobKind job in AllJobs)
            {
                if (_holders[job].Contains(personId))
                {
                    return job;
                }
            }

            return null;
        }

        /// <summary>Scout is always available; Forager once any no-tool item is found; Hauler once any stockpile exists; Builder once Construction reports at least one buildable (unlocked) building.</summary>
        public bool IsAvailable(JobKind job)
        {
            switch (job)
            {
                case JobKind.Scout:
                    return true;
                case JobKind.Forager:
                    EnsureForagerPriorityIncludesAllFound();
                    return _foragerPriority.Count > 0;
                case JobKind.Hauler:
                    return _zonesModule.Stockpiles.Any();
                case JobKind.Builder:
                    return _constructionModule.HasAnyBuildableBuilding();
                default:
                    return false;
            }
        }

        // ----- player commands -----

        public void SetWanted(JobKind job, int newWanted)
        {
            newWanted = Math.Max(0, newWanted);
            _wanted[job] = newWanted;
            RecomputePendingRemovals(job);
            FillOpenSlots();
        }

        /// <summary>Moves itemId to newRank (1-based), swapping it with whichever item currently holds that rank. A no-op for an unranked or out-of-range item.</summary>
        public void SetForagerRank(string itemId, int newRank)
        {
            EnsureForagerPriorityIncludesAllFound();

            int fromIndex = _foragerPriority.IndexOf(itemId);
            int toIndex = newRank - 1;
            if (fromIndex < 0 || toIndex < 0 || toIndex >= _foragerPriority.Count || fromIndex == toIndex)
            {
                return;
            }

            string swapped = _foragerPriority[toIndex];
            _foragerPriority[toIndex] = itemId;
            _foragerPriority[fromIndex] = swapped;
        }

        /// <summary>R28: the Forager priority list's Skip toggle - a skipped item is never gathered, regardless of rank.</summary>
        public void SetForagerSkip(string itemId, bool skip)
        {
            if (skip)
            {
                _foragerSkipped.Add(itemId);
            }
            else
            {
                _foragerSkipped.Remove(itemId);
            }
        }

        /// <summary>Testing only: adds a flat amount of crown debt owed to nobody in particular, so the game-over threshold can be exercised without waiting on real wages.</summary>
        public void CheatAddDebt(int tenthCopper)
        {
            _debts.Add(new DebtEntry { PersonId = null, AmountTenthCopper = tenthCopper });
            _totalDebtTenthCopper += tenthCopper;
            CheckGameOver();
        }

        // ----- upkeep (runs every tick) -----

        private void Tick(long tick)
        {
            ProcessPendingRemovals();
            FillOpenSlots();
        }

        private void ProcessPendingRemovals()
        {
            if (_pendingRemoval.Count == 0)
            {
                return;
            }

            foreach (JobKind job in AllJobs)
            {
                List<EntityId> holders = _holders[job];
                for (int i = holders.Count - 1; i >= 0; i--)
                {
                    EntityId personId = holders[i];
                    if (!_pendingRemoval.Contains(personId))
                    {
                        continue;
                    }

                    if (_peopleModule.TryGetPerson(personId, out PersonState person) && person.IsCarryingAnything)
                    {
                        continue;
                    }

                    holders.RemoveAt(i);
                    _pendingRemoval.Remove(personId);
                }
            }
        }

        private void RecomputePendingRemovals(JobKind job)
        {
            List<EntityId> holders = _holders[job];
            int excess = Math.Max(0, holders.Count - _wanted[job]);

            for (int i = 0; i < holders.Count; i++)
            {
                bool shouldBePending = i >= holders.Count - excess;
                if (shouldBePending)
                {
                    _pendingRemoval.Add(holders[i]);
                }
                else
                {
                    _pendingRemoval.Remove(holders[i]);
                }
            }
        }

        private void FillOpenSlots()
        {
            foreach (JobKind job in AllJobs)
            {
                if (!IsAvailable(job))
                {
                    continue;
                }

                List<EntityId> holders = _holders[job];
                int openSlots = _wanted[job] - holders.Count;
                if (openSlots <= 0)
                {
                    continue;
                }

                List<EntityId> candidates = _peopleModule.People
                    .Where(row => GetJobOf(row.Key) == null)
                    .Where(row => Qualifies(job, row.Value))
                    .OrderByDescending(row => Likes(job, row.Value))
                    .ThenBy(row => row.Key.Index)
                    .Select(row => row.Key)
                    .ToList();

                foreach (EntityId candidate in candidates)
                {
                    if (openSlots <= 0)
                    {
                        break;
                    }

                    holders.Add(candidate);
                    openSlots--;
                }
            }
        }

        /// <summary>Founders and Commoners only - never the Monarch, never the Advisor.</summary>
        private static bool IsEligibleRole(PersonState person) => person.Role == PersonRole.Founder || person.Role == PersonRole.Commoner;

        private bool Qualifies(JobKind job, PersonState person)
        {
            if (!IsEligibleRole(person))
            {
                return false;
            }

            switch (job)
            {
                case JobKind.Scout:
                    return person.AdventureAmbition || !AnyEligiblePersonHasRealAdventureAmbition();
                case JobKind.Forager:
                    return !person.DislikedSkillIds.Contains(PeopleModule.ForagingSkillId);
                case JobKind.Hauler:
                    return !person.DislikedSkillIds.Contains(PeopleModule.HaulingSkillId);
                case JobKind.Builder:
                    return person.ConstructionInterest || !AnyEligiblePersonHasRealConstructionInterest();
                default:
                    return false;
            }
        }

        private static bool Likes(JobKind job, PersonState person)
        {
            switch (job)
            {
                case JobKind.Scout:
                    return person.LikedSkillIds.Contains(PeopleModule.ScoutingSkillId);
                case JobKind.Forager:
                    return person.LikedSkillIds.Contains(PeopleModule.ForagingSkillId);
                case JobKind.Hauler:
                    return person.LikedSkillIds.Contains(PeopleModule.HaulingSkillId);
                case JobKind.Builder:
                    return person.LikedSkillIds.Contains(PeopleModule.ConstructionSkillId);
                default:
                    return false;
            }
        }

        private bool AnyEligiblePersonHasRealAdventureAmbition()
        {
            foreach (KeyValuePair<EntityId, PersonState> row in _peopleModule.People)
            {
                if (IsEligibleRole(row.Value) && row.Value.AdventureAmbition)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>R28: the Builder equivalent of AnyEligiblePersonHasRealAdventureAmbition - as long as nobody eligible has the real construction interest, everyone qualifies, so there's always at least one Builder candidate.</summary>
        private bool AnyEligiblePersonHasRealConstructionInterest()
        {
            foreach (KeyValuePair<EntityId, PersonState> row in _peopleModule.People)
            {
                if (IsEligibleRole(row.Value) && row.Value.ConstructionInterest)
                {
                    return true;
                }
            }

            return false;
        }

        // ----- Forager priority list -----

        /// <summary>
        /// R27: appends any found no-tool item not already on the list, in
        /// find order - called lazily (from every accessor) rather than
        /// once at Initialize, since Initialize runs for every module
        /// before any of them (including ResourcesModule) have read their
        /// save data back; seeding eagerly there would miss everything an
        /// old save (with no Jobs section of its own) had already found.
        /// This is also exactly how "a newly found item joins ranked
        /// lowest" works during ordinary play, with no event subscription
        /// needed.
        /// </summary>
        private void EnsureForagerPriorityIncludesAllFound()
        {
            foreach (KeyValuePair<string, FoundResourceEntry> found in _resourcesModule.FoundItems)
            {
                if (!_foragerPriority.Contains(found.Key) && ItemNeedsNoTools(found.Key))
                {
                    _foragerPriority.Add(found.Key);
                }
            }
        }

        private bool ItemNeedsNoTools(string itemId)
        {
            return _context.Content.TryGet(BuiltInContentTypes.ItemTypeName, itemId, out ContentEntry entry)
                && entry.Definition is ItemContent item
                && item.NeedsNoTools;
        }

        // ----- wages and debt -----

        private int WageTenthCopper() => (int)Math.Round(WageCopperPerDay * 10.0);

        private void PayWages(long tick)
        {
            RepayDebtsFifo(tick);
            PayTodaysWages(tick);
            CheckGameOver();
        }

        private void PayTodaysWages(long tick)
        {
            int wage = WageTenthCopper();

            foreach (JobKind job in AllJobs)
            {
                foreach (EntityId personId in _holders[job])
                {
                    if (_peopleModule.TreasuryTenthCopper >= wage)
                    {
                        _peopleModule.SetTreasuryTenthCopper(_peopleModule.TreasuryTenthCopper - wage);
                        if (_peopleModule.TryGetPerson(personId, out PersonState person))
                        {
                            person.WalletTenthCopper += wage;
                        }

                        _peopleModule.AddPersonNote(personId, $"Wage: {PeopleModule.FormatTenthCopper(wage)}.", tick);
                    }
                    else
                    {
                        _debts.Add(new DebtEntry { PersonId = personId, AmountTenthCopper = wage });
                        _totalDebtTenthCopper += wage;
                    }
                }
            }
        }

        private void RepayDebtsFifo(long tick)
        {
            while (_debts.Count > 0 && _peopleModule.TreasuryTenthCopper >= _debts[0].AmountTenthCopper)
            {
                DebtEntry entry = _debts[0];
                _peopleModule.SetTreasuryTenthCopper(_peopleModule.TreasuryTenthCopper - entry.AmountTenthCopper);

                if (entry.PersonId.HasValue && _peopleModule.TryGetPerson(entry.PersonId.Value, out PersonState person))
                {
                    person.WalletTenthCopper += entry.AmountTenthCopper;
                    _peopleModule.AddPersonNote(entry.PersonId.Value, $"Wage: {PeopleModule.FormatTenthCopper(entry.AmountTenthCopper)} (owed).", tick);
                }

                _totalDebtTenthCopper -= entry.AmountTenthCopper;
                _debts.RemoveAt(0);
            }
        }

        private void CheckGameOver()
        {
            if (_gameOverFired)
            {
                return;
            }

            int threshold = (int)Math.Round(_context.Settings.Get(DebtGameOverCopperSettingId) * 10.0);
            if (_totalDebtTenthCopper >= threshold)
            {
                _gameOverFired = true;
                IsGameOver = true;
                GameOverDebtReached?.Invoke();
            }
        }

        // ----- save/load -----

        public void Write(SaveWriter writer)
        {
            foreach (JobKind job in AllJobs)
            {
                writer.WriteInt(_wanted[job]);
                writer.WriteEntityIdList(_holders[job]);
            }

            writer.WriteStringList(_foragerPriority);
            writer.WriteStringList(_foragerSkipped.OrderBy(id => id, StringComparer.Ordinal).ToList());

            writer.WriteInt(_debts.Count);
            foreach (DebtEntry entry in _debts)
            {
                writer.WriteBool(entry.PersonId.HasValue);
                if (entry.PersonId.HasValue)
                {
                    writer.WriteEntityId(entry.PersonId.Value);
                }

                writer.WriteInt(entry.AmountTenthCopper);
            }

            writer.WriteInt(_totalDebtTenthCopper);
            writer.WriteBool(_gameOverFired);
        }

        public void Read(SaveReader reader, int savedVersion)
        {
            _pendingRemoval.Clear();

            // R28: SectionVersion < 2 only ever wrote Scout/Forager/Hauler - Builder's wanted/holders stay at Initialize's fresh-game defaults (0 wanted, no holders).
            foreach (JobKind job in savedVersion >= 2 ? AllJobs : LegacyJobs)
            {
                _wanted[job] = reader.ReadInt();
                _holders[job] = reader.ReadEntityIdList();
                RecomputePendingRemovals(job);
            }

            _foragerPriority.Clear();
            _foragerPriority.AddRange(reader.ReadStringList());

            _foragerSkipped.Clear();
            if (savedVersion >= 2)
            {
                _foragerSkipped.UnionWith(reader.ReadStringList());
            }

            _debts.Clear();
            int debtCount = reader.ReadInt();
            for (int i = 0; i < debtCount; i++)
            {
                bool hasPerson = reader.ReadBool();
                EntityId? personId = hasPerson ? reader.ReadEntityId() : (EntityId?)null;
                int amount = reader.ReadInt();
                _debts.Add(new DebtEntry { PersonId = personId, AmountTenthCopper = amount });
            }

            _totalDebtTenthCopper = reader.ReadInt();
            _gameOverFired = reader.ReadBool();
            IsGameOver = _gameOverFired;
        }

        private struct DebtEntry
        {
            public EntityId? PersonId;
            public int AmountTenthCopper;
        }

        private sealed class JobsUpkeepSystem : ISimSystem
        {
            private readonly JobsModule _module;

            public JobsUpkeepSystem(JobsModule module)
            {
                _module = module;
            }

            public string Id => "system.jobs.upkeep";

            public void Update(long tick) => _module.Tick(tick);
        }
    }
}
