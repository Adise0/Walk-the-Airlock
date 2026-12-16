using UnityEngine;

namespace WTA.Interaction
{
    /// <summary>
    /// Something a player can use with F: the helm console, crates, tools and the lockers
    /// they come from, door switches and hack panels.
    /// It describes itself (where it is, how close, how long to hold, whether
    /// this user may) and does its effect on the server; aiming and holding are done by
    /// <see cref="InteractionQuery"/> and the Player layer's PlayerInteractor.
    /// Implementations add themselves to <see cref="InteractableRegistry"/> on every peer.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>
        /// A number only it has, the same on every peer: its NetworkObject's ObjectId if it has one
        /// to itself, or one far above those (the Session layer's ShipDoors gives them out).
        /// </summary>
        int InteractableId { get; }

        /// <summary>
        /// The frame it is in: -1 for the world, else a ship id.
        /// </summary>
        int Frame { get; }

        /// <summary>
        /// The point players aim at, in that frame's space. It must sit outside the hull's
        /// colliders, or line of sight to it always fails.
        /// </summary>
        Vector3 FramePoint { get; }

        /// <summary>
        /// Furthest it can be used from, in metres.
        /// </summary>
        float Range { get; }

        /// <summary>
        /// Seconds F must be held, or 0 to use it on the press.
        /// </summary>
        float HoldSeconds { get; }

        /// <summary>
        /// What using it does, for the prompt ("Start the raid").
        /// </summary>
        string Prompt { get; }

        /// <summary>
        /// Whether this user can use it now. If not, <paramref name="blockedReason"/> says why, for
        /// the greyed-out prompt. Runs inside the predicted tick, so it may only read state that
        /// is synced or predicted.
        /// </summary>
        bool CanUse(in InteractContext context, out string blockedReason);

        /// <summary>
        /// Does the effect on the shared world. Server only, once per use.
        /// </summary>
        void OnUseServer(IInteractor user);
    }
}
