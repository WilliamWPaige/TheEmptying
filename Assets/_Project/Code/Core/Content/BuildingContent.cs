using System.Collections.Generic;
using Newtonsoft.Json;

namespace TheEmptying.Core.Content
{
    /// <summary>
    /// A building type: has a footprint, in cells (R5, bare by design).
    /// R28: construction gains materials required (summed across every
    /// stage), how many stages it builds in, one builder's work time at
    /// each skill tier (in game hours, for the whole building - a stage
    /// needs its own cumulative share, computed from this), and whether
    /// the player can build it from the build menu.
    /// </summary>
    public sealed class BuildingContent : ContentDefinition
    {
        [JsonProperty("displayName")]
        public string DisplayName { get; set; }

        [JsonProperty("footprintWidth")]
        public int FootprintWidth { get; set; }

        [JsonProperty("footprintDepth")]
        public int FootprintDepth { get; set; }

        [JsonProperty("materials")]
        public List<BuildingMaterialRequirement> Materials { get; set; } = new List<BuildingMaterialRequirement>();

        [JsonProperty("stageCount")]
        public int StageCount { get; set; } = 1;

        /// <summary>In-game hours of one Unskilled builder's work, alone, to finish the whole building.</summary>
        [JsonProperty("workHoursUnskilled")]
        public double WorkHoursUnskilled { get; set; }

        [JsonProperty("workHoursSkilled")]
        public double WorkHoursSkilled { get; set; }

        [JsonProperty("workHoursMaster")]
        public double WorkHoursMaster { get; set; }

        /// <summary>Whether this building can be chosen from the build menu at all (once its materials are found) - false for a building only ever placed by some other flow (the keep, at founding).</summary>
        [JsonProperty("buildableFromMenu")]
        public bool BuildableFromMenu { get; set; }
    }
}
