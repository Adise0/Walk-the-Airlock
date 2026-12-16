using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using WTA.Bodies;
using WTA.Core;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Loot
{
    /// <summary>
    /// A wrench or a hack kit: on a player, or lying or flying around. It works like a
    /// <see cref="Crate"/>, without being secured or worth anything.
    /// Loose: the server simulates it and <see cref="LooseBodySync"/> shows it on clients; the
    /// client of whoever dropped or threw it simulates it too, so it leaves their hand at once. It
    /// bumps into everything, people included, except that one let go of inside someone, for lack
    /// of room, first has to come clear of them.
    /// On a player: the body is off, and the player draws it if it is in hand. The server keeps who
    /// has it in a SyncVar, which settles two players grabbing it at once.
    /// One prefab per kind, spawned by the Session layer's ToolSupply when someone takes one from a
    /// locker, straight into their hand.
    /// New in the slice.
    /// </summary>
    [RequireComponent(typeof(LooseBodySync))]
    public class Tool : NetworkBehaviour, ITool
    {
        /// <summary>
        /// Reused for finding people in the way. One is enough to know.
        /// </summary>
        private static readonly Collider[] _overlaps = new Collider[1];

        /// <summary>
        /// Every tool on this peer, oldest first.
        /// </summary>
        private static readonly List<Tool> _all = new();

        /// <summary>
        /// What it is.
        /// </summary>
        [SerializeField]
        private ToolKind _kind = ToolKind.Wrench;

        /// <summary>
        /// Its name in prompts.
        /// </summary>
        [SerializeField]
        private string _displayName = "wrench";

        /// <summary>
        /// The box it takes up, in metres. The visual must be centred in it.
        /// </summary>
        [SerializeField]
        private Vector3 _size = new(0.06f, 0.2f, 0.7f);

        /// <summary>
        /// Mass in kilograms. Far too light on purpose: a player's body weighs 1, so a real wrench
        /// would launch whoever it hits.
        /// </summary>
        [SerializeField, Min(0.05f)]
        private float _mass = 0.15f;

        /// <summary>
        /// How quickly it stops spinning.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _angularDamping = 0.05f;

        /// <summary>
        /// Furthest it can be picked up from, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _pickupRange = 2.5f;

        /// <summary>
        /// One in space further than this from every ship is gone for good, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _lostDistance = 300f;

        /// <summary>
        /// Where the grip is, from its centre in its own axes.
        /// </summary>
        [SerializeField]
        private Vector3 _grip;

        /// <summary>
        /// Where the owner sees the grip, from the eyes in view axes.
        /// </summary>
        [SerializeField]
        private Vector3 _viewPoint = new(0.36f, -0.4f, 0.65f);

        /// <summary>
        /// How the owner sees it turned, in degrees from pointing straight ahead.
        /// </summary>
        [SerializeField]
        private Vector3 _viewAngles = new(-50f, -12f, 0f);

        /// <summary>
        /// Where others see the grip, from the body's centre in body axes.
        /// </summary>
        [SerializeField]
        private Vector3 _bodyPoint = new(0.45f, 0.1f, 0.35f);

        /// <summary>
        /// How others see it turned, in degrees from pointing along the player's look.
        /// </summary>
        [SerializeField]
        private Vector3 _bodyAngles = new(-35f, 0f, 0f);

        /// <summary>
        /// Draws it; on the visual child.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// Who has it according to the server: an interactor id, or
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
        /// Who this peer shows it with, or null.
        /// </summary>
        private IInteractor _carrier;

        /// <summary>
        /// It was let go of and may still be inside someone, so people don't bump into it yet.
        /// </summary>
        private bool _isLeaving;

        /// <summary>
        /// Where it was when picked up, in its body's frame. Replays check the pick-up again after
        /// the body has been switched off, so they need the place kept.
        /// </summary>
        private Vector3 _pickupPoint;

        /// <summary>
        /// Server: who has it from the start.
        /// </summary>
        private int _startHolder = InteractionQuery.NoTarget;

        /// <inheritdoc cref="_all"/>
        public static IReadOnlyList<Tool> All => _all;

        /// <inheritdoc/>
        public ToolKind Kind => _kind;

        /// <inheritdoc/>
        public Vector3 Size => _size;

        /// <inheritdoc/>
        public Pose ViewHold => new(_viewPoint, Quaternion.Euler(_viewAngles));

        /// <inheritdoc/>
        public Pose BodyHold => new(_bodyPoint, Quaternion.Euler(_bodyAngles));

        /// <inheritdoc/>
        public bool IsCarried => _carrier != null || _holder.Value != InteractionQuery.NoTarget;

        /// <inheritdoc/>
        public int InteractableId => ObjectId;

        /// <inheritdoc/>
        public int Frame => _body.Frame;

        /// <inheritdoc/>
        public Vector3 FramePoint => IsCarried ? _pickupPoint : _body.Position;

        /// <inheritdoc/>
        public float Range => _pickupRange;

        /// <inheritdoc/>
        public float HoldSeconds => 0f;

        /// <inheritdoc/>
        public string Prompt => $"Pick up the {_displayName}";

        /// <summary>
        /// Says who has it from the start. Called on the server before it is spawned.
        /// </summary>
        public void SetStart(int holderId)
        {
            _startHolder = holderId;
        }

        /// <summary>
        /// Creates the body, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            _sync = GetComponent<LooseBodySync>();
            _body = CreateBody();
            _all.Add(this);
            InteractableRegistry.Register(this);
            TimeManager.OnTick += TimeManager_OnTick;
        }

        /// <summary>
        /// Gives it to its first holder, with the body off.
        /// </summary>
        public override void OnStartServer()
        {
            _holder.Value = _startHolder;
            _sync.Bind(_body, _view);
            SwitchOff();
        }

        /// <summary>
        /// Starts showing what the server sends. While someone has it, that is nothing.
        /// </summary>
        public override void OnStartClient()
        {
            if (!IsServerStarted)
                _sync.Bind(_body, _view);
        }

        /// <summary>
        /// Destroys the body.
        /// </summary>
        public override void OnStopNetwork()
        {
            TimeManager.OnTick -= TimeManager_OnTick;
            _all.Remove(this);
            InteractableRegistry.Unregister(this);
            _carrier = null;
            _sync.Unbind();
            _body?.Destroy();
            _body = null;
        }

        /// <summary>
        /// Usable for someone without one, unless someone else has it. One the server already gave
        /// to this user still counts: the owner replays the tick they picked it up in.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            blockedReason = null;
            if (context.HeldId != InteractionQuery.NoTarget)
                blockedReason = "Your hands are full";
            else if ((context.Tools & _kind) != 0)
                blockedReason = "You already have one";
            else if (_holder.Value != InteractionQuery.NoTarget && _holder.Value != context.UserId)
                blockedReason = "Someone else has it";
            return blockedReason == null;
        }

        /// <summary>
        /// Picks it up: from now on the user has it.
        /// </summary>
        public void OnUseServer(IInteractor user)
        {
            SwitchOff();
            _holder.Value = user.InteractorId;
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
            StartLeaving();
        }

        /// <inheritdoc/>
        public void LoseServer()
        {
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

        /// <inheritdoc/>
        public void ShowReleased(IInteractor carrier, int frame, Pose pose, Vector3 velocity)
        {
            if (_carrier != carrier)
                return;
            _carrier = null;
            _view.gameObject.SetActive(true);
            if (IsServerStarted)
                return;
            _sync.Resume(frame, pose, velocity);
            StartLeaving();
        }

        /// <inheritdoc/>
        public void DrawCarried(IInteractor carrier, Vector3 position, Quaternion rotation)
        {
            if (_carrier != carrier)
                return;
            _view.gameObject.SetActive(true);
            _view.transform.SetPositionAndRotation(position - rotation * _grip, rotation);
        }

        /// <inheritdoc/>
        public void HideCarried(IInteractor carrier)
        {
            if (_carrier == carrier)
                _view.gameObject.SetActive(false);
        }

        /// <summary>
        /// Remembers where it was, then switches its body off.
        /// </summary>
        private void SwitchOff()
        {
            _pickupPoint = _body.Position;
            _sync.Suspend();
        }

        /// <summary>
        /// Lets people through it until it is clear of them, which is usually right away.
        /// </summary>
        private void StartLeaving()
        {
            _isLeaving = true;
            BodyLayers.SetPassable(_body.Body, true);
            StepLeaving();
        }

        /// <summary>
        /// Makes it solid to people once it touches none.
        /// </summary>
        private void StepLeaving()
        {
            Rigidbody body = _body.Body;
            if (!_isLeaving || _body.Scene.OverlapBox(body.position, _size * 0.5f, _overlaps, body.rotation, BodyLayers.PeopleMask, QueryTriggerInteraction.Ignore) > 0)
                return;
            _isLeaving = false;
            BodyLayers.SetPassable(body, false);
        }

        /// <summary>
        /// Builds the body: a solid box with no built-in gravity (ships apply their own). On clients
        /// it starts kinematic, so nothing moves it except the sync.
        /// </summary>
        private FrameBody CreateBody()
        {
            FrameBody body = new($"{name}_{ObjectId}_Body", gameObject.scene);
            BoxCollider box = body.Body.gameObject.AddComponent<BoxCollider>();
            box.size = _size;
            Rigidbody rigidbody = body.Body;
            rigidbody.mass = _mass;
            rigidbody.useGravity = false;
            rigidbody.linearDamping = 0f;
            rigidbody.angularDamping = _angularDamping;
            rigidbody.interpolation = RigidbodyInterpolation.None;
            rigidbody.isKinematic = !IsServerStarted;
            rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            return body;
        }

        /// <summary>
        /// One tick, before physics, while nobody has it. Every peer checks whether it has come
        /// clear of people; the server also moves it. Uses the previous tick's ship poses, since the
        /// body still holds that tick's result.
        /// </summary>
        private void TimeManager_OnTick()
        {
            if (_carrier == null)
                StepLeaving();
            if (!IsServerStarted || !SimClock.IsReady || _holder.Value != InteractionQuery.NoTarget)
                return;
            long previousTick = SimClock.SimTick - 1;
            _body.UpdateFrame(previousTick);
            if (_body.Ship == null && ShipRegistry.TryGetNearest(_body.Position, previousTick, out _, out float distance) && distance > _lostDistance)
                LoseServer();
            else
                _body.ApplySurroundings(previousTick);
        }
    }
}
