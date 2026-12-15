using FishNet.Object;
using UnityEngine;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// The crew ship's start console: holding F on it starts the raid, once. Anyone in reach can
    /// use it.
    /// It is the interactable only; what players see is the HelmConsole prop on the ship. Sits next
    /// to <see cref="RaidState"/> in the raid scene and shares its NetworkObject, because ships
    /// themselves exist before networking.
    /// Replaces the temporary F6 key.
    /// </summary>
    [RequireComponent(typeof(RaidState))]
    public class StartConsole : NetworkBehaviour, IInteractable
    {
        /// <summary>
        /// The ship the console is on.
        /// </summary>
        [SerializeField]
        private ShipRoot _ship;

        /// <summary>
        /// The point players aim at, in ship-local space: just above the console's near edge,
        /// outside its collider.
        /// </summary>
        [SerializeField]
        private Vector3 _usePoint = new(0f, 1.05f, 12.65f);

        /// <summary>
        /// Furthest it can be used from, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _range = 2f;

        /// <summary>
        /// Seconds F must be held, so nobody starts the raid by accident.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _holdSeconds = 1f;

        /// <summary>
        /// The raid state on this object.
        /// </summary>
        private RaidState _raidState;

        /// <inheritdoc/>
        public int InteractableId => ObjectId;

        /// <inheritdoc/>
        public int Frame => _ship.ShipId;

        /// <inheritdoc/>
        public Vector3 FramePoint => _usePoint;

        /// <inheritdoc/>
        public float Range => _range;

        /// <inheritdoc/>
        public float HoldSeconds => _holdSeconds;

        /// <inheritdoc/>
        public string Prompt => "Start the raid";

        /// <summary>
        /// Finds the raid state.
        /// </summary>
        private void Awake()
        {
            _raidState = GetComponent<RaidState>();
        }

        /// <summary>
        /// Becomes usable, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            InteractableRegistry.Register(this);
        }

        /// <summary>
        /// Stops being usable.
        /// </summary>
        public override void OnStopNetwork()
        {
            InteractableRegistry.Unregister(this);
        }

        /// <summary>
        /// Usable until the raid has started.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            blockedReason = _raidState.IsRaidStarted ? "The raid has already started" : null;
            return blockedReason == null;
        }

        /// <summary>
        /// Starts the raid.
        /// </summary>
        public void OnUseServer(IInteractor user)
        {
            _raidState.StartRaid();
        }

        /// <summary>
        /// Draws the use point on the ship, in the editor.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            if (_ship == null)
                return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(_ship.transform.TransformPoint(_usePoint), 0.1f);
        }
    }
}
