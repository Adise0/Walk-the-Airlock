using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Prediction;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;
using WTA.Bodies;
using WTA.Combat;
using WTA.Core;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// The player's simulation, predicted with FishNet's client-side prediction: the owner runs
    /// its inputs immediately and sends them to the server; the server runs the same inputs and
    /// sends back the resulting state; if they differ, the owner rewinds to the server's state and
    /// replays its later inputs. Other clients run the forwarded inputs too, which gives them the
    /// state they draw.
    /// It owns the player's <see cref="FrameBody"/> (the physics body, in a ship's proxy scene or
    /// the world) and is the only class with [Replicate] and [Reconcile]; everything it calls is
    /// plain C#.
    /// One tick, in order: respawn if due; refill health; check for dead and lost in space; while
    /// waiting to respawn, or once the raid is over, the body moves without input; otherwise toggle the magboots, update the
    /// frame (poses at the previous tick), turn the look into the body's frame, use what F is on
    /// (<see cref="PlayerInteractor"/>), move with <see cref="PlayerMotor"/>, and drop or throw
    /// what is carried or the tool in hand. While carrying, F with nothing else to use secures the crate to the crew
    /// ship. After the tick: snapshot for drawing, show what is carried
    /// (<see cref="PlayerCarry"/>, <see cref="PlayerTools"/>) and send the reconcile.
    /// Carrying: the held id is predicted state, so picking up and letting go show at once. The
    /// server does the same to the real crate; if it disagrees (someone else was first), the next
    /// reconcile corrects the held id. The tools in the hotbar work the same way.
    /// Spawning: the server picks the first free SpawnPoint on the crew ship and puts its index in
    /// a SyncVar set before the spawn message goes out, so every peer places the body at the same
    /// spot before the first tick.
    /// Lost in space: in the world frame and too far from every ship, the player is lost and
    /// respawns after a delay. The spawn point is leased the moment the player is lost (it counts
    /// as taken for everyone else) and travels in the reconcile state, so the server's choice
    /// reaches the owner long before the respawn; the owner's own pick only fills in until then.
    /// Dying: shots take health on the server only. At zero the player is out and respawns the
    /// same way as when lost, but what they carried falls out of their hands instead of being
    /// lost. Health is in the reconcile state, so clients see a hit with the next correction and
    /// then work out the death themselves.
    /// On the player prefab, spawned by the Session layer's PlayerSpawner.
    /// Replaces the PoC's ShipPlayer (minus seats, helm and fighters).
    /// </summary>
    public class PlayerSim : NetworkBehaviour, IInteractor, IShootable, ITarget
    {
        /// <summary>
        /// A spawn point counts as taken if another player's body is this close, in metres.
        /// </summary>
        private const float SpawnClearance = 1f;

        /// <summary>
        /// Every player alive on this peer, for spawn checks.
        /// </summary>
        private static readonly List<PlayerSim> _players = new();

        /// <summary>
        /// Server: raised when a player dies or gets lost in space. <see cref="IsDead"/> tells
        /// which.
        /// </summary>
        public static event Action<PlayerSim> LeftPlayServer;

        /// <summary>
        /// Raised once when the player at this computer uses something with F, at once and not only
        /// when the server has heard of it. For what only opens on their own screen.
        /// </summary>
        public static event Action<IInteractable> UsedLocally;

        /// <summary>
        /// The player at this computer, or null while there is none.
        /// </summary>
        public static PlayerSim Local { get; private set; }

        /// <summary>
        /// Every player on this peer.
        /// </summary>
        public static IReadOnlyList<PlayerSim> All => _players;

        /// <summary>
        /// Server: times killed this raid.
        /// </summary>
        public int Deaths { get; private set; }

        /// <summary>
        /// Server: times lost in space this raid.
        /// </summary>
        public int TimesLost { get; private set; }

        /// <summary>
        /// Movement numbers.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

        /// <summary>
        /// How much the player can take.
        /// </summary>
        [SerializeField]
        private HealthConfig _healthConfig;

        /// <summary>
        /// Draws the body; on the visible root of the prefab.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// The owner's input. Enabled for the owner only.
        /// </summary>
        [SerializeField]
        private PlayerInputReader _input;

        /// <summary>
        /// The owner's view. Enabled for the owner only.
        /// </summary>
        [SerializeField]
        private PlayerLook _look;

        /// <summary>
        /// The owner's camera. Enabled for the owner only.
        /// </summary>
        [SerializeField]
        private PlayerCameraRig _cameraRig;

        /// <summary>
        /// What the owner aims at. Enabled for the owner only.
        /// </summary>
        [SerializeField]
        private PlayerTargeting _targeting;

        /// <summary>
        /// The hands.
        /// </summary>
        [SerializeField]
        private PlayerCarry _carry;

        /// <summary>
        /// The rifle.
        /// </summary>
        [SerializeField]
        private PlayerRifle _rifle;

        /// <summary>
        /// The tools.
        /// </summary>
        [SerializeField]
        private PlayerTools _toolView;

        /// <summary>
        /// Index of the crew ship's spawn point this player started at, chosen by the server.
        /// </summary>
        private readonly SyncVar<int> _spawnIndex = new(-1);

        /// <summary>
        /// The physics body.
        /// </summary>
        private FrameBody _body;

        /// <summary>
        /// The mode used in the last simulated tick.
        /// </summary>
        private MoveMode _mode;

        /// <summary>
        /// Magboots are switched on.
        /// </summary>
        private bool _bootsOn;

        /// <summary>
        /// What the magboots held on to last tick, in the body's frame.
        /// </summary>
        private BootsGrip _grip;

        /// <summary>
        /// Health left.
        /// </summary>
        private Health _health;

        /// <summary>
        /// Tick at which this dead or lost player respawns; 0 while in play.
        /// </summary>
        private long _respawnAtTick;

        /// <summary>
        /// Spawn point leased for the pending respawn, or -1.
        /// </summary>
        private int _respawnIndex = -1;

        /// <summary>
        /// Id of the interactable F is being held on, or -1.
        /// </summary>
        private int _holdTarget = InteractionQuery.NoTarget;

        /// <summary>
        /// Ticks F has been held on it.
        /// </summary>
        private int _holdTicks;

        /// <summary>
        /// Id of what is carried, or <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        private int _heldId = InteractionQuery.NoTarget;

        /// <summary>
        /// The tools this player has.
        /// </summary>
        private ToolBelt _tools = ToolBelt.Empty;

        /// <summary>
        /// Ticks the throw of the crate or tool in hand has been readied.
        /// </summary>
        private int _chargeTicks;

        /// <summary>
        /// The hotbar slot in use.
        /// </summary>
        private HotbarSlot _slot;

        /// <summary>
        /// Ticks until the rifle can fire again.
        /// </summary>
        private int _rifleCooldown;

        /// <summary>
        /// The last real look, in the body's frame. Only for drawing.
        /// </summary>
        private Quaternion _aim = Quaternion.identity;

        /// <summary>
        /// Velocity something was let go with this tick, in the body's frame; null if nothing was.
        /// For showing it fly off; not part of the simulation.
        /// </summary>
        private Vector3? _releaseVelocity;

        /// <summary>
        /// Pose something was secured at this tick, in the body's frame; null if nothing was. For
        /// showing it there; not part of the simulation.
        /// </summary>
        private Pose? _securedPose;

        /// <summary>
        /// Where a tool was let go this tick, in the body's frame; null if none was. For showing it
        /// there; not part of the simulation.
        /// </summary>
        private Pose? _toolPose;

        /// <summary>
        /// Velocity that tool was let go with.
        /// </summary>
        private Vector3 _toolVelocity;

        /// <summary>
        /// Set by a respawn outside a replay, so the next post-tick restarts the drawing there
        /// (and, for the owner, the look) instead of blending across the teleport.
        /// </summary>
        private bool _respawned;

        /// <inheritdoc cref="_body"/>
        public FrameBody Body => _body;

        /// <inheritdoc cref="_mode"/>
        public MoveMode Mode => _mode;

        /// <inheritdoc cref="_bootsOn"/>
        public bool BootsOn => _bootsOn;

        /// <summary>
        /// Magboots held a surface last tick.
        /// </summary>
        public bool Attached => _grip.Attached;

        /// <inheritdoc cref="_respawnAtTick"/>
        public long RespawnAtTick => _respawnAtTick;

        /// <summary>
        /// True while dead or lost, waiting to respawn.
        /// </summary>
        public bool IsOut => _respawnAtTick != 0;

        /// <summary>
        /// True from dying to the respawn.
        /// </summary>
        public bool IsDead => _health.IsDead;

        /// <summary>
        /// Health left, from 0 to 1.
        /// </summary>
        public float HealthShare => _health.Value / _healthConfig.Max;

        /// <inheritdoc/>
        public int InteractorId => ObjectId;

        /// <inheritdoc/>
        public int TargetId => ObjectId;

        /// <inheritdoc/>
        public bool CanBeTargeted => !IsOut && _body != null;

        /// <summary>
        /// What interactables may know about this player right now.
        /// </summary>
        public InteractContext InteractContext => new(ObjectId, _heldId, Tool, _tools.GetKinds(), _body.Frame, _body.Position);

        /// <inheritdoc cref="_slot"/>
        public HotbarSlot Slot => _slot;

        /// <inheritdoc cref="_aim"/>
        public Quaternion Aim => _aim;

        /// <summary>
        /// True while the rifle is in hand: selected, and the hands aren't full of crate.
        /// </summary>
        public bool IsRifleOut => _slot == HotbarSlot.Rifle && !IsCarrying && !IsOut;

        /// <summary>
        /// The tool in hand: the selected one, unless the hands are full of crate.
        /// </summary>
        public ToolKind Tool => IsCarrying || IsOut ? ToolKind.None : ToolBelt.KindOf(_slot) & _tools.GetKinds();

        /// <inheritdoc cref="_tools"/>
        public ToolBelt Tools => _tools;

        /// <summary>
        /// How far the throw of the crate or tool in hand is readied, from 0 to 1. At 1, releasing the button
        /// throws it.
        /// </summary>
        public float ThrowCharge => Mathf.Clamp01(_chargeTicks * (float)TimeManager.TickDelta / _tuning.ThrowChargeSeconds);

        /// <summary>
        /// True while carrying something.
        /// </summary>
        public bool IsCarrying => _heldId != InteractionQuery.NoTarget;

        /// <summary>
        /// True if what is carried can be let go here: it isn't stuck in a wall or another body.
        /// </summary>
        public bool CanRelease => PlayerCarry.TryGetHeld(_heldId, out ICarryable held) && _carry.HasRoom(_body, held);

        /// <summary>
        /// Creates the body and hooks into the tick, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            _body = CreateBody();
            _health = Health.Full(_healthConfig);
            _players.Add(this);
            ShootableRegistry.Register(_body.Body, this);
            TargetRegistry.Register(this);
            TimeManager.OnTick += TimeManager_OnTick;
            TimeManager.OnPostTick += TimeManager_OnPostTick;
            PredictionManager.OnPostReconcile += PredictionManager_OnPostReconcile;
        }

        /// <summary>
        /// Picks a free spawn point (before the spawn message is built, so clients receive it with
        /// the spawn) and places the body there.
        /// </summary>
        public override void OnStartServer()
        {
            _spawnIndex.Value = PickSpawnIndex();
            PlaceAtSpawn(_spawnIndex.Value);
            _view.Bind(_body);
        }

        /// <summary>
        /// Places the body at the server's chosen spawn and, for the owner, turns on input, look
        /// and camera.
        /// </summary>
        public override void OnStartClient()
        {
            if (!IsServerStarted)
            {
                PlaceAtSpawn(_spawnIndex.Value);
                _view.Bind(_body);
            }
            if (!IsOwner)
                return;
            Local = this;
            _look.ResetTo(_body.Frame, _body.Rotation);
            _input.enabled = true;
            _look.enabled = true;
            _cameraRig.enabled = true;
            _targeting.enabled = true;
        }

        /// <summary>
        /// Turns the owner's parts off.
        /// </summary>
        public override void OnStopClient()
        {
            if (Local == this)
                Local = null;
            _input.enabled = false;
            _look.enabled = false;
            _cameraRig.enabled = false;
            _targeting.enabled = false;
        }

        /// <summary>
        /// How far along the hold on an interactable is, from 0 to 1. Zero if F isn't held on it.
        /// </summary>
        public float GetHoldProgress(IInteractable target)
        {
            return HoldProgress(target.InteractableId, target.HoldSeconds);
        }

        /// <summary>
        /// For the owner's prompt: true if what is carried can be secured where they look now, with
        /// how far along the hold is. If something is in the way there, <paramref name="blocked"/>
        /// is set.
        /// </summary>
        public bool CanSecure(out float progress, out bool blocked)
        {
            progress = 0f;
            blocked = false;
            if (_look.LookFrame != _body.Frame || !PlayerCarry.TryGetHeld(_heldId, out ICarryable held))
                return false;
            progress = HoldProgress(_heldId, held.SecureSeconds);
            return _carry.TryGetSecurePose(_body, _look.LookRotation, held, out _, out blocked);
        }

        /// <summary>
        /// The hold's progress from 0 to 1 if it is on this id, else 0.
        /// </summary>
        private float HoldProgress(int id, float seconds)
        {
            if (_holdTarget != id || seconds <= 0f)
                return 0f;
            return Mathf.Clamp01(_holdTicks * (float)TimeManager.TickDelta / seconds);
        }

        /// <summary>
        /// The player is leaving: what they carried and their tools stay behind where they were. It
        /// goes to the middle of the body, the one spot sure to be clear of walls.
        /// </summary>
        public override void OnStopServer()
        {
            if (PlayerCarry.TryGetHeld(_heldId, out ICarryable held))
                held.ReleaseServer(_body.Frame, new Pose(_body.Position, _body.Rotation), _body.Velocity);
            DropTools();
        }

        /// <summary>
        /// Unhooks from the tick, empties the hands and destroys the body.
        /// </summary>
        public override void OnStopNetwork()
        {
            TimeManager.OnTick -= TimeManager_OnTick;
            TimeManager.OnPostTick -= TimeManager_OnPostTick;
            PredictionManager.OnPostReconcile -= PredictionManager_OnPostReconcile;
            _players.Remove(this);
            TargetRegistry.Unregister(this);
            _heldId = InteractionQuery.NoTarget;
            _tools = ToolBelt.Empty;
            if (_body != null && _body.Body != null)
            {
                _carry.ShowHeld(_heldId, _body, _body.Velocity, null);
                _toolView.Show(_tools, _body, null, _body.Velocity);
            }
            if (_body != null)
                ShootableRegistry.Unregister(_body.Body);
            _view.Unbind();
            _body?.Destroy();
            _body = null;
        }

        /// <summary>
        /// Builds the body: a frictionless capsule whose rotation the sim sets directly, with no
        /// built-in gravity (modes apply their own) and continuous collision.
        /// </summary>
        private FrameBody CreateBody()
        {
            FrameBody body = new($"{name}_{ObjectId}_Body", gameObject.scene);
            body.Body.gameObject.layer = BodyLayers.People;
            CapsuleCollider capsule = body.Body.gameObject.AddComponent<CapsuleCollider>();
            capsule.radius = _tuning.CapsuleRadius;
            capsule.height = _tuning.CapsuleHeight;
            capsule.sharedMaterial = new PhysicsMaterial("Player")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounciness = 0f,
                bounceCombine = PhysicsMaterialCombine.Minimum,
            };
            Rigidbody rigidbody = body.Body;
            rigidbody.useGravity = false;
            rigidbody.freezeRotation = true;
            rigidbody.interpolation = RigidbodyInterpolation.None;
            rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rigidbody.linearDamping = 0f;
            rigidbody.angularDamping = 0f;
            return body;
        }

        /// <summary>
        /// The crew ship: the one flying the raider pose.
        /// </summary>
        private static ShipRoot FindCrewShip()
        {
            foreach (ShipRoot ship in ShipRegistry.All)
            {
                if (ship.Role == ShipRole.Raider)
                    return ship;
            }
            return null;
        }

        /// <summary>
        /// The first free crew-ship spawn point, or one picked by player count if they are all
        /// taken.
        /// </summary>
        private int PickSpawnIndex()
        {
            ShipRoot ship = FindCrewShip();
            if (ship == null || ship.SpawnPoses.Count == 0)
                return -1;
            for (int i = 0; i < ship.SpawnPoses.Count; i++)
            {
                if (IsSpawnFree(ship, i))
                    return i;
            }
            return _players.Count % ship.SpawnPoses.Count;
        }

        /// <summary>
        /// True if no other player's body is near a spawn point and no other player has it
        /// leased for their respawn.
        /// </summary>
        private bool IsSpawnFree(ShipRoot ship, int index)
        {
            Vector3 centre = SpawnCentre(ship.SpawnPoses[index]);
            foreach (PlayerSim other in _players)
            {
                if (other == this || other._body == null)
                    continue;
                if (other.IsOut && other._respawnIndex == index)
                    return false;
                if (other._body.Frame == ship.ShipId && Vector3.Distance(other._body.Position, centre) < SpawnClearance)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// The body centre for a spawn pose: half the capsule above the feet.
        /// </summary>
        private Vector3 SpawnCentre(Pose spawn)
        {
            return spawn.position + spawn.rotation * Vector3.up * (_tuning.CapsuleHeight * 0.5f);
        }

        /// <summary>
        /// Puts the body at a crew-ship spawn point, at rest, in the crew ship's frame. Falls back
        /// to the world origin if there is no crew ship or no such spawn. Drawing is restarted by
        /// the caller.
        /// </summary>
        private void PlaceAtSpawn(int index)
        {
            ShipRoot ship = FindCrewShip();
            if (ship != null && index >= 0 && index < ship.SpawnPoses.Count)
            {
                Pose spawn = ship.SpawnPoses[index];
                _body.SetFrame(ship.ShipId);
                _body.Place(SpawnCentre(spawn), spawn.rotation, Vector3.zero);
            }
            else
            {
                _body.SetFrame(FrameMath.World);
                _body.Place(Vector3.zero, Quaternion.identity, Vector3.zero);
            }
        }

        /// <summary>
        /// Runs one tick with the owner's input (or default input elsewhere; FishNet substitutes
        /// the real input where it has it).
        /// </summary>
        private void TimeManager_OnTick()
        {
            RunInputs(BuildInput());
        }

        /// <summary>
        /// The owner's input for this tick; default for everyone else.
        /// </summary>
        private PlayerInput BuildInput()
        {
            if (!IsOwner || !_input.enabled)
                return default;
            PlayerInput input = _input.Consume(_look.LookRotation, _look.LookFrame, _targeting.TargetId);
            if (input.Fire)
                input.SeenTick = LooseBodySync.ShownTick;
            return input;
        }

        /// <summary>
        /// One simulated tick. Runs on the owner (predicting, and again when replaying after a
        /// correction), on the server (authoritative), and on other clients (from forwarded input).
        /// Interaction is skipped on ticks with no real input: the filler input has F released,
        /// which would break off a hold. Something picked up this tick isn't let go in the same
        /// one.
        /// </summary>
        [Replicate]
        private void RunInputs(PlayerInput input, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable)
        {
            if (_body == null || !SimClock.IsReady)
                return;
            long tick = SimClock.SimTick;
            long previousTick = tick - 1;
            float delta = (float)TimeManager.TickDelta;
            bool replayed = state.ContainsReplayed();

            if (_rifleCooldown > 0)
                _rifleCooldown--;
            if (IsOut && tick >= _respawnAtTick)
                Respawn(replayed);
            _health.Step(_healthConfig, delta);
            if (!IsOut && IsDead)
                Die(tick);
            if (!IsOut && IsAdrift(previousTick))
                BecomeLost(tick);
            if (IsOut || PlayStop.IsStopped)
            {
                _body.UpdateFrame(previousTick);
                _mode = PlayerMotor.Step(_body, _body.Rotation, default, _tuning, false, false, ref _grip, previousTick, delta);
                return;
            }

            if (input.BootsToggle)
                _bootsOn = !_bootsOn;
            _body.UpdateFrame(previousTick);
            Quaternion look = IsValid(input.Look) ? LookInBodyFrame(input, previousTick) : _body.Rotation;
            if (IsValid(input.Look))
                _aim = look;
            SelectSlot(input);
            bool wasCarrying = IsCarrying;
            ToolKind tool = Tool;
            if (state.ContainsCreated())
            {
                if (IsCarrying && !PlayerInteractor.HasUsableTarget(InteractContext, input, previousTick))
                    StepSecure(look, input, delta, replayed);
                else
                    Use(PlayerInteractor.Step(this, InteractContext, input, ref _holdTarget, ref _holdTicks, previousTick, delta, IsServerStarted), replayed);
            }
            _mode = PlayerMotor.Step(_body, look, input, _tuning, _bootsOn, IsCarrying, ref _grip, previousTick, delta);
            bool sameInHand = wasCarrying == IsCarrying && tool == Tool;
            if (sameInHand && (wasCarrying || tool != ToolKind.None) && state.ContainsCreated())
                StepLetGo(look, input, delta, replayed);
            else if (input.Fire && IsRifleOut && _rifleCooldown == 0)
                FireRifle(look, input.SeenTick, previousTick, replayed);
        }

        /// <summary>
        /// Switches the hotbar slot by key or wheel, passing over the slots of tools the player
        /// doesn't have. Not while carrying, as both hands are taken.
        /// </summary>
        private void SelectSlot(in PlayerInput input)
        {
            if (IsCarrying)
                return;
            int count = (int)HotbarSlot.Count;
            HotbarSlot slot = _slot;
            if (input.SlotKey >= 1 && input.SlotKey <= count)
            {
                slot = (HotbarSlot)(input.SlotKey - 1);
            }
            else if (input.SlotStep != 0)
            {
                do
                    slot = (HotbarSlot)(((int)slot + input.SlotStep + count) % count);
                while (!HasSlot(slot));
            }
            if (slot == _slot || !HasSlot(slot))
                return;
            _slot = slot;
            _chargeTicks = 0;
        }

        /// <summary>
        /// True if there is something in a hotbar slot: always, except for tools.
        /// </summary>
        public bool HasSlot(HotbarSlot slot)
        {
            ToolKind kind = ToolBelt.KindOf(slot);
            return kind == ToolKind.None || (_tools.GetKinds() & kind) != 0;
        }

        /// <summary>
        /// Deals with what was just used, or with null if nothing was.
        /// </summary>
        private void Use(IInteractable used, bool replayed)
        {
            Take(used);
            if (used != null && IsOwner && !replayed)
                UsedLocally?.Invoke(used);
        }

        /// <summary>
        /// Puts something that was just used in the player's hands, if it is a crate or a tool.
        /// </summary>
        private void Take(IInteractable used)
        {
            if (used is ITool tool)
                PutInHand(tool);
            if (used is not ICarryable)
                return;
            _heldId = used.InteractableId;
            _chargeTicks = 0;
        }

        /// <summary>
        /// Server: hands the player a tool from a locker.
        /// </summary>
        public void GiveToolServer(ITool tool)
        {
            PutInHand(tool);
        }

        /// <summary>
        /// Adds a tool to the belt and takes it in hand.
        /// </summary>
        private void PutInHand(ITool tool)
        {
            _tools.Set(tool.Kind, tool.InteractableId);
            _slot = ToolBelt.SlotOf(tool.Kind);
            _chargeTicks = 0;
        }

        /// <summary>
        /// Drops the crate or tool in hand, or readies a throw and lets it go on release. Released
        /// too soon, nothing happens.
        /// </summary>
        private void StepLetGo(Quaternion look, in PlayerInput input, float delta, bool replayed)
        {
            bool thrown = input.ThrowReleased && _chargeTicks * delta >= _tuning.ThrowChargeSeconds;
            _chargeTicks = input.ThrowHeld && !input.ThrowReleased ? _chargeTicks + 1 : 0;
            if (!thrown && !input.DropPressed)
                return;
            if (IsCarrying)
                LetGo(look, thrown, replayed);
            else
                LetGoTool(look, thrown, replayed);
        }

        /// <summary>
        /// Drops or throws the tool in hand. It leaves with the body's velocity, plus the throw
        /// speed along the look when thrown.
        /// </summary>
        private void LetGoTool(Quaternion look, bool thrown, bool replayed)
        {
            ToolKind kind = Tool;
            if (!PlayerTools.TryGetTool(_tools.Get(kind), out ITool tool))
                return;
            Pose pose = _toolView.GetReleasePose(_body, tool, out bool hasRoom);
            Vector3 velocity = _body.Velocity;
            if (thrown && hasRoom)
                velocity += look * Vector3.forward * _tuning.ToolThrowSpeed;
            if (IsServerStarted)
                tool.ReleaseServer(_body.Frame, pose, velocity);
            _tools.Set(kind, InteractionQuery.NoTarget);
            _slot = HotbarSlot.Hands;
            _chargeTicks = 0;
            if (replayed)
                return;
            _toolPose = pose;
            _toolVelocity = velocity;
        }

        /// <summary>
        /// The player is out: their tools stay behind where they are, for anyone to pick up.
        /// </summary>
        private void DropTools()
        {
            foreach (ToolKind kind in ToolBelt.AllKinds)
            {
                if (IsServerStarted && PlayerTools.TryGetTool(_tools.Get(kind), out ITool tool))
                    tool.ReleaseServer(_body.Frame, new Pose(_body.Position, _body.Rotation), _body.Velocity);
            }
            ForgetTools();
        }

        /// <summary>
        /// Empties the belt, and the hand if a tool was in it.
        /// </summary>
        private void ForgetTools()
        {
            _tools = ToolBelt.Empty;
            _chargeTicks = 0;
            if (!HasSlot(_slot))
                _slot = HotbarSlot.Hands;
        }

        /// <summary>
        /// Fires one shot and starts the wait for the next. Floating, it pushes the player back.
        /// Replays repeat the push but not the shot.
        /// </summary>
        private void FireRifle(Quaternion look, double seenTick, long previousTick, bool replayed)
        {
            RifleConfig config = _rifle.Config;
            _rifleCooldown = ToTicks(1f / config.ShotsPerSecond);
            if (!replayed)
                _rifle.Fire(_body, look, previousTick, seenTick);
            if (_mode == MoveMode.Float)
                _body.SetVelocity(_body.Velocity - look * Vector3.forward * config.Recoil);
        }

        /// <summary>
        /// Seconds as whole ticks, rounded up.
        /// </summary>
        private int ToTicks(float seconds)
        {
            return (int)Math.Ceiling(seconds / TimeManager.TickDelta - 0.001d);
        }

        /// <summary>
        /// F while carrying: after holding it long enough on a good spot of the crew ship, the
        /// crate leaves the hands and is stuck there.
        /// </summary>
        private void StepSecure(Quaternion look, in PlayerInput input, float delta, bool replayed)
        {
            bool wants = input.InteractPressed || input.InteractHeld;
            if (!wants || !PlayerCarry.TryGetHeld(_heldId, out ICarryable held) || !_carry.TryGetSecurePose(_body, look, held, out Pose pose, out _))
            {
                PlayerInteractor.BreakHold(input, ref _holdTarget, ref _holdTicks);
                return;
            }
            if (!PlayerInteractor.StepHold(input, _heldId, held.SecureSeconds, ref _holdTarget, ref _holdTicks, delta))
                return;
            if (IsServerStarted)
                held.SecureServer(_body.Frame, pose);
            _heldId = InteractionQuery.NoTarget;
            if (!replayed)
                _securedPose = pose;
        }

        /// <summary>
        /// Drops or throws what is carried, if it fits in front of the body. It leaves with the
        /// body's velocity, plus the throw speed along the look when thrown. Throwing while
        /// floating pushes the player back the other way.
        /// </summary>
        private void LetGo(Quaternion look, bool thrown, bool replayed)
        {
            if (!PlayerCarry.TryGetHeld(_heldId, out ICarryable held) || !_carry.HasRoom(_body, held))
                return;
            Vector3 velocity = _body.Velocity;
            if (thrown)
            {
                Vector3 direction = look * Vector3.forward;
                if (_mode == MoveMode.Float)
                    _body.SetVelocity(velocity - direction * _tuning.ThrowRecoil);
                velocity += direction * _tuning.ThrowSpeed;
            }
            if (IsServerStarted)
                held.ReleaseServer(_body.Frame, _carry.GetReleasePose(_body), velocity);
            _heldId = InteractionQuery.NoTarget;
            _chargeTicks = 0;
            if (!replayed)
                _releaseVelocity = velocity;
        }

        /// <summary>
        /// True if the body is in the world frame and further than the lost distance from every
        /// ready ship. Never true while no ship is ready.
        /// </summary>
        private bool IsAdrift(long tick)
        {
            if (_body.Frame != FrameMath.World)
                return false;
            return ShipRegistry.TryGetNearest(_body.Position, tick, out _, out float distance) && distance > _tuning.LostDistance;
        }

        /// <summary>
        /// Takes a shot. The death, if it was the last one, follows in the player's next tick. A
        /// player who is already out can't be hurt.
        /// </summary>
        public void OnShotServer(in Shot shot, in ShotHit hit)
        {
            if (!IsOut)
                _health.Hurt(shot.Damage, _healthConfig);
        }

        /// <summary>
        /// Nothing to show early: whether someone is hurt is the server's word.
        /// </summary>
        public void ShowShot(in Shot shot, in ShotHit hit) { }

        /// <summary>
        /// Puts a dead player out of play. What they carried falls out of their hands, and their
        /// tools with it.
        /// </summary>
        private void Die(long tick)
        {
            LeavePlay(tick);
            if (IsServerStarted)
            {
                Deaths++;
                LeftPlayServer?.Invoke(this);
            }
            if (IsServerStarted && PlayerCarry.TryGetHeld(_heldId, out ICarryable held))
            {
                Pose drop = _carry.FindDropPose(_body, held);
                held.ReleaseServer(_body.Frame, drop, _body.Velocity);
            }
            _heldId = InteractionQuery.NoTarget;
            DropTools();
        }

        /// <summary>
        /// Puts a lost player out of play. What they carried is lost with them, and so are their
        /// tools.
        /// </summary>
        private void BecomeLost(long tick)
        {
            LeavePlay(tick);
            if (IsServerStarted)
            {
                TimesLost++;
                LeftPlayServer?.Invoke(this);
            }
            if (IsServerStarted && PlayerCarry.TryGetHeld(_heldId, out ICarryable held))
                held.LoseServer();
            _heldId = InteractionQuery.NoTarget;
            foreach (ToolKind kind in ToolBelt.AllKinds)
            {
                if (IsServerStarted && PlayerTools.TryGetTool(_tools.Get(kind), out ITool tool))
                    tool.LoseServer();
            }
            ForgetTools();
        }

        /// <summary>
        /// Sets the respawn tick the respawn delay ahead and leases a spawn point for it now.
        /// </summary>
        private void LeavePlay(long tick)
        {
            _respawnAtTick = tick + ToTicks(_tuning.RespawnDelay);
            _respawnIndex = PickSpawnIndex();
            _grip = default;
            PlayerInteractor.ResetHold(ref _holdTarget, ref _holdTicks);
        }

        /// <summary>
        /// Server: gets the player ready for a new raid. They are out until the given tick and then
        /// respawn at the given spawn point, the same way as after getting lost, so clients follow
        /// by themselves. What they carried is gone, tools included: the new raid has its own crates.
        /// </summary>
        public void RestartServer(int spawnIndex, long respawnAtTick)
        {
            Deaths = 0;
            TimesLost = 0;
            _respawnAtTick = respawnAtTick;
            _respawnIndex = spawnIndex;
            _heldId = InteractionQuery.NoTarget;
            ForgetTools();
            _bootsOn = false;
            _grip = default;
            PlayerInteractor.ResetHold(ref _holdTarget, ref _holdTicks);
        }

        /// <summary>
        /// Places the body at the leased spawn point (or a fresh pick if none was leased),
        /// unhurt, and clears the respawn.
        /// </summary>
        private void Respawn(bool replayed)
        {
            int index = _respawnIndex >= 0 ? _respawnIndex : PickSpawnIndex();
            PlaceAtSpawn(index);
            _health = Health.Full(_healthConfig);
            _respawnAtTick = 0;
            _respawnIndex = -1;
            _grip = default;
            if (!replayed)
                _respawned = true;
        }

        /// <summary>
        /// The input's look in the body's current frame. Usually the same frame; around a frame
        /// change it is carried over through world space with the poses at that tick.
        /// </summary>
        private Quaternion LookInBodyFrame(PlayerInput input, long tick)
        {
            if (input.LookFrame == _body.Frame)
                return input.Look;
            Quaternion world = FrameMath.RotationToWorld(input.LookFrame, tick, input.Look);
            return FrameMath.RotationToFrame(_body.Frame, tick, world);
        }

        /// <summary>
        /// After every tick: restart drawing after a respawn, snapshot for drawing, show what is
        /// carried, then the reconcile.
        /// </summary>
        private void TimeManager_OnPostTick()
        {
            if (_respawned)
            {
                _respawned = false;
                _view.Bind(_body);
                if (IsOwner)
                    _look.ResetTo(_body.Frame, _body.Rotation);
            }
            _view.TakeSnapshot();
            _carry.ShowHeld(_heldId, _body, _releaseVelocity ?? _body.Velocity, _securedPose);
            _toolView.Show(_tools, _body, _toolPose, _toolPose.HasValue ? _toolVelocity : _body.Velocity);
            _releaseVelocity = null;
            _securedPose = null;
            _toolPose = null;
            CreateReconcile();
        }

        /// <summary>
        /// Packs the player's state and passes it to the reconcile. FishNet sends it from the
        /// server and stores it locally on clients.
        /// </summary>
        public override void CreateReconcile()
        {
            if (_body == null)
                return;
            PlayerState state = new()
            {
                Frame = _body.Frame,
                Position = _body.Position,
                Rotation = _body.Rotation,
                Velocity = _body.Velocity,
                BootsOn = _bootsOn,
                Grip = _grip,
                Health = _health,
                RespawnAtTick = _respawnAtTick,
                RespawnIndex = _respawnIndex,
                HoldTarget = _holdTarget,
                HoldTicks = _holdTicks,
                HeldId = _heldId,
                Tools = _tools,
                ChargeTicks = _chargeTicks,
                Slot = _slot,
                RifleCooldown = _rifleCooldown,
            };
            ReconcileState(state);
        }

        /// <summary>
        /// Puts the player back to a server state before replaying later inputs.
        /// </summary>
        [Reconcile]
        private void ReconcileState(PlayerState state, Channel channel = Channel.Unreliable)
        {
            if (_body == null)
                return;
            _body.SetFrame(state.Frame);
            _body.Place(state.Position, IsValid(state.Rotation) ? state.Rotation : Quaternion.identity, state.Velocity);
            _bootsOn = state.BootsOn;
            _grip = state.Grip;
            _health = state.Health;
            _respawnAtTick = state.RespawnAtTick;
            _respawnIndex = state.RespawnIndex;
            _holdTarget = state.HoldTarget;
            _holdTicks = state.HoldTicks;
            _heldId = state.HeldId;
            _tools = state.Tools;
            _chargeTicks = state.ChargeTicks;
            _slot = state.Slot;
            _rifleCooldown = state.RifleCooldown;
        }

        /// <summary>
        /// Replays may have corrected the latest tick; draw toward the corrected result.
        /// </summary>
        private void PredictionManager_OnPostReconcile(uint clientTick, uint serverTick)
        {
            _view.RetakeLatest();
        }

        /// <summary>
        /// False for the all-zero quaternion default data carries.
        /// </summary>
        private static bool IsValid(Quaternion rotation)
        {
            return rotation.x * rotation.x + rotation.y * rotation.y + rotation.z * rotation.z + rotation.w * rotation.w > 0.5f;
        }
    }
}
