using UnityEngine;
using WTA.Core;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// Opens and closes one ship door with F: the panel with two buttons next to a cargo door, or
    /// the wheel of a vault. It is the interactable only; the order goes through the ship's
    /// <see cref="ShipDoors"/>, which also gives it its id and puts it in the registry, since a
    /// ship has no network object of its own.
    /// If the panel has buttons, the one for the last order is pressed in for a moment.
    /// Sits on the panel or the door in the ship prefab.
    /// New in the slice.
    /// </summary>
    public class DoorSwitch : MonoBehaviour, IInteractable
    {
        /// <summary>
        /// Seconds a button stays pressed in.
        /// </summary>
        private const float PressSeconds = 0.3f;

        /// <summary>
        /// The door it works.
        /// </summary>
        [SerializeField]
        private ShipDoor _door;

        /// <summary>
        /// The point players aim at, ship-local. It must be outside the hull's colliders.
        /// </summary>
        [SerializeField]
        private Vector3 _usePoint;

        /// <summary>
        /// What it opens, for the prompt ("cargo door").
        /// </summary>
        [SerializeField]
        private string _doorName = "door";

        /// <summary>
        /// Seconds F must be held to open it. Closing takes one press.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _openHoldSeconds;

        /// <summary>
        /// Furthest it can be used from, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _range = 2f;

        /// <summary>
        /// The button that opens, if there is one.
        /// </summary>
        [SerializeField]
        private Transform _openButton;

        /// <summary>
        /// The button that closes, if there is one.
        /// </summary>
        [SerializeField]
        private Transform _closeButton;

        /// <summary>
        /// How far and which way a button goes when pressed, in its parent's axes.
        /// </summary>
        [SerializeField]
        private Vector3 _press;

        /// <summary>
        /// The doors of the ship it is on.
        /// </summary>
        private ShipDoors _doors;

        /// <summary>
        /// Where the open button is when not pressed.
        /// </summary>
        private Vector3 _openRest;

        /// <summary>
        /// Where the close button is when not pressed.
        /// </summary>
        private Vector3 _closeRest;

        /// <inheritdoc/>
        public int InteractableId { get; private set; } = InteractionQuery.NoTarget;

        /// <inheritdoc/>
        public int Frame => _doors.Ship.ShipId;

        /// <inheritdoc/>
        public Vector3 FramePoint => _usePoint;

        /// <inheritdoc/>
        public float Range => _range;

        /// <inheritdoc/>
        public float HoldSeconds => _door.IsOpen ? 0f : _openHoldSeconds;

        /// <inheritdoc/>
        public string Prompt => $"{(_door.IsOpen ? "Close" : "Open")} the {_doorName}";

        /// <summary>
        /// Notes where the buttons are.
        /// </summary>
        private void Awake()
        {
            if (_openButton != null)
                _openRest = _openButton.localPosition;
            if (_closeButton != null)
                _closeRest = _closeButton.localPosition;
        }

        /// <summary>
        /// Ties it to the ship's doors under an id that is the same on every peer.
        /// </summary>
        public void Bind(ShipDoors doors, int id)
        {
            _doors = doors;
            InteractableId = id;
        }

        /// <summary>
        /// Usable unless the door leads outside before the raid, or can't close because something
        /// is in the way.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            blockedReason = null;
            if (!_door.IsOpen && _doors.IsLocked(_door))
                blockedReason = "Locked until the raid starts";
            else if (_door.IsOpen && !_door.CanClose(SimClock.SimTick - 1))
                blockedReason = "Something is in the way";
            return blockedReason == null;
        }

        /// <summary>
        /// Opens the door, or closes it.
        /// </summary>
        public void OnUseServer(IInteractor user)
        {
            _doors.UseServer(_door);
        }

        /// <summary>
        /// Draws the buttons.
        /// </summary>
        private void LateUpdate()
        {
            if (!SimClock.IsReady || _openButton == null || _closeButton == null)
                return;
            double seconds = (SimClock.RenderTick - _door.LastOrderTick) * SimClock.TickDelta;
            bool pressed = _door.LastOrderTick > 0 && seconds < PressSeconds;
            _openButton.localPosition = _openRest + (pressed && _door.IsOpen ? _press : Vector3.zero);
            _closeButton.localPosition = _closeRest + (pressed && !_door.IsOpen ? _press : Vector3.zero);
        }

        /// <summary>
        /// Draws the use point, when selected.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            ShipRoot ship = GetComponentInParent<ShipRoot>();
            if (ship == null)
                return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(ship.transform.TransformPoint(_usePoint), 0.1f);
        }
    }
}
