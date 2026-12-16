using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using WTA.Bodies;
using WTA.Combat;
using WTA.Core;
using WTA.Ships;

namespace WTA.Hauler
{
    /// <summary>
    /// A guard of the hauler. It owns the guard's <see cref="FrameBody"/>, health and mind. Only
    /// the server runs any of that; clients get the body through <see cref="LooseBodySync"/>, like
    /// a crate, and the mood through a SyncVar that colours the visor.
    /// Mind: it stands at its post until it notices a player: by seeing one near enough, by being
    /// shot, or by hearing one open a door nearby. Then it follows them anywhere on the
    /// ship, inside or out (<see cref="GuardNavigator"/> finds the way, <see cref="GuardMotor"/>
    /// walks it) and shoots at them once near enough (<see cref="GuardRifle"/>). It gives up when
    /// they die, get too far away, or stay out of sight too long, and walks back. It never leaves
    /// the ship.
    /// Being shot: the server tests shots against where the shooter saw the guard
    /// (<see cref="IRewindable"/>), so it keeps the last second of poses.
    /// Dead: the body stops being steered and falls over as a loose body, for good. Shots still
    /// push it, but people walk through it.
    /// On the guard prefab, spawned by <see cref="GuardSpawner"/>.
    /// Replaces the spec's GuardBrain, which patrolled and shoved.
    /// </summary>
    [RequireComponent(typeof(LooseBodySync), typeof(GuardRifle))]
    public class Guard : NetworkBehaviour, IShootable, IRewindable
    {
        /// <summary>
        /// Ticks between two looks around and route checks, about a fifth of a second.
        /// </summary>
        private const int ThinkInterval = 6;

        /// <summary>
        /// How close to a door a player must be to have opened it, in metres. Panels outside are a
        /// little way from theirs.
        /// </summary>
        private const float DoorReach = 4f;

        /// <summary>
        /// How close to its post a guard stops, in metres.
        /// </summary>
        private const float PostReach = 0.4f;

        /// <summary>
        /// How much spin a dead guard's body loses per second, so it doesn't roll forever.
        /// </summary>
        private const float DeadAngularDamping = 1.5f;

        /// <summary>
        /// Server: every guard on the ship.
        /// </summary>
        private static readonly List<Guard> _guards = new();

        /// <summary>
        /// Guard numbers.
        /// </summary>
        [SerializeField]
        private GuardConfig _config;

        /// <summary>
        /// Draws the guard; on the visual child.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// The visor, which shows the mood.
        /// </summary>
        [SerializeField]
        private Renderer _visor;

        /// <summary>
        /// The visor's material for each <see cref="GuardMood"/>, in order.
        /// </summary>
        [SerializeField]
        private Material[] _moodMaterials;

        /// <summary>
        /// What the guard is up to.
        /// </summary>
        private readonly SyncVar<GuardMood> _mood = new(GuardMood.Calm);

        /// <summary>
        /// Server: the last second of poses.
        /// </summary>
        private readonly BodyHistory _history = new();

        /// <summary>
        /// The physics body.
        /// </summary>
        private FrameBody _body;

        /// <summary>
        /// Sends the body to clients and shows it there.
        /// </summary>
        private LooseBodySync _sync;

        /// <summary>
        /// Its weapon.
        /// </summary>
        private GuardRifle _rifle;

        /// <summary>
        /// Server: the ship it guards.
        /// </summary>
        private ShipRoot _ship;

        /// <summary>
        /// Server: where its feet are when at its post, ship-local.
        /// </summary>
        private Pose _post;

        /// <summary>
        /// Server: the ship's doors.
        /// </summary>
        private ShipDoor[] _doors;

        /// <summary>
        /// Server: the tick it last listened for doors.
        /// </summary>
        private long _listenedTick;

        /// <summary>
        /// Server: the ways around the ship.
        /// </summary>
        private GuardRoutes _routes;

        /// <summary>
        /// Server: finds its way.
        /// </summary>
        private GuardNavigator _navigator;

        /// <summary>
        /// Server: moves it.
        /// </summary>
        private GuardMotor _motor;

        /// <summary>
        /// Server: health left.
        /// </summary>
        private Health _health;

        /// <summary>
        /// Server: who it is after, or null.
        /// </summary>
        private ITarget _target;

        /// <summary>
        /// Server: the last tick it saw or otherwise noticed them.
        /// </summary>
        private long _lastNoticedTick;

        /// <summary>
        /// Server: it sees them right now.
        /// </summary>
        private bool _seesTarget;

