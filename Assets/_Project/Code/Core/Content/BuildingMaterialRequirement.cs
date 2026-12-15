using Newtonsoft.Json;

namespace TheEmptying.Core.Content
{
    /// <summary>R28: one material a building needs to be built - an item and the total amount needed across every stage.</summary>
    public sealed class BuildingMaterialRequirement
    {
        [JsonProperty("item")]
        public ContentRef<ItemContent> Item { get; set; }

        [JsonProperty("amount")]
        public int Amount { get; set; }
    }
}
