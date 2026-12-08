using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Prediction;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;
using WTA.Bodies;
using WTA.Core;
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
    /// One tick, in order: update the frame (poses at the previous tick), turn the look into the
    /// body's frame, then move with <see cref="PlayerMotor"/>. After the tick: snapshot for
    /// drawing and send the reconcile.
    /// Spawning: the server picks the first free SpawnPoint on the crew ship and puts its index in
    /// a SyncVar set before the spawn message goes out, so every peer places the body at the same
    /// spot before the first tick.
    /// On the player prefab, spawned by the Session layer's PlayerSpawner.
    /// Replaces the PoC's ShipPlayer (minus seats, helm and fighters).
    /// </summary>
    public class PlayerSim : NetworkBehaviour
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
        /// Movement numbers.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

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

        /// <inheritdoc cref="_body"/>
        public FrameBody Body => _body;

        /// <inheritdoc cref="_mode"/>
        public MoveMode Mode => _mode;

        /// <summary>
        /// Creates the body and hooks into the tick, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            _body = CreateBody();
            _players.Add(this);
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
            PlaceAtSpawn();
        }

        /// <summary>
        /// Places the body at the server's chosen spawn and, for the owner, turns on input, look
        /// and camera.
        /// </summary>
        public override void OnStartClient()
        {
            if (!IsServerStarted)
                PlaceAtSpawn();
            if (!IsOwner)
                return;
            _look.ResetTo(_body.Frame, _body.Rotation);
            _input.enabled = true;
            _look.enabled = true;
            _cameraRig.enabled = true;
        }

        /// <summary>
        /// Turns the owner's parts off.
        /// </summary>
        public override void OnStopClient()
        {
            _input.enabled = false;
            _look.enabled = false;
            _cameraRig.enabled = false;
        }

        /// <summary>
        /// Unhooks from the tick and destroys the body.
        /// </summary>
        public override void OnStopNetwork()
        {
            TimeManager.OnTick -= TimeManager_OnTick;
            TimeManager.OnPostTick -= TimeManager_OnPostTick;
            PredictionManager.OnPostReconcile -= PredictionManager_OnPostReconcile;
            _players.Remove(this);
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
        /// The first crew-ship spawn point with no other player's body within the clearance, or
        /// one picked by player count if they are all taken.
        /// </summary>
        private int PickSpawnIndex()
        {
            ShipRoot ship = FindCrewShip();
            if (ship == null || ship.SpawnPoses.Count == 0)
                return -1;
            for (int i = 0; i < ship.SpawnPoses.Count; i++)
            {
                if (IsSpawnFree(ship, SpawnCentre(ship.SpawnPoses[i])))
                    return i;
            }
            return _players.Count % ship.SpawnPoses.Count;
        }

        /// <summary>
        /// True if no other player's body is near a ship-local point on that ship.
        /// </summary>
        private bool IsSpawnFree(ShipRoot ship, Vector3 centre)
        {
            foreach (PlayerSim other in _players)
            {
                if (other == this || other._body == null || other._body.Frame != ship.ShipId)
                    continue;
                if (Vector3.Distance(other._body.Position, centre) < SpawnClearance)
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
        /// Puts the body at the chosen spawn point in the crew ship's frame, at rest, and starts
        /// drawing it there. Falls back to the world origin if there is no crew ship or spawn.
        /// </summary>
        private void PlaceAtSpawn()
        {
            ShipRoot ship = FindCrewShip();
            int index = _spawnIndex.Value;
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
            _view.Bind(_body);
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
            return _input.Consume(_look.LookRotation, _look.LookFrame);
        }

        /// <summary>
        /// One simulated tick. Runs on the owner (predicting, and again when replaying after a
        /// correction), on the server (authoritative), and on other clients (from forwarded input).
        /// </summary>
        [Replicate]
        private void RunInputs(PlayerInput input, ReplicateState state = ReplicateState.Invalid, Channel channel = Channel.Unreliable)
        {
            if (_body == null || !SimClock.IsReady)
                return;
            long previousTick = SimClock.SimTick - 1;
            float delta = (float)TimeManager.TickDelta;
            _body.UpdateFrame(previousTick);
            Quaternion look = IsValid(input.Look) ? LookInBodyFrame(input, previousTick) : _body.Rotation;
            _mode = PlayerMotor.Step(_body, look, input, _tuning, previousTick, delta);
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
        /// After every tick: snapshot for drawing, then the reconcile.
        /// </summary>
        private void TimeManager_OnPostTick()
        {
            _view.TakeSnapshot();
            CreateReconcile();
        }

        /// <summary>
        /// Packs the body's state and passes it to the reconcile. FishNet sends it from the server
        /// and stores it locally on clients.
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
            };
            ReconcileState(state);
        }

        /// <summary>
        /// Puts the body back to a server state before replaying later inputs.
        /// </summary>
        [Reconcile]
        private void ReconcileState(PlayerState state, Channel channel = Channel.Unreliable)
        {
            if (_body == null)
                return;
            _body.SetFrame(state.Frame);
            _body.Place(state.Position, IsValid(state.Rotation) ? state.Rotation : Quaternion.identity, state.Velocity);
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
