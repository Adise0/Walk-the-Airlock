using System;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using WTA.Core;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// A panel that opens a ship door once hacked: hold F on it long enough. The door stays open
    /// and the panel is done. For now the hack is only the hold; a minigame could replace it
    /// without touching the door.
    /// It owns the networked part of both: the tick the door starts opening, which it passes to
    /// the <see cref="ShipDoor"/> on every peer, late joiners included.
    /// It is the interactable only; what players see is the panel on the ship. A scene
    /// NetworkObject in the raid scene, like <see cref="HelmConsole"/>, because ships themselves
    /// exist before networking.
    /// Replaces the spec's breach panel.
    /// </summary>
    public class HackPanel : NetworkBehaviour, IInteractable
    {
        /// <summary>
        /// Server: raised when someone hacks a panel, with their id.
        /// </summary>
        public static event Action<int> HackedServer;

        /// <summary>
        /// The ship the panel is on.
        /// </summary>
        [SerializeField]
        private ShipRoot _ship;

        /// <summary>
        /// The door it opens.
        /// </summary>
        [SerializeField]
        private ShipDoor _door;

        /// <summary>
        /// The point players aim at: a marker on the ship, just in front of the panel and outside
        /// its collider.
        /// </summary>
        [SerializeField]
        private Transform _usePoint;

        /// <summary>
        /// The panel's light.
        /// </summary>
        [SerializeField]
        private Renderer _light;

        /// <summary>
        /// The light's material once hacked. Until then it keeps the one it has.
        /// </summary>
        [SerializeField]
        private Material _hackedMaterial;

        /// <summary>
        /// Furthest it can be used from, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _range = 2f;

        /// <summary>
        /// Seconds F must be held to hack it.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _hackSeconds = 4f;

        /// <summary>
        /// Seconds between the hack and the door starting to move. Gives every client time to
        /// learn the tick first, so no one sees the door jump. ASSUMPTION: half a second.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _openDelay = 0.5f;

        /// <summary>
        /// Server tick at which the door starts opening, or <see cref="ShipDoor.NeverOpens"/>.
        /// </summary>
        private readonly SyncVar<long> _openTick = new(ShipDoor.NeverOpens);

        /// <summary>
        /// The use point in ship-local space.
        /// </summary>
        private Vector3 _framePoint;

        /// <summary>
        /// The light's material while the door is locked.
        /// </summary>
        private Material _lockedMaterial;

        /// <summary>
        /// True once someone has hacked it.
        /// </summary>
        public bool IsHacked => _openTick.Value != ShipDoor.NeverOpens;

        /// <inheritdoc/>
        public int InteractableId => ObjectId;

        /// <inheritdoc/>
        public int Frame => _ship.ShipId;

        /// <inheritdoc/>
        public Vector3 FramePoint => _framePoint;

        /// <inheritdoc/>
        public float Range => _range;

        /// <inheritdoc/>
        public float HoldSeconds => _hackSeconds;

        /// <inheritdoc/>
        public string Prompt => "Hack the door";

        /// <summary>
        /// Works out the use point and listens to the SyncVar.
        /// </summary>
        private void Awake()
        {
            _framePoint = _ship.transform.InverseTransformPoint(_usePoint.position);
            _lockedMaterial = _light.sharedMaterial;
            _openTick.OnChange += OpenTick_OnChange;
        }

        /// <summary>
        /// Stops listening to the SyncVar.
        /// </summary>
        private void OnDestroy()
        {
            _openTick.OnChange -= OpenTick_OnChange;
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
        /// Usable until hacked.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            blockedReason = IsHacked ? "Already hacked" : null;
            return blockedReason == null;
        }

        /// <summary>
        /// The hack is done: sets the tick the door starts opening.
        /// </summary>
        public void OnUseServer(IInteractor user)
        {
            if (IsHacked)
                return;
            _openTick.Value = SimClock.SimTick + (long)Math.Ceiling(_openDelay / SimClock.TickDelta);
            HackedServer?.Invoke(user.InteractorId);
        }

        /// <summary>
        /// Server: shuts and locks the door again, for a new raid.
        /// </summary>
        public void LockServer()
        {
            _openTick.Value = ShipDoor.NeverOpens;
        }

        /// <summary>
        /// Passes the tick to the door and turns the light. Runs on the server when it sets the
        /// value and on clients when it arrives, including for late joiners.
        /// </summary>
        private void OpenTick_OnChange(long previous, long next, bool asServer)
        {
            _door.SetOpenTick(next);
            _light.sharedMaterial = next == ShipDoor.NeverOpens ? _lockedMaterial : _hackedMaterial;
        }
    }
}