        /// <summary>
        /// Server: where it is walking to, ship-local, or null to stand.
        /// </summary>
        private Vector3? _nextPoint;

        /// <summary>
        /// Server: ticks until it thinks again.
        /// </summary>
        private int _thinkIn;

        /// <summary>
        /// Server: raised once, when it is killed, with the killer's id.
        /// </summary>
        public event Action<int> Killed;

        /// <inheritdoc/>
        Rigidbody IRewindable.Body => _body.Body;

        /// <inheritdoc/>
        public float Radius => _config.Radius;

        /// <inheritdoc/>
        public float Height => _config.Height;

        /// <summary>
        /// Where its middle is when at its post, ship-local.
        /// </summary>
        private Vector3 PostCentre => _post.position + _post.rotation * Vector3.up * (_config.Height * 0.5f);

        /// <summary>
        /// Listens for the mood.
        /// </summary>
        private void Awake()
        {
            _mood.OnChange += Mood_OnChange;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        private void OnDestroy()
        {
            _mood.OnChange -= Mood_OnChange;
        }

        /// <summary>
        /// Server: every guard on the ship, dead ones included. Automatic doors open for them.
        /// </summary>
        public static IReadOnlyList<Guard> All => _guards;

        /// <summary>
        /// Server: the guard's body.
        /// </summary>
        public FrameBody Body => _body;

        /// <summary>
        /// Server: true once it was killed.
        /// </summary>
        public bool IsDead => _health.IsDead;

        /// <summary>
        /// Sets the ship it guards, where its feet stand there, and the ways around it. Called on the server before the
        /// guard is spawned.
        /// </summary>
        public void SetPost(ShipRoot ship, Pose post, GuardRoutes routes)
        {
            _routes = routes;
            _ship = ship;
            _post = post;
        }

        /// <summary>
        /// Creates the body, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            _sync = GetComponent<LooseBodySync>();
            _rifle = GetComponent<GuardRifle>();
            _body = CreateBody();
            if (_mood.Value == GuardMood.Dead)
                BodyLayers.SetPassable(_body.Body, true);
            ShootableRegistry.Register(_body.Body, this);
        }

        /// <summary>
        /// Puts the guard at its post and starts running it.
        /// </summary>
        public override void OnStartServer()
        {
            _health = Health.Full(_config.Health);
            _doors = _ship.GetComponentsInChildren<ShipDoor>();
            _navigator = new GuardNavigator(_routes);
            _motor = new GuardMotor(_ship, _config);
            _thinkIn = ObjectId % ThinkInterval;
            _body.SetFrame(_ship.ShipId);
            _body.Place(PostCentre, _post.rotation, Vector3.zero);
            _sync.Bind(_body, _view);
            RewindRegistry.Register(this);
            _guards.Add(this);
            TimeManager.OnTick += TimeManager_OnTick;
            TimeManager.OnPostTick += TimeManager_OnPostTick;
        }

        /// <summary>
        /// Starts showing what the server sends.
        /// </summary>
        public override void OnStartClient()
        {
            if (!IsServerStarted)
                _sync.Bind(_body, _view);
        }

        /// <summary>
        /// Stops running it.
        /// </summary>
        public override void OnStopServer()
        {
            _guards.Remove(this);
            TimeManager.OnTick -= TimeManager_OnTick;
            TimeManager.OnPostTick -= TimeManager_OnPostTick;
            if (_body != null)
                RewindRegistry.Unregister(_body.Body);
        }

        /// <summary>
        /// Destroys the body.
        /// </summary>
        public override void OnStopNetwork()
        {
            if (_body != null)
                ShootableRegistry.Unregister(_body.Body);
            _sync.Unbind();
            _body?.Destroy();
            _body = null;
        }

        /// <inheritdoc/>
        public bool TryGetPast(double tick, out BodySnapshot past)
        {
            return _history.TryGet(tick, out past);
        }

        /// <summary>
        /// Takes a shot and goes after whoever fired it. The last one kills, and pushes the body
        /// over; so does any after that.
        /// </summary>
        public void OnShotServer(in Shot shot, in ShotHit hit)
        {
            if (!_health.IsDead)
            {
                _health.Hurt(shot.Damage, _config.Health);
                if (TargetRegistry.TryGet(shot.ShooterId, out ITarget shooter) && shooter.CanBeTargeted)
                    Notice(shooter);
                if (!_health.IsDead)
                    return;
                Die();
                Killed?.Invoke(shot.ShooterId);
            }
            if (hit.Frame != _body.Frame)
                return;
            Vector3 point = _body.Ship == null ? hit.Point : _body.Ship.Proxy.ToProxy(hit.Point);
            _body.Body.AddForceAtPosition(hit.Direction * shot.Impulse, point, ForceMode.Impulse);
        }

