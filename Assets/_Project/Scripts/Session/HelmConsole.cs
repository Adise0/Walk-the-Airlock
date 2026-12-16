using FishNet.Object;
using UnityEngine;
using WTA.Interaction;
using WTA.Loot;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// The crew ship's helm console. Holding F on it starts the raid; from then on, holding F
    /// longer sells the secured crates and ends the raid. Anyone in reach can use it.
    /// It is the interactable only; what players see is the console prop on the ship. Sits next
    /// to <see cref="RaidState"/> in the raid scene and shares its NetworkObject, because ships
    /// themselves exist before networking.
    /// Replaces the temporary F6 key and the spec's separate sell console.
    /// </summary>
    [RequireComponent(typeof(RaidState), typeof(RaidFeed))]
    public class HelmConsole : NetworkBehaviour, INoticeable
    {
        /// <summary>
        /// The ship the console is on.
        /// </summary>
        [SerializeField]
        private ShipRoot _ship;

        /// <summary>
        /// Where players aim: an object in the ship, just above the console and outside its collider.
        /// Move it to move the dot.
        /// </summary>
        [SerializeField]
        private Transform _aimPoint;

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

        /// <summary>
        /// Seconds F must be held, so nobody starts the raid by accident.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _holdSeconds = 1f;

        /// <summary>
        /// Seconds F must be held to sell. Longer, because it ends the raid for everyone.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _sellSeconds = 3f;

        /// <summary>
        /// The raid state on this object.
        /// </summary>
        private RaidState _raidState;

        /// <summary>
        /// Tells the crew who started the raid.
        /// </summary>
        private RaidFeed _feed;

        /// <inheritdoc/>
        public int InteractableId => ObjectId;

        /// <inheritdoc/>
        public int Frame => _ship.ShipId;

        /// <inheritdoc/>
        public Vector3 FramePoint { get; private set; }

        /// <inheritdoc/>
        public float Range => _range;

        /// <inheritdoc/>
        public float NoticeRange => _noticeRange;

        /// <inheritdoc/>
        public float HoldSeconds => _raidState.IsRaidStartedAtTick ? _sellSeconds : _holdSeconds;

        /// <summary>
        /// What F does now. When selling, with what the crew has secured so far.
        /// </summary>
        public string Prompt
        {
            get
            {
                if (!_raidState.IsRaidStartedAtTick)
                    return "Start the raid";
                Crate.GetSecured(out int count, out int value);
                return $"Sell goods and end the raid ({count} crates, {value} cr)";
            }
        }

        /// <summary>
        /// Finds the raid state and the feed, and where the aim point is on the ship.
        /// </summary>
        private void Awake()
        {
            _raidState = GetComponent<RaidState>();
            _feed = GetComponent<RaidFeed>();
            FramePoint = _ship.transform.InverseTransformPoint(_aimPoint.position);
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
        /// Usable until the raid is over, except while it is starting: that breaks off the hold of
        /// anyone else who was starting it too, so it doesn't count toward selling.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            blockedReason = _raidState.IsOver ? "The raid is over" : _raidState.IsRaidStarting ? "The raid is starting" : null;
            return blockedReason == null;
        }

        /// <summary>
        /// Starts the raid, or ends it if it is running. If two players start it in the same tick,
        /// the second does nothing.
        /// </summary>
        public void OnUseServer(IInteractor user)
        {
            if (_raidState.IsRaidStartedAtTick)
            {
                _raidState.EndRaid(user.InteractorId);
                return;
            }
            if (_raidState.IsRaidStarted)
                return;
            _raidState.StartRaid();
            _feed.Announce($"{CrewAuthenticator.NameOf(user.InteractorId)} started the raid");
        }

        /// <summary>
        /// Draws the use point on the ship, in the editor.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            if (_aimPoint == null)
                return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(_aimPoint.position, 0.1f);
        }
    }
}
