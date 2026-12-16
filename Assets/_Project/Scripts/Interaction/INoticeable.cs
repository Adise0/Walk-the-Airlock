namespace WTA.Interaction
{
    /// <summary>
    /// An interactable that is easy to miss: a control that looks like any other part of the ship.
    /// The UI's HudDots shows a small dot on it from nearby, so players know where to aim.
    /// New in the slice.
    /// </summary>
    public interface INoticeable : IInteractable
    {
        /// <summary>
        /// How near a player must be for the dot to show, in metres. More than its range.
        /// </summary>
        float NoticeRange { get; }
    }
}
