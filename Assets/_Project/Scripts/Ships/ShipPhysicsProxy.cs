using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using WTA.Core;

namespace WTA.Ships
{
    /// <summary>
    /// The ship's physics, split in two so the crew stands on a floor that never moves.
    /// It builds two copies of every collider under the ship's hull:
    /// - The proxy copy, in a physics scene of its own ("ShipProxy_{id}"), laid out in ship-local
    ///   space and never moving. Everything inside the ship (players, crates, guards) simulates
    ///   here, so the ship's motion can't shake them; ship motion reaches them only as the
    ///   fictitious acceleration from ShipKinematics.
    /// - The world copy, in the main scene under one kinematic Rigidbody that sweeps along the
    ///   ship's path each tick, so spacewalkers outside get pushed by the hull instead of passing
    ///   through it.
    /// The visible hull's own colliders are switched off, so it only draws. A map from each source
    /// collider to its two copies lets <see cref="MoveSource"/> move a part in both (a door leaf), and
    /// <see cref="SetSourceEnabled"/> switch one off in both.
    /// Each tick: before the main physics step it raises <see cref="BeforeStep"/> and sweeps the
    /// world copy; after the step it steps the proxy scene by the same delta. FishNet steps the
    /// main scene during replays too, so the proxy replays alongside it.
    /// Sits on the ShipRoot object. Bodies, ShipZones and doors use it.
    /// Replaces the PoC's ShipFrame.Awake / CreateColliderCopy and its physics hooks, and adds
    /// the collider map and the step counter.
    /// </summary>
    [RequireComponent(typeof(ShipRoot))]
    public class ShipPhysicsProxy : MonoBehaviour
    {
        /// <summary>
        /// The two copies made of one source collider.
        /// </summary>
        private readonly struct ColliderCopies
        {
            /// <summary>
            /// The copy in the proxy scene.
            /// </summary>
            public readonly Collider Proxy;

            /// <summary>
            /// The copy on the sweeping world body.
            /// </summary>
            public readonly Collider World;

            /// <summary>
            /// Where both copies were built, in ship-local space.
            /// </summary>
            public readonly Vector3 BuiltPosition;

            /// <summary>
            /// How both copies were turned when built, in ship-local space.
            /// </summary>
            public readonly Quaternion BuiltRotation;

            /// <summary>
            /// Pairs the two copies and notes where they are.
            /// </summary>
            public ColliderCopies(Collider proxy, Collider world)
            {
                Proxy = proxy;
                World = world;
                BuiltPosition = proxy.transform.localPosition;
                BuiltRotation = proxy.transform.localRotation;
            }
        }

        /// <summary>
        /// Raised before every physics step of this ship, replays included, with the server-aligned
        /// tick being stepped. Tick-dependent collider state (a sliding door) is set here, so
        /// replays see exactly what the original tick saw.
        /// </summary>
        public event Action<long> BeforeStep;

        /// <summary>
        /// Source collider to its two copies.
        /// </summary>
        private readonly Dictionary<Collider, ColliderCopies> _copies = new();

        /// <summary>
        /// Every collider of the proxy hull copy, to tell hull from bodies in proxy queries.
        /// </summary>
        private readonly HashSet<Collider> _proxyHull = new();

        /// <summary>
        /// Those of them that magboots don't hold on (<see cref="NoBootGrip"/>).
        /// </summary>
        private readonly HashSet<Collider> _noGrip = new();

        /// <summary>
        /// Those of them that belong to a door, so they move.
        /// </summary>
        private readonly HashSet<Collider> _moving = new();

        /// <summary>
        /// Filled by overlap queries.
        /// </summary>
        private readonly Collider[] _overlaps = new Collider[64];

        /// <summary>
        /// The ship this proxy belongs to.
        /// </summary>
        private ShipRoot _ship;

        /// <summary>
        /// The proxy's own scene.
        /// </summary>
        private Scene _scene;

        /// <summary>
        /// The physics of the proxy scene.
        /// </summary>
        private PhysicsScene _physicsScene;

        /// <summary>
        /// The kinematic body carrying the world copy.
        /// </summary>
        private Rigidbody _worldBody;

        /// <summary>
        /// Proxy steps since the last step that was not a replay.
        /// </summary>
        private int _stepsSinceTick;

        /// <summary>
        /// The physics of the proxy scene. Every query in this ship's frame (raycasts, overlaps,
        /// ground checks) goes through this, never Physics.*.
        /// </summary>
        public PhysicsScene PhysicsScene => _physicsScene;

        /// <summary>
        /// The proxy scene, for moving bodies into it.
        /// </summary>
        public Scene Scene => _scene;

        /// <summary>
        /// How many times the proxy stepped for the last real tick, counting that tick and every
        /// replayed tick before it: 1 normally, more right after a correction. Shown by the overlay.
        /// </summary>
        public int StepsLastTick { get; private set; }

        /// <summary>
        /// The most <see cref="StepsLastTick"/> has been since the session started.
        /// </summary>
        public int MaxStepsPerTick { get; private set; }

