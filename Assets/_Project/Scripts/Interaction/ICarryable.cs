using UnityEngine;

namespace WTA.Interaction
{
    /// <summary>
    /// Something a player can pick up with F, carry, and secure to their ship: a crate. Using it picks it up; the methods
    /// here do the rest. Who holds what is decided in the player's predicted state, so there are
    /// two kinds of calls:
    /// - The "Server" methods change the shared world, once.
    /// - The "Show" and "Draw" methods only follow what this peer currently believes, on every
    ///   peer, so the holder sees the result at once.
    /// Called by the Player layer's PlayerCarry and PlayerSim, which know only this interface.
    /// </summary>
    public interface ICarryable : IInteractable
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
        /// True if, as far as this peer knows, someone is carrying it.
        /// </summary>
        bool IsCarried { get; }

        /// <summary>
        /// True if a collider is its own, so it never counts as being in its own way.
        /// </summary>
        bool Owns(Collider collider);

        /// <summary>
        /// Lets it loose at a pose in a frame, moving at a velocity in that frame. Server only.
        /// </summary>
        void ReleaseServer(int frame, Pose pose, Vector3 velocity);

        /// <summary>
        /// Secures it: from now on it stays at a pose in a ship's frame and nothing moves it, until
        /// someone picks it up again. Server only.
        /// </summary>
        void SecureServer(int ship, Pose pose);

        /// <summary>
        /// Removes it for good: its holder got lost in space with it. Server only.
        /// </summary>
        void LoseServer();

        /// <summary>
        /// Shows it as carried by this carrier. Called every tick while carried. Ignored while
        /// another carrier has it: two players can both believe they grabbed it, until the server
        /// corrects one of them.
        /// </summary>
        void ShowCarried(IInteractor carrier);

        /// <summary>
        /// Shows it as let go by this carrier, at a pose and velocity in a frame. Ignored if this
        /// carrier doesn't have it.
        /// </summary>
        void ShowReleased(IInteractor carrier, int frame, Pose pose, Vector3 velocity);

        /// <summary>
        /// Shows it as secured by this carrier, at a pose in a ship's frame. Ignored if this
        /// carrier doesn't have it.
        /// </summary>
        void ShowSecured(IInteractor carrier, int ship, Pose pose);

        /// <summary>
        /// Puts its visual at a world pose this frame. Ignored if this carrier doesn't have it.
        /// </summary>
        void DrawCarried(IInteractor carrier, Vector3 position, Quaternion rotation);
    }
}
