using UnityEngine;
using WTA.Core;

namespace WTA.Ships
{
    /// <summary>
    /// The top object of a ship: its id, which pose it follows, and the box its hull fits in.
    /// Every frame it places itself where its pose says the ship is at <see cref="SimClock.RenderTick"/>,
    /// on every peer, the server included. It is a plain MonoBehaviour with no NetworkObject,
    /// because nothing about a ship's motion is sent: every peer computes it. (Slice only; ships
    /// in the full game will be networked.)
    /// Sits on the root of the PlayerShip and Hauler prefabs; registers itself in
    /// <see cref="ShipRegistry"/> so others find ships by id.
    /// Replaces the PoC's ShipFrame (a ship moving itself from its pose).
    /// </summary>
    public class ShipRoot : MonoBehaviour
    {
        /// <summary>
        /// The ship's id, unique in the raid. Bodies, zones and network messages refer to ships by
        /// this number.
        /// </summary>
        [SerializeField]
        private int _shipId;

        /// <summary>
        /// Which pose of the path this ship follows.
        /// </summary>
        [SerializeField]
        private ShipRole _role;

        /// <summary>
        /// The path giving both ships' poses. Set on the scene instance, since a prefab can't point
        /// into a scene.
        /// </summary>
        [SerializeField]
        private ShipPairPath _path;

        /// <summary>
        /// The child holding the ship's visuals and source colliders. The physics proxy copies
        /// every collider under it.
        /// </summary>
        [SerializeField]
        private Transform _hull;

        /// <summary>
        /// A box in the ship's local space that contains the whole hull. Used by the path validator
        /// to measure gaps and to sample hull corners.
        /// </summary>
        [SerializeField]
        private Bounds _hullBounds = new(Vector3.zero, Vector3.one);

        /// <summary>
        /// The ship's physics proxy, on this object.
        /// </summary>
        private ShipPhysicsProxy _proxy;

        /// <summary>
        /// The ship's zones, on this object.
        /// </summary>
        private ShipZones _zones;

        /// <summary>
        /// Every SpawnPoint under the ship, as ship-local feet position and facing.
        /// </summary>
        private Pose[] _spawnPoses = System.Array.Empty<Pose>();

        /// <inheritdoc cref="_shipId"/>
        public int ShipId => _shipId;

        /// <inheritdoc cref="_role"/>
        public ShipRole Role => _role;

        /// <inheritdoc cref="_path"/>
        public ShipPairPath Path => _path;

        /// <inheritdoc cref="_hull"/>
        public Transform Hull => _hull;

        /// <inheritdoc cref="_hullBounds"/>
        public Bounds HullBounds => _hullBounds;

        /// <inheritdoc cref="_proxy"/>
        public ShipPhysicsProxy Proxy => _proxy;

        /// <inheritdoc cref="_zones"/>
        public ShipZones Zones => _zones;

        /// <inheritdoc cref="_spawnPoses"/>
        public System.Collections.Generic.IReadOnlyList<Pose> SpawnPoses => _spawnPoses;

        /// <summary>
        /// The pose this ship follows: the path's hauler or raider pose, by <see cref="Role"/>.
        /// </summary>
        public IShipPose Pose => _role == ShipRole.Hauler ? _path.Hauler : _path.Raider;

        /// <summary>
        /// The push a body aboard feels from the ship's motion, as a ship-local acceleration: the
        /// fictitious acceleration at its position, less what the ship's inertial dampening takes
        /// away. Position and velocity are ship-local. The pose must be ready.
        /// </summary>
        public Vector3 GetFeltAcceleration(double tick, Vector3 shipLocal, Vector3 velocity)
        {
            Pose.GetPose(tick, out Vector3 shipPosition, out Quaternion shipRotation);
            Vector3 worldPoint = shipPosition + shipRotation * shipLocal;
            Vector3 fictitious = ShipKinematics.FictitiousAcceleration(Pose, tick, worldPoint, shipRotation * velocity);
            return Quaternion.Inverse(shipRotation) * fictitious * (1f - _zones.InertialDampening);
        }

        /// <summary>
        /// Finds the proxy and zones, caches the spawn markers in ship-local space (before the
        /// ship first moves) and adds the ship to the registry.
        /// </summary>
        private void Awake()
        {
            _proxy = GetComponent<ShipPhysicsProxy>();
            _zones = GetComponent<ShipZones>();
            SpawnPoint[] markers = GetComponentsInChildren<SpawnPoint>(true);
            _spawnPoses = new Pose[markers.Length];
            for (int i = 0; i < markers.Length; i++)
            {
                Transform marker = markers[i].transform;
                _spawnPoses[i] = new Pose(transform.InverseTransformPoint(marker.position), Quaternion.Inverse(transform.rotation) * marker.rotation);
            }
            ShipRegistry.Register(this);
        }

        /// <summary>
        /// Removes the ship from the registry.
        /// </summary>
        private void OnDestroy()
        {
            ShipRegistry.Unregister(this);
        }

        /// <summary>
        /// Moves the ship to its pose at the render tick, once the clock can say what tick that is.
        /// </summary>
        private void LateUpdate()
        {
            IShipPose pose = Pose;
            if (!pose.IsReady)
                return;
            pose.GetPose(SimClock.RenderTick, out Vector3 position, out Quaternion rotation);
            transform.SetPositionAndRotation(position, rotation);
        }

        /// <summary>
        /// Draws the hull box when the ship is selected.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.cyan;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(_hullBounds.center, _hullBounds.size);
        }
    }
}