        /// <summary>
        /// Builds the proxy scene and both copies, turns off the source colliders, and hooks into
        /// the physics step.
        /// </summary>
        private void Awake()
        {
            _ship = GetComponent<ShipRoot>();
            _scene = SceneManager.CreateScene($"ShipProxy_{_ship.ShipId}", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
            _physicsScene = _scene.GetPhysicsScene();
            BuildCopies();
            SimClock.BeforePhysicsStep += SimClock_BeforePhysicsStep;
            SimClock.AfterPhysicsStep += SimClock_AfterPhysicsStep;
        }

        /// <summary>
        /// Unhooks, removes the world copy and unloads the proxy scene.
        /// </summary>
        private void OnDestroy()
        {
            SimClock.BeforePhysicsStep -= SimClock_BeforePhysicsStep;
            SimClock.AfterPhysicsStep -= SimClock_AfterPhysicsStep;
            if (_worldBody != null)
                Destroy(_worldBody.gameObject);
            if (_scene.IsValid() && _scene.isLoaded)
                SceneManager.UnloadSceneAsync(_scene);
        }

        /// <summary>
        /// Turns one source collider's two copies on or off together. The source itself stays off.
        /// </summary>
        public void SetSourceEnabled(Collider source, bool enabled)
        {
            if (!_copies.TryGetValue(source, out ColliderCopies copies))
                return;
            copies.Proxy.enabled = enabled;
            copies.World.enabled = enabled;
        }

        /// <summary>
        /// Moves one source collider's two copies away from where the ship was built with them:
        /// turned around a pivot, then shifted, all in ship space. Called before a step (from
        /// <see cref="BeforeStep"/>), which picks the move up.
        /// </summary>
        public void MoveSource(Collider source, Vector3 shipPivot, Vector3 shipOffset, Quaternion shipTurn)
        {
            if (!_copies.TryGetValue(source, out ColliderCopies copies))
                return;
            Vector3 position = shipPivot + shipOffset + shipTurn * (copies.BuiltPosition - shipPivot);
            Quaternion rotation = shipTurn * copies.BuiltRotation;
            copies.Proxy.transform.SetLocalPositionAndRotation(position, rotation);
            copies.World.transform.SetLocalPositionAndRotation(position, rotation);
        }

        /// <summary>
        /// True if a body (player, guard or crate) is in a ship-local box, aboard or outside. For
        /// those outside, the ship is where it is at <paramref name="tick"/>.
        /// </summary>
        public bool HasBodyIn(Vector3 shipCentre, Vector3 halfExtents, Quaternion shipRotation, long tick)
        {
            int count = _physicsScene.OverlapBox(ToProxy(shipCentre), halfExtents, _overlaps, ToProxy(shipRotation), Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!_proxyHull.Contains(_overlaps[i]))
                    return true;
            }
            if (!_ship.Pose.IsReady)
                return false;
            FrameMath.ToWorld(_ship.ShipId, tick, ref shipCentre, ref shipRotation);
            count = Physics.defaultPhysicsScene.OverlapBox(shipCentre, halfExtents, _overlaps, shipRotation, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = _overlaps[i].attachedRigidbody;
                if (body != null && body != _worldBody)
                    return true;
            }
            return false;
        }

        /// <summary>
        /// True if a collider is part of this ship's proxy hull, as opposed to a body in the proxy.
        /// </summary>
        public bool IsHullCollider(Collider collider)
        {
            return _proxyHull.Contains(collider);
        }

        /// <summary>
        /// True if magboots hold on a collider: it is hull, and not marked with
        /// <see cref="NoBootGrip"/>.
        /// </summary>
        public bool HasBootGrip(Collider collider)
        {
            return _proxyHull.Contains(collider) && !_noGrip.Contains(collider);
        }

        /// <summary>
        /// True if a collider of the proxy hull belongs to a door, so nothing should be fixed to it.
        /// </summary>
        public bool IsMoving(Collider collider)
        {
            return _moving.Contains(collider);
        }

        /// <summary>
        /// A ship-local position in proxy-scene space. The offset is zero in the slice, but body
        /// code always converts, so per-ship offsets later are a one-line change.
        /// </summary>
        public Vector3 ToProxy(Vector3 shipLocal)
        {
            return shipLocal;
        }

        /// <summary>
        /// A ship-local rotation in proxy-scene space. See <see cref="ToProxy(Vector3)"/>.
        /// </summary>
        public Quaternion ToProxy(Quaternion shipLocal)
        {
            return shipLocal;
        }

        /// <summary>
        /// A proxy-scene position in ship-local space. See <see cref="ToProxy(Vector3)"/>.
        /// </summary>
        public Vector3 ToShipLocal(Vector3 proxyPosition)
        {
            return proxyPosition;
        }

        /// <summary>
        /// A proxy-scene rotation in ship-local space. See <see cref="ToProxy(Vector3)"/>.
        /// </summary>
        public Quaternion ToShipLocal(Quaternion proxyRotation)
        {
            return proxyRotation;
        }