        /// <summary>
        /// Nothing to show early: whether a guard is hurt is the server's word.
        /// </summary>
        public void ShowShot(in Shot shot, in ShotHit hit) { }

        /// <summary>
        /// Builds the body: an upright capsule without friction, steered by the motor. On clients
        /// it's kinematic, so it blocks players but only the sync moves it.
        /// </summary>
        private FrameBody CreateBody()
        {
            FrameBody body = new($"{name}_{ObjectId}_Body", gameObject.scene);
            body.Body.gameObject.layer = BodyLayers.People;
            CapsuleCollider capsule = body.Body.gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = _config.Radius;
            capsule.height = _config.Height;
            capsule.sharedMaterial = new PhysicsMaterial("Guard")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
            };
            Rigidbody rigidbody = body.Body;
            rigidbody.mass = _config.Mass;
            rigidbody.useGravity = false;
            rigidbody.freezeRotation = true;
            rigidbody.linearDamping = 0f;
            rigidbody.angularDamping = DeadAngularDamping;
            rigidbody.interpolation = RigidbodyInterpolation.None;
            rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rigidbody.isKinematic = !IsServerStarted;
            return body;
        }

        /// <summary>
        /// Lets go of the body: from now on it can tip over, and has friction.
        /// </summary>
        private void Die()
        {
            _target = null;
            _rifle.Lower();
            _mood.Value = GuardMood.Dead;
            _body.Body.freezeRotation = false;
            _body.Body.GetComponent<Collider>().sharedMaterial = null;
        }

        /// <summary>
        /// Server: one tick, before physics. Uses the previous tick's ship poses, since the body
        /// still holds that tick's result.
        /// </summary>
        private void TimeManager_OnTick()
        {
            if (!SimClock.IsReady || !_ship.Pose.IsReady)
                return;
            long previousTick = SimClock.SimTick - 1;
            _body.UpdateFrame(previousTick);
            if (_health.IsDead)
            {
                StepDead(previousTick);
                return;
            }
            if (PlayStop.IsStopped)
            {
                _rifle.Lower();
                _motor.Step(_body, null, GetLookPoint(previousTick), previousTick, (float)TimeManager.TickDelta);
                return;
            }
            if (--_thinkIn <= 0)
            {
                _thinkIn = ThinkInterval;
                Think(previousTick);
            }
            float delta = (float)TimeManager.TickDelta;
            _rifle.Step(_body, _ship, GetShootPoint(previousTick), previousTick, delta);
            _motor.Step(_body, _rifle.IsAiming ? null : _nextPoint, GetLookPoint(previousTick), previousTick, delta);
        }

        /// <summary>
        /// Server: where to shoot, ship-local, or null if nobody is in sight and near enough.
        /// </summary>
        private Vector3? GetShootPoint(long tick)
        {
            if (_target == null || !_seesTarget || !_target.CanBeTargeted)
                return null;
            Vector3 point = ToShip(_target.Body, tick);
            return Vector3.Distance(_body.Position, point) <= _config.AimRange ? point : null;
        }

        /// <summary>
        /// Server: keeps the pose, for rewinding.
        /// </summary>
        private void TimeManager_OnPostTick()
        {
            _history.Add(_body, SimClock.SimTick);
        }

        /// <summary>
        /// Server: a dead guard is just another loose body. One that drifted far off is removed.
        /// </summary>
        private void StepDead(long tick)
        {
            if (_body.Ship == null && ShipRegistry.TryGetNearest(_body.Position, tick, out _, out float distance) && distance > _config.LostDistance)
            {
                Despawn();
                return;
            }
            _body.ApplySurroundings(tick);
        }

        /// <summary>
        /// Server: decides who to go after and which way to walk.
        /// </summary>
        private void Think(long tick)
        {
            Vector3 position = ToShip(_body, tick);
            LookAround(position, tick);
            ListenForDoors(position, tick);
            _mood.Value = _target == null ? GuardMood.Calm : GuardMood.Hunting;

            Vector3 goal = _target == null ? PostCentre : ToShip(_target.Body, tick);
            float distance = Vector3.Distance(position, goal);
            bool arrived = _target == null ? distance < PostReach : _seesTarget && distance < _config.StopDistance;
            _nextPoint = null;
            if (!arrived && _navigator.TryGetNext(position, goal, out Vector3 next))
                _nextPoint = next;
        }

