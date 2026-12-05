namespace TheEmptying.Presentation
{
    /// <summary>
    /// R26c: the shared shape of a window that a modal view (the zoning
    /// menu, the Escape menu) must hide while it's open and bring back
    /// afterward - ForceCloseForModal remembers whether the window was
    /// open so ForceReopenAfterModal can restore exactly that, never
    /// forcing it open if it wasn't. Lets a modal view hold one list of
    /// these instead of a separate typed field and call site per window,
    /// so adding a new window can't be missed.
    /// </summary>
    public interface IModalWindow
    {
        bool IsOpen { get; }
        void ForceCloseForModal();
        void ForceReopenAfterModal();
    }
}
