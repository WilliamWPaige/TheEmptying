using TheEmptying.Core.Modules;
using TheEmptying.Modules.Buildings;
using TheEmptying.Modules.Construction;
using TheEmptying.Modules.Discovery;
using TheEmptying.Modules.Jobs;
using TheEmptying.Modules.LooseItems;
using TheEmptying.Modules.Map;
using TheEmptying.Modules.People;
using TheEmptying.Modules.Ponds;
using TheEmptying.Modules.Resources;
using TheEmptying.Modules.Zones;

namespace TheEmptying.Presentation
{
    /// <summary>
    /// Every module the game knows how to run, regardless of whether its
    /// manifest enables it. The single shared list the game scene and editor
    /// tools (the block catalog) both build from, so neither can drift out of
    /// sync with the other. A new instance each call, since modules hold
    /// per-game state. R27/R28: also the one place PeopleModule's job- and
    /// construction-related delegate properties are wired to JobsModule's
    /// and ConstructionModule's methods (and ConstructionModule's own
    /// BuilderJobHolderPredicate to JobsModule) - none of the three ever
    /// references another by name in its constructor, so there's no compile
    /// cycle; this static method is the composition root that ties them
    /// together after all exist.
    /// </summary>
    public static class ModuleCatalog
    {
        public static IModule[] CreateModules()
        {
            var map = new MapModule();
            var buildings = new BuildingsModule(map);
            var ponds = new PondsModule(map);
            var zones = new ZonesModule(map, buildings, ponds);
            var looseItems = new LooseItemsModule(map, buildings, ponds, zones);
            var resources = new ResourcesModule();
            var people = new PeopleModule(map, buildings, zones, ponds, looseItems, resources);
            var construction = new ConstructionModule(map, buildings, zones, looseItems, resources);
            var jobs = new JobsModule(people, resources, zones, construction);

            people.ScoutJobHolderPredicate = jobs.IsScoutJobHolder;
            people.HaulerJobHolderPredicate = jobs.IsHaulerJobHolder;
            people.ForagerJobHolderPredicate = jobs.IsForagerJobHolder;
            people.ForagerPriorityItemsProvider = jobs.GetForagerPriorityListForDispatch;
            people.BuilderJobHolderPredicate = jobs.IsBuilderJobHolder;

            people.BuilderWorkSiteProvider = construction.TryGetOrAssignBuilderSite;
            people.ConstructionSiteFootprintProvider = construction.GetFootprint;
            people.ConstructionWorkHoursProvider = construction.GetWorkHours;
            people.ConstructionDeliveryNeedsProvider = construction.GetDeliveryNeeds;
            people.ConstructionWorkCompletedHandler = construction.OnWorkCompleted;
            people.ConstructionMaterialDeliveredHandler = construction.OnMaterialDelivered;
            people.ConstructionBuilderStoppedHandler = construction.ReleaseBuilder;

            return new IModule[] { map, buildings, zones, ponds, looseItems, resources, people, construction, new DiscoveryModule(), jobs };
        }
    }
}
