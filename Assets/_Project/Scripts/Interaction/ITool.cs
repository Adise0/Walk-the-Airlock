using UnityEngine;

namespace WTA.Interaction
{
    /// <summary>
    /// A tool a player can have in the hotbar, one of each kind: the wrench and the hack kit.
    /// Picking it up and letting it go are in <see cref="IHoldable"/>.
    /// Called by the Player layer's PlayerTools and PlayerSim, which know only this interface.
    /// New in the slice.
    /// </summary>
    public interface ITool : IHoldable
    {
        /// <summary>
        /// What it is.
        /// </summary>
        ToolKind Kind { get; }

        /// <summary>
        /// The box it takes up, in metres.
        /// </summary>
        Vector3 Size { get; }

        /// <summary>
        /// Where its owner sees the grip, from the eyes in view axes.
        /// </summary>
        Pose ViewHold { get; }

        /// <summary>
        /// Where others see the grip: the position from the body's centre in body axes, the
        /// rotation from the way the player looks.
        /// </summary>
        Pose BodyHold { get; }

        /// <summary>
        /// Hides it: this carrier has it, but not in hand. Ignored if this carrier doesn't have it.
        /// </summary>
        void HideCarried(IInteractor carrier);
    }
}
