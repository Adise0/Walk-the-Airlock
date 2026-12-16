using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using WTA.Bodies;
using WTA.Combat;
using WTA.Core;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Loot
{
    /// <summary>
    /// A cargo crate: loose, carried or secured. It owns the crate's <see cref="FrameBody"/> and its value.
    /// Loose: only the server simulates it. Each tick the body changes frame if it crossed a ship's edge,
    /// then takes the ship's gravity and felt motion; in space nothing acts on it, so it drifts on.
    /// Clients have a kinematic copy that <see cref="LooseBodySync"/> moves, slightly late. Only a
    /// crate that a client saw thrown or shot is simulated there too, until it lies still.
    /// Carried: the body is off and the crate has no physics; the carrier draws it. The server
    /// keeps who has it in a SyncVar, which settles two players grabbing it at once. Clients show
    /// it in the hands of whoever their own simulation says has it, which is sooner.
    /// Secured: stuck to the crew ship's hull where a player put it. It is solid but nothing moves
    /// it, and only now does its value count (<see cref="GetSecured"/>). Its place is a SyncVar, so
    /// late joiners get it too. Holding F on it takes it back into the hands.
    /// On the crate prefab, spawned by <see cref="CrateSpawner"/>.
    /// New in the slice: the PoC had no cargo.
    /// </summary>
    [RequireComponent(typeof(LooseBodySync))]
    public class Crate : NetworkBehaviour, ICarryable, IShootable
    {
        /// <summary>
        /// Every crate on this peer.
        /// </summary>
        private static readonly List<Crate> _all = new();

        /// <summary>
        /// Crate numbers.
        /// </summary>
        [SerializeField]
        private CrateConfig _config;

        /// <summary>
        /// Draws the crate; on the visual child.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// What the crate is worth, rolled by the server when it spawns.
        /// </summary>
        private readonly SyncVar<int> _value = new();

        /// <summary>
        /// Who carries it according to the server: an interactor id, or
        /// <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        private readonly SyncVar<int> _holder = new(InteractionQuery.NoTarget);

        /// <summary>
        /// The physics body.
        /// </summary>
        private FrameBody _body;

        /// <summary>
        /// Sends the body to clients and shows it there.
        /// </summary>
        private LooseBodySync _sync;

        /// <summary>
        /// Where the server has it secured, if it does.
        /// </summary>
        private readonly SyncVar<SecuredPlace> _secured = new();

        /// <summary>
        /// Who this peer shows it carried by, or null.
        /// </summary>
        private IInteractor _carrier;

        /// <summary>
        /// Where it was when picked up, in its body's frame. Replays check the pick-up again after
        /// the body has been switched off, so they need the place kept.
        /// </summary>
        private Vector3 _pickupPoint;

        /// <summary>
        /// It was secured when picked up, so picking it up took a hold. Kept for replays, like
        /// <see cref="_pickupPoint"/>.
        /// </summary>
        private bool _pickupWasSecured;

        /// <summary>
        /// Server: raised when someone picks up a crate.
        /// </summary>
        public static event System.Action TakenServer;

        /// <summary>
        /// Server: raised when a crate is lost in space, carried or loose.
        /// </summary>
        public static event System.Action LostServer;

        /// <summary>
        /// Server: id of the player who secured it last.
        /// </summary>
        public int SecuredBy { get; private set; } = InteractionQuery.NoTarget;

        /// <summary>
        /// Server: the frame the crate starts in.
        /// </summary>
        private int _startFrame = FrameMath.World;

        /// <summary>
        /// Server: where the middle of its underside starts, in that frame.
        /// </summary>
        private Pose _start = Pose.identity;

        /// <inheritdoc cref="_all"/>
        public static IReadOnlyList<Crate> All => _all;

        /// <inheritdoc cref="_value"/>
        public int Value => _value.Value;

        /// <inheritdoc cref="_body"/>
        public FrameBody Body => _body;

        /// <inheritdoc/>
        public float Size => _config.Size;

        /// <inheritdoc/>
        public float SecureReach => _config.SecureReach;

        /// <inheritdoc/>
        public float SecureSeconds => _config.SecureSeconds;

        /// <summary>
        /// True if, as far as this peer knows, it is secured to a ship.
        /// </summary>
        public bool IsSecured => _sync != null && _sync.IsFixed;

        /// <inheritdoc/>
        public bool IsCarried => _carrier != null || _holder.Value != InteractionQuery.NoTarget;

        /// <inheritdoc/>
        public int InteractableId => ObjectId;

        /// <inheritdoc/>
        public int Frame => _body.Frame;

        /// <inheritdoc/>
        public Vector3 FramePoint => IsCarried ? _pickupPoint : _body.Position;

        /// <inheritdoc/>
        public float Range => _config.PickupRange;

        /// <summary>
        /// A loose crate is picked up on the press; a secured one takes a hold to free.
        /// </summary>
        public float HoldSeconds => (IsCarried ? _pickupWasSecured : IsSecured) ? _config.SecureSeconds : 0f;

        /// <inheritdoc/>
        public string Prompt => IsSecured ? $"Free crate ({Value})" : $"Pick up crate ({Value})";

        /// <summary>
        /// How many crates are secured on this peer, and what they are worth together: the crew's
        /// haul.
        /// </summary>
        public static void GetSecured(out int count, out int value)
        {
            count = 0;
            value = 0;
            foreach (Crate crate in _all)
            {
                if (!crate.IsSecured)
                    continue;
                count++;
                value += crate.Value;
            }
        }

        /// <summary>
        /// Listens for the server securing or freeing it.
        /// </summary>
        private void Awake()
        {
            _secured.OnChange += Secured_OnChange;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        private void OnDestroy()
        {
            _secured.OnChange -= Secured_OnChange;
        }

        /// <summary>
        /// Sets where the crate starts: a frame, and the middle of its underside in that frame.
        /// Called on the server before the crate is spawned.
        /// </summary>
        public void SetStart(int frame, Pose start)
        {
            _startFrame = frame;
            _start = start;
        }

        /// <summary>
        /// Creates the body, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            _sync = GetComponent<LooseBodySync>();
            _body = CreateBody();
            _view.transform.localScale = Vector3.one * _config.Size;
            _all.Add(this);
            InteractableRegistry.Register(this);
            ShootableRegistry.Register(_body.Body, this);
        }

        /// <summary>
        /// Rolls the value, puts the crate at its start and begins simulating it.
        /// </summary>
        public override void OnStartServer()
        {
            _value.Value = Random.Range(_config.MinValue, _config.MaxValue + 1);
            _body.SetFrame(_startFrame);
            _body.Place(_start.position + _start.rotation * Vector3.up * (_config.Size * 0.5f), _start.rotation, Vector3.zero);
            _sync.Bind(_body, _view);
            TimeManager.OnTick += TimeManager_OnTick;
        }

        /// <summary>
        /// Starts showing what the server sends, or the place it is already secured at.
        /// </summary>
        public override void OnStartClient()
        {
            if (IsServerStarted)
                return;
            _sync.Bind(_body, _view);
            ShowSecuredPlace();
        }

        /// <summary>
        /// Stops simulating.
        /// </summary>
        public override void OnStopServer()
        {
            TimeManager.OnTick -= TimeManager_OnTick;
        }

        /// <summary>
        /// Destroys the body.
        /// </summary>
        public override void OnStopNetwork()
        {
            _all.Remove(this);
            InteractableRegistry.Unregister(this);
            if (_body != null)
                ShootableRegistry.Unregister(_body.Body);
            _carrier = null;
            _sync.Unbind();
            _body?.Destroy();
            _body = null;
        }

        /// <summary>
        /// Usable with empty hands, unless someone else has it. A crate the server already gave to
        /// this user still counts as usable: the owner replays the tick they picked it up in.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            blockedReason = null;
            if (context.HeldId != InteractionQuery.NoTarget)
                blockedReason = "Your hands are full";
            else if (_holder.Value != InteractionQuery.NoTarget && _holder.Value != context.UserId)
                blockedReason = "Someone else has it";
            return blockedReason == null;
        }

        /// <summary>
        /// Picks it up, freeing it if it was secured: from now on the user has it.
        /// </summary>
        public void OnUseServer(IInteractor user)
        {
            SwitchOff();
            _secured.Value = default;
            _holder.Value = user.InteractorId;
            TakenServer?.Invoke();
        }

        /// <inheritdoc/>
        public bool Owns(Collider collider)
        {
            return collider.attachedRigidbody == _body.Body;
        }

        /// <inheritdoc/>
        public void ReleaseServer(int frame, Pose pose, Vector3 velocity)
        {
            _holder.Value = InteractionQuery.NoTarget;
            _sync.Resume(frame, pose, velocity);
        }

        /// <inheritdoc/>
        public void SecureServer(int ship, Pose pose)
        {
            SecuredBy = _holder.Value;
            _holder.Value = InteractionQuery.NoTarget;
            _secured.Value = new SecuredPlace
            {
                IsSecured = true,
                Ship = ship,
                Position = pose.position,
                Rotation = pose.rotation,
            };
            _sync.Fix(ship, pose);
        }

        /// <inheritdoc/>
        public void LoseServer()
        {
            LostServer?.Invoke();
            Despawn();
        }

        /// <inheritdoc/>
        public void ShowCarried(IInteractor carrier)
        {
            if (_carrier != null)
                return;
            if (!IsServerStarted)
                SwitchOff();
            _carrier = carrier;
        }

        /// <summary>
        /// Shows it as let go by this carrier. If the server already says it is secured, it goes
        /// there instead: other players' clients only learn that the hands are empty, not why.
        /// </summary>
        public void ShowReleased(IInteractor carrier, int frame, Pose pose, Vector3 velocity)
        {
            if (_carrier != carrier)
                return;
            _carrier = null;
            if (IsServerStarted)
                return;
            if (_secured.Value.IsSecured)
                ShowSecuredPlace();
            else
                _sync.Resume(frame, pose, velocity);
        }

        /// <inheritdoc/>
        public void ShowSecured(IInteractor carrier, int ship, Pose pose)
        {
            if (_carrier != carrier)
                return;
            _carrier = null;
            if (!IsServerStarted)
                _sync.Fix(ship, pose);
        }

        /// <inheritdoc/>
        public void DrawCarried(IInteractor carrier, Vector3 position, Quaternion rotation)
        {
            if (_carrier == carrier)
                _view.transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>
        /// A shot knocks a loose crate away and sets it spinning. A secured one doesn't budge.
        /// </summary>
        public void OnShotServer(in Shot shot, in ShotHit hit)
        {
            if (IsSecured)
                return;
            Knock(shot, hit);
        }

        /// <summary>
        /// The same knock at once on the shooter's client, which simulates the crate from here on.
        /// </summary>
        public void ShowShot(in Shot shot, in ShotHit hit)
        {
            if (IsSecured || IsCarried || hit.Frame != _body.Frame)
                return;
            if (_sync.Predict())
                Knock(shot, hit);
        }

        /// <summary>
        /// Pushes the body where the shot hit it.
        /// </summary>
        private void Knock(in Shot shot, in ShotHit hit)
        {
            Vector3 point = _body.Ship == null ? hit.Point : _body.Ship.Proxy.ToProxy(hit.Point);
            _body.Body.AddForceAtPosition(hit.Direction * shot.Impulse, point, ForceMode.Impulse);
        }

        /// <summary>
        /// Remembers how the crate was, then switches its body off for carrying.
        /// </summary>
        private void SwitchOff()
        {
            _pickupPoint = _body.Position;
            _pickupWasSecured = IsSecured;
            _sync.Suspend();
        }

        /// <summary>
        /// Client: follows the server's word on being secured. While this peer shows it in
        /// someone's hands, nothing changes until those hands let go.
        /// </summary>
        private void Secured_OnChange(SecuredPlace previous, SecuredPlace next, bool asServer)
        {
            if (asServer || IsServerStarted || _carrier != null || _sync == null)
                return;
            if (next.IsSecured)
                ShowSecuredPlace();
            else
                _sync.Unfix();
        }

        /// <summary>
        /// Client: puts it where the server has it secured, if it does.
        /// </summary>
        private void ShowSecuredPlace()
        {
            SecuredPlace place = _secured.Value;
            if (place.IsSecured)
                _sync.Fix(place.Ship, new Pose(place.Position, place.Rotation));
        }

        /// <summary>
        /// Builds the body: a solid cube with no built-in gravity (ships apply their own). On
        /// clients it starts kinematic, so it blocks players but nothing moves it except the sync.
        /// </summary>
        private FrameBody CreateBody()
        {
            FrameBody body = new($"{name}_{ObjectId}_Body", gameObject.scene);
            BoxCollider box = body.Body.gameObject.AddComponent<BoxCollider>();
            box.size = Vector3.one * _config.Size;
            Rigidbody rigidbody = body.Body;
            rigidbody.mass = _config.Mass;
            rigidbody.useGravity = false;
            rigidbody.linearDamping = 0f;
            rigidbody.angularDamping = _config.AngularDamping;
            rigidbody.interpolation = RigidbodyInterpolation.None;
            rigidbody.isKinematic = !IsServerStarted;
            rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            return body;
        }

        /// <summary>
        /// Server: one tick, before physics. Uses the previous tick's ship poses, since the body
        /// still holds that tick's result. Nothing to do while carried
        /// or secured.
        /// </summary>
        private void TimeManager_OnTick()
        {
            if (!SimClock.IsReady || IsSecured || _holder.Value != InteractionQuery.NoTarget)
                return;
            long previousTick = SimClock.SimTick - 1;
            _body.UpdateFrame(previousTick);
            if (IsLost(previousTick))
            {
                LoseServer();
                return;
            }
            _body.ApplySurroundings(previousTick);
        }

        /// <summary>
        /// True if the crate, in the world frame, is further than the lost distance from every
        /// ship.
        /// </summary>
        private bool IsLost(long tick)
        {
            return _body.Ship == null && ShipRegistry.TryGetNearest(_body.Position, tick, out _, out float distance) && distance > _config.LostDistance;
        }
    }
}
