namespace TheEmptying.Modules.Construction
{
    /// <summary>R28: a snapshot of a site's current stage and progress, for Presentation - never changes anything, see ConstructionModule.GetDisplayInfo.</summary>
    public readonly struct ConstructionSiteDisplayInfo
    {
        public string ContentId { get; }
        public int StageIndex0Based { get; }
        public int StageCount { get; }
        public double StageWorkFraction { get; }
        public bool IsCancelling { get; }
        public double TakedownFraction { get; }

        public ConstructionSiteDisplayInfo(string contentId, int stageIndex0Based, int stageCount, double stageWorkFraction, bool isCancelling, double takedownFraction)
        {
            ContentId = contentId;
            StageIndex0Based = stageIndex0Based;
            StageCount = stageCount;
            StageWorkFraction = stageWorkFraction;
            IsCancelling = isCancelling;
            TakedownFraction = takedownFraction;
        }
    }
}
