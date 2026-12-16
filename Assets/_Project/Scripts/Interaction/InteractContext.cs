using UnityEngine;

namespace WTA.Interaction
{
    /// <summary>
    /// What an interactable may ask about its user when deciding if it can be used. Built from the
    /// simulation, so the owner and the server get the same answer for the same tick.
    /// </summary>
    public readonly struct InteractContext
    {
        /// <summary>
        /// The user's <see cref="IInteractor.InteractorId"/>.
        /// </summary>
        public readonly int UserId;

        /// <summary>
        /// Id of what the user carries, or <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        public readonly int HeldId;

        /// <summary>
        /// The tool in the user's hand.
        /// </summary>
        public readonly ToolKind Tool;

        /// <summary>
        /// Every tool the user has on them, combined.
        /// </summary>
        public readonly ToolKind Tools;

        /// <summary>
        /// The frame the user's body is in: -1 for the world, else a ship id.
        /// </summary>
        public readonly int Frame;

        /// <summary>
        /// The user's body centre, in that frame's space.
        /// </summary>
        public readonly Vector3 Position;

        /// <summary>
        /// Fills every field.
        /// </summary>
        public InteractContext(int userId, int heldId, ToolKind tool, ToolKind tools, int frame, Vector3 position)
        {
            UserId = userId;
            HeldId = heldId;
            Tool = tool;
            Tools = tools;
            Frame = frame;
            Position = position;
        }
    }
}
