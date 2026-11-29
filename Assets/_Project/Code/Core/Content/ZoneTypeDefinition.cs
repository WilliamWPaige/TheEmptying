using Newtonsoft.Json;

namespace TheEmptying.Core.Content
{
    /// <summary>
    /// R12: a kind of zone the player can draw. For now there is one:
    /// Stockpile (R25: the Living Area zone type was removed; housing
    /// zones will replace it later). ColorHex drives the drawn
    /// fill/outline color, a different one per type.
    /// </summary>
    public sealed class ZoneTypeDefinition : ContentDefinition
    {
        [JsonProperty("displayName")]
        public string DisplayName { get; set; }

        [JsonProperty("colorHex")]
        public string ColorHex { get; set; }

        /// <summary>R15b: a short explanation of what this zone type does, shown in the Discoveries window's Zones tab.</summary>
        [JsonProperty("description")]
        public string Description { get; set; }
    }
}
