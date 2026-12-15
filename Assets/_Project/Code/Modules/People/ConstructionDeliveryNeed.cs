using TheEmptying.Core.Entities;

namespace TheEmptying.Modules.People
{
    /// <summary>R28: one outstanding (site, item) delivery need - a construction site still short of this item for its current stage. Set by ConstructionModule via PeopleModule.ConstructionDeliveryNeedsProvider, oldest site first, for a Hauler's dispatch search.</summary>
    public readonly struct ConstructionDeliveryNeed
    {
        public EntityId SiteId { get; }
        public string ItemId { get; }

        public ConstructionDeliveryNeed(EntityId siteId, string itemId)
        {
            SiteId = siteId;
            ItemId = itemId;
        }
    }
}
