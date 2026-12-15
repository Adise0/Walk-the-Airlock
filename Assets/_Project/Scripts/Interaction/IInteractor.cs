namespace WTA.Interaction
{
    /// <summary>
    /// Whoever is using an <see cref="IInteractable"/>. Interactables only know this interface, so
    /// the Interaction layer doesn't depend on the Player layer (the spec passes PlayerSim).
    /// Implemented by PlayerSim.
    /// </summary>
    public interface IInteractor
    {
        /// <summary>
        /// The user's network object id, the same on every peer.
        /// </summary>
        int InteractorId { get; }
    }
}