        /// <summary>
        /// Copies every non-trigger collider under the hull into a proxy root (moved into the proxy
        /// scene) and a world root (given the kinematic body), filling the map, then switches the
        /// sources off.
        /// </summary>
        private void BuildCopies()
        {
            GameObject proxyRoot = new($"ShipProxy_{_ship.ShipId}_Hull");
            SceneManager.MoveGameObjectToScene(proxyRoot, _scene);
            GameObject worldRoot = new($"{_ship.name}_WorldHull");
            worldRoot.transform.SetPositionAndRotation(transform.position, transform.rotation);
            _worldBody = worldRoot.AddComponent<Rigidbody>();
            _worldBody.isKinematic = true;
            _worldBody.interpolation = RigidbodyInterpolation.None;

            foreach (Collider source in _ship.Hull.GetComponentsInChildren<Collider>(true))
            {
                if (source.isTrigger)
                    continue;
                Collider proxy = CopyCollider(source, proxyRoot.transform);
                Collider world = CopyCollider(source, worldRoot.transform);
                if (proxy == null || world == null)
                    continue;
                _copies[source] = new ColliderCopies(proxy, world);
                _proxyHull.Add(proxy);
                if (source.GetComponentInParent<NoBootGrip>(true) != null)
                    _noGrip.Add(proxy);
                if (source.GetComponentInParent<ShipDoor>(true) != null)
                    _moving.Add(proxy);
                source.enabled = false;
            }
        }

        /// <summary>
        /// Makes one copy of a source collider under a parent, at the source's ship-local pose and
        /// scale, with the same layer and physics material. Supports box, sphere, capsule and mesh
        /// colliders; returns null for anything else.
        /// </summary>
        private Collider CopyCollider(Collider source, Transform parent)
        {
            GameObject part = new(source.name);
            part.layer = source.gameObject.layer;
            part.transform.SetParent(parent, false);
            Matrix4x4 shipLocal = transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
            part.transform.SetLocalPositionAndRotation(shipLocal.GetPosition(), shipLocal.rotation);
            part.transform.localScale = shipLocal.lossyScale;

            Collider copy;
            switch (source)
            {
                case BoxCollider box:
                    BoxCollider boxCopy = part.AddComponent<BoxCollider>();
                    boxCopy.center = box.center;
                    boxCopy.size = box.size;
                    copy = boxCopy;
                    break;
                case SphereCollider sphere:
                    SphereCollider sphereCopy = part.AddComponent<SphereCollider>();
                    sphereCopy.center = sphere.center;
                    sphereCopy.radius = sphere.radius;
                    copy = sphereCopy;
                    break;
                case CapsuleCollider capsule:
                    CapsuleCollider capsuleCopy = part.AddComponent<CapsuleCollider>();
                    capsuleCopy.center = capsule.center;
                    capsuleCopy.radius = capsule.radius;
                    capsuleCopy.height = capsule.height;
                    capsuleCopy.direction = capsule.direction;
                    copy = capsuleCopy;
                    break;
                case MeshCollider mesh:
                    MeshCollider meshCopy = part.AddComponent<MeshCollider>();
                    meshCopy.sharedMesh = mesh.sharedMesh;
                    meshCopy.convex = mesh.convex;
                    copy = meshCopy;
                    break;
                default:
                    Debug.LogWarning($"{source.GetType().Name} on {source.name} is not supported by the ship proxy and was skipped.", source);
                    Destroy(part);
                    return null;
            }
            copy.sharedMaterial = source.sharedMaterial;
            return copy;
        }

        /// <summary>
        /// Before the main physics step: lets tick-dependent state set colliders for this tick,
        /// then sweeps the world copy from last tick's pose to this tick's, so the step moves it
        /// (pushing anything in the way) instead of teleporting it.
        /// </summary>
        private void SimClock_BeforePhysicsStep(float delta)
        {
            if (!_ship.Pose.IsReady)
                return;
            long tick = SimClock.SimTick;
            BeforeStep?.Invoke(tick);
            _ship.Pose.GetPose(tick - 1, out Vector3 fromPosition, out Quaternion fromRotation);
            _ship.Pose.GetPose(tick, out Vector3 toPosition, out Quaternion toRotation);
            _worldBody.position = fromPosition;
            _worldBody.rotation = fromRotation;
            _worldBody.MovePosition(toPosition);
            _worldBody.MoveRotation(toRotation);
        }

        /// <summary>
        /// After the main physics step: steps the proxy scene by the same delta, and counts the
        /// step for <see cref="StepsLastTick"/>.
        /// </summary>
        private void SimClock_AfterPhysicsStep(float delta)
        {
            if (!_ship.Pose.IsReady)
                return;
            if (!SimClock.IsReplaying)
            {
                StepsLastTick = _stepsSinceTick;
                MaxStepsPerTick = Mathf.Max(MaxStepsPerTick, StepsLastTick);
                _stepsSinceTick = 0;
            }
            _stepsSinceTick++;
            _physicsScene.Simulate(delta);
        }
    }
}
