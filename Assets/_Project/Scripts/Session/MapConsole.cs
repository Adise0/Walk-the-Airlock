using UnityEngine;
using WTA.Interaction;
using WTA.Player;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// The map table on the crew ship's bridge. F opens the ship map on the screen of whoever used
    /// it (the UI's MapScreen), where the gravity can be switched.
    /// It is the interactable only; <see cref="ShipGravity"/> gives it its id and puts it in the
    /// registry, since a ship has no network object of its own.
    /// Sits in the ship prefab. Players aim at this object's own position, so it must be outside the
    /// hull's colliders. Move the object to move the dot.
    /// New in the slice.
    /// </summary>
    public class MapConsole : MonoBehaviour, INoticeable
    {
        /// <summary>
        /// How much further than its range a user may drift before the map closes, in metres.
        /// </summary>
        private const float ReachSlack = 1f;

        /// <summary>
        /// The plan it shows.
        /// </summary>
        [SerializeField]
        private ShipMap _map;

        /// <summary>
        /// Furthest it can be used from, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _range = 2.5f;

        /// <summary>
        /// How near a player must be for the dot on it to show, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _noticeRange = 5f;

        /// <inheritdoc cref="_map"/>
        public ShipMap Map => _map;

        /// <summary>
        /// The ship it is on.
        /// </summary>
        public ShipRoot Ship { get; private set; }

        /// <inheritdoc/>
        public int InteractableId { get; private set; } = InteractionQuery.NoTarget;

        /// <inheritdoc/>
        public int Frame => Ship.ShipId;

        /// <inheritdoc/>
        public Vector3 FramePoint { get; private set; }

        /// <inheritdoc/>
        public float Range => _range;

        /// <inheritdoc/>
        public float NoticeRange => _noticeRange;

        /// <inheritdoc/>
        public float HoldSeconds => 0f;

        /// <inheritdoc/>
        public string Prompt => "Open the ship map";

        /// <summary>
        /// Ties it to its ship under an id that is the same on every peer.
        /// </summary>
        public void Bind(ShipRoot ship, int id)
        {
            Ship = ship;
            InteractableId = id;
            FramePoint = ship.transform.InverseTransformPoint(transform.position);
        }

        /// <summary>
        /// True while a player is alive and still at the console.
        /// </summary>
        public bool IsAtConsole(PlayerSim player)
        {
            return player.Body != null && !player.IsOut && player.Body.Frame == Frame
                && Vector3.Distance(player.Body.Position, FramePoint) <= _range + ReachSlack;
        }

        /// <summary>
        /// Anyone can look at it, with full hands too.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            blockedReason = null;
            return true;
        }

        /// <summary>
        /// Nothing happens on the server: the map opens on the user's own screen.
        /// </summary>
        public void OnUseServer(IInteractor user) { }

        /// <summary>
        /// Draws the use point.
        /// </summary>
        private void OnDrawGizmos()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, 0.1f);
        }
    }
}
