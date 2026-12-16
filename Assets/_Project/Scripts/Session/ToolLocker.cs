using UnityEngine;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// The place on the crew ship where one kind of tool is taken from. It never runs out: whoever
    /// loses theirs takes another. What hangs there is only for show.
    /// It is the interactable only; the <see cref="ToolSupply"/> hands out the tool, and also gives
    /// this its id and puts it in the registry, since a ship has no network object of its own.
    /// Sits in the ship prefab. Players aim at this object's own position, so it must be outside the
    /// hull's colliders.
    /// New in the slice.
    /// </summary>
    public class ToolLocker : MonoBehaviour, IInteractable
    {
        /// <summary>
        /// What is taken here.
        /// </summary>
        [SerializeField]
        private ToolKind _kind = ToolKind.Wrench;

        /// <summary>
        /// Its name, for the prompt.
        /// </summary>
        [SerializeField]
        private string _toolName = "wrench";

        /// <summary>
        /// Furthest it can be used from, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _range = 2f;

        /// <summary>
        /// Who hands out the tools.
        /// </summary>
        private ToolSupply _supply;

        /// <summary>
        /// The ship it is on.
        /// </summary>
        private ShipRoot _ship;

        /// <inheritdoc/>
        public int InteractableId { get; private set; } = InteractionQuery.NoTarget;

        /// <inheritdoc/>
        public int Frame => _ship.ShipId;

        /// <inheritdoc/>
        public Vector3 FramePoint { get; private set; }

        /// <summary>
        /// What is taken here.
        /// </summary>
        public ToolKind Kind => _kind;

        /// <summary>
        /// Its name.
        /// </summary>
        public string ToolName => _toolName;

        /// <inheritdoc/>
        public float Range => _range;

        /// <inheritdoc/>
        public float HoldSeconds => 0f;

        /// <inheritdoc/>
        public string Prompt => $"Take a {_toolName}";

        /// <summary>
        /// Ties it to the supply under an id that is the same on every peer.
        /// </summary>
        public void Bind(ToolSupply supply, ShipRoot ship, int id)
        {
            _supply = supply;
            _ship = ship;
            InteractableId = id;
            FramePoint = ship.transform.InverseTransformPoint(transform.position);
        }

        /// <summary>
        /// Usable for anyone with free hands who doesn't have one yet.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            blockedReason = null;
            if (context.HeldId != InteractionQuery.NoTarget)
                blockedReason = "Your hands are full";
            else if ((context.Tools & _kind) != 0)
                blockedReason = "You already have one";
            return blockedReason == null;
        }

        /// <summary>
        /// Has a new one handed to the user.
        /// </summary>
        public void OnUseServer(IInteractor user)
        {
            _supply.GiveServer(user, _kind);
        }

        /// <summary>
        /// Draws the use point, when selected.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, 0.1f);
        }
    }
}
