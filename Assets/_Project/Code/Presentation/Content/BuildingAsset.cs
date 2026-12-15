using System;
using System.Collections.Generic;
using TheEmptying.Core.Content;
using UnityEngine;

namespace TheEmptying.Presentation.Content
{
    [CreateAssetMenu(menuName = "The Emptying/Building", fileName = "building")]
    public sealed class BuildingAsset : ContentAssetBase
    {
        /// <summary>R28: one entry of the materials list in the Inspector - an item's content Id and how much of it, in total, this building needs.</summary>
        [Serializable]
        public struct MaterialEntry
        {
            public string itemId;
            public int amount;
        }

        [SerializeField] private string id;
        [SerializeField] private string displayName;
        [SerializeField] private GameObject model;
        [SerializeField] private int footprintWidth = 1;
        [SerializeField] private int footprintDepth = 1;
        [SerializeField] private List<MaterialEntry> materials = new List<MaterialEntry>();
        [SerializeField] private int stageCount = 1;
        [SerializeField] private double workHoursUnskilled;
        [SerializeField] private double workHoursSkilled;
        [SerializeField] private double workHoursMaster;
        [SerializeField] private bool buildableFromMenu;

        public override string Id => id;
        public override string IdPrefix => "building.";
        public override string ContentTypeName => BuiltInContentTypes.BuildingTypeName;
        public override string DisplayName => displayName;
        public override GameObject Model => model;
        public int FootprintWidth => footprintWidth;
        public int FootprintDepth => footprintDepth;
        public IReadOnlyList<MaterialEntry> Materials => materials;
        public int StageCount => stageCount;
        public double WorkHoursUnskilled => workHoursUnskilled;
        public double WorkHoursSkilled => workHoursSkilled;
        public double WorkHoursMaster => workHoursMaster;
        public bool BuildableFromMenu => buildableFromMenu;

        public override IEnumerable<string> ValidateSelf()
        {
            foreach (string problem in base.ValidateSelf())
            {
                yield return problem;
            }

            if (footprintWidth < 1)
            {
                yield return "Footprint width must be at least 1.";
            }

            if (footprintDepth < 1)
            {
                yield return "Footprint depth must be at least 1.";
            }

            if (stageCount < 1)
            {
                yield return "Stage count must be at least 1.";
            }

            if (workHoursUnskilled < 0 || workHoursSkilled < 0 || workHoursMaster < 0)
            {
                yield return "Work hours must not be negative.";
            }

            foreach (MaterialEntry material in materials)
            {
                if (string.IsNullOrEmpty(material.itemId))
                {
                    yield return "Every material needs an item Id.";
                }

                if (material.amount < 1)
                {
                    yield return $"Material '{material.itemId}' needs an amount of at least 1.";
                }
            }
        }

#if UNITY_EDITOR
        public void SetForEditor(string id, string displayName, GameObject model, int footprintWidth, int footprintDepth)
        {
            this.id = id;
            this.displayName = displayName;
            this.model = model;
            this.footprintWidth = footprintWidth;
            this.footprintDepth = footprintDepth;
        }

        public void SetForEditor(
            string id,
            string displayName,
            GameObject model,
            int footprintWidth,
            int footprintDepth,
            List<MaterialEntry> materials,
            int stageCount,
            double workHoursUnskilled,
            double workHoursSkilled,
            double workHoursMaster,
            bool buildableFromMenu)
        {
            this.id = id;
            this.displayName = displayName;
            this.model = model;
            this.footprintWidth = footprintWidth;
            this.footprintDepth = footprintDepth;
            this.materials = materials ?? new List<MaterialEntry>();
            this.stageCount = stageCount;
            this.workHoursUnskilled = workHoursUnskilled;
            this.workHoursSkilled = workHoursSkilled;
            this.workHoursMaster = workHoursMaster;
            this.buildableFromMenu = buildableFromMenu;
        }
#endif
    }
}