        /// <summary>
        /// Server: keeps after the current target while it can, or else takes the nearest one in
        /// sight.
        /// </summary>
        private void LookAround(Vector3 position, long tick)
        {
            float forgetTicks = _config.ForgetSeconds / (float)TimeManager.TickDelta;
            if (_target != null && (!_target.CanBeTargeted || tick - _lastNoticedTick > forgetTicks || DistanceTo(_target, position, tick) > _config.LoseRange))
                _target = null;
            _seesTarget = _target != null && Sees(_target, position, tick);
            if (_seesTarget)
                _lastNoticedTick = tick;
            else if (TryFindNearest(position, tick, true, out ITarget seen))
                Notice(seen);
        }

        /// <summary>
        /// Server: goes after a player who opens a door near enough to hear, seen or not. Doors
        /// opened by other guards have no player at them.
        /// </summary>
        private void ListenForDoors(Vector3 position, long tick)
        {
            long listenedTick = _listenedTick;
            _listenedTick = SimClock.SimTick;
            if (_target != null)
                return;
            foreach (ShipDoor door in _doors)
            {
                if (!door.IsOpen || door.LastOrderTick < listenedTick || door.Doorway.SqrDistance(position) > _config.HearRange * _config.HearRange)
                    continue;
                foreach (ITarget target in TargetRegistry.All)
                {
                    if (!target.CanBeTargeted || door.Doorway.SqrDistance(ToShip(target.Body, tick)) > DoorReach * DoorReach)
                        continue;
                    Notice(target);
                    return;
                }
            }
        }

        /// <summary>
        /// Server: goes after someone from now on.
        /// </summary>
        private void Notice(ITarget target)
        {
            if (_target != target)
                _seesTarget = false;
            _target = target;
            _lastNoticedTick = SimClock.SimTick;
        }

        /// <summary>
        /// Server: the nearest target. Either one in sight and range, or any that isn't too far to
        /// chase.
        /// </summary>
        private bool TryFindNearest(Vector3 position, long tick, bool inSight, out ITarget nearest)
        {
            nearest = null;
            float best = inSight ? _config.SightRange : _config.LoseRange;
            foreach (ITarget target in TargetRegistry.All)
            {
                if (!target.CanBeTargeted)
                    continue;
                float distance = DistanceTo(target, position, tick);
                if (distance >= best || (inSight && !Sees(target, position, tick)))
                    continue;
                best = distance;
                nearest = target;
            }
            return nearest != null;
        }

        /// <summary>
        /// Server: true if no hull of its ship is between its eyes and the middle of a target.
        /// </summary>
        private bool Sees(ITarget target, Vector3 position, long tick)
        {
            Vector3 eyes = _body.Frame == _ship.ShipId ? position + _body.Rotation * Vector3.up * _config.EyeHeight : position;
            return _ship.Zones.HasLineOfSight(eyes, ToShip(target.Body, tick));
        }

        /// <summary>
        /// Server: distance to a target, in metres.
        /// </summary>
        private float DistanceTo(ITarget target, Vector3 position, long tick)
        {
            return Vector3.Distance(position, ToShip(target.Body, tick));
        }

        /// <summary>
        /// Server: what to face: the target in sight, else where it is walking, else the way the
        /// post faces.
        /// </summary>
        private Vector3 GetLookPoint(long tick)
        {
            if (_target != null && _target.CanBeTargeted && (_seesTarget || !_nextPoint.HasValue))
                return ToShip(_target.Body, tick);
            return _nextPoint ?? _body.Position + _post.rotation * Vector3.forward;
        }

        /// <summary>
        /// Where a body is, relative to the guarded ship, whichever frame the body is in.
        /// </summary>
        private Vector3 ToShip(FrameBody body, long tick)
        {
            Vector3 position = body.Position;
            if (body.Frame == _ship.ShipId)
                return position;
            Quaternion rotation = Quaternion.identity;
            FrameMath.ToWorld(body.Frame, tick, ref position, ref rotation);
            FrameMath.ToFrame(_ship.ShipId, tick, ref position, ref rotation);
            return position;
        }

        /// <summary>
        /// Colours the visor, and lets people through a dead guard, on every peer. For late joiners
        /// the body may not exist yet; <see cref="OnStartNetwork"/> covers that.
        /// </summary>
        private void Mood_OnChange(GuardMood previous, GuardMood next, bool asServer)
        {
            _visor.sharedMaterial = _moodMaterials[(int)next];
            if (next == GuardMood.Dead && _body != null)
                BodyLayers.SetPassable(_body.Body, true);
        }
    }
}
