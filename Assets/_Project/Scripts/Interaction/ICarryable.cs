using UnityEngine;

namespace WTA.Interaction
{
    /// <summary>
    /// Something a player carries with both hands and can secure to their ship: a crate. Nothing
    /// else can be in hand meanwhile. Picking it up and letting it go are in
    /// <see cref="IHoldable"/>.
    /// Called by the Player layer's PlayerCarry and PlayerSim, which know only this interface.
    /// </summary>
    public interface ICarryable : IHoldable
    {
        /// <summary>
        /// Edge length of the cube it takes up, in metres.
        /// </summary>
        float Size { get; }

        /// <summary>
        /// Furthest the surface it is secured to can be from the carrier's eyes, in metres.
        /// </summary>
        float SecureReach { get; }

        /// <summary>
        /// Seconds F must be held to secure it.
        /// </summary>
        float SecureSeconds { get; }

        /// <summary>
        /// Secures it: from now on it stays at a pose in a ship's frame and nothing moves it, until
        /// someone picks it up again. Server only.
        /// </summary>
        void SecureServer(int ship, Pose pose);

        /// <summary>
        /// Shows it as secured by this carrier, at a pose in a ship's frame. Ignored if this
        /// carrier doesn't have it.
        /// </summary>
        void ShowSecured(IInteractor carrier, int ship, Pose pose);
    }
}
