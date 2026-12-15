using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Answers "where am I on this ship?" for a ship-local point: inside the ship's zone or not,
    /// what gravity applies, and where the nearest hull surface is. Zone membership and gravity
    /// come from the volume components under the ship; surface queries go through the ship's
    /// physics proxy and count only hull colliders, never bodies.
    /// Sits on the ShipRoot object, next to <see cref="ShipPhysicsProxy"/>. Frame bodies, magboots
    /// and guards ask it (M3 onward).
    /// Replaces the PoC's ShipFrame.TryGetSurface, IsNearHull, IsInShipZone, ContainsLocal and
    /// GetGravity.
    /// </summary>
    [RequireComponent(typeof(ShipPhysicsProxy))]
    public class ShipZones : MonoBehaviour
    {
        /// <summary>
        /// Most colliders one proxy overlap can return.
        /// </summary>
        private const int MaxOverlaps = 64;

        /// <summary>
        /// How close to the hull, in metres, a body outside the interior still counts as part of
        /// this ship (someone walking on the outside of the hull, for example).
        /// </summary>
        [SerializeField, Min(0f)]
        private float _hullZoneDistance = 3f;

        /// <summary>
        /// Margin of the frame transition rule, in metres: a body enters this ship's frame once it
        /// is this far inside the zone and leaves once it is this far outside, so it can't flicker
        /// between frames at the edge.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _transitionMargin = 0.3f;

        /// <summary>
        /// How much of the ship's motion (its fictitious acceleration) bodies aboard don't feel,
        /// from 0 (all of it) to 1 (none).
        /// </summary>
        [SerializeField, Range(0f, 1f)]
        private float _inertialDampening = 0.25f;

        /// <summary>
        /// Reused buffer for proxy overlaps.
        /// </summary>
        private readonly Collider[] _overlaps = new Collider[MaxOverlaps];

        /// <summary>
        /// Reused buffer for proxy raycasts.
        /// </summary>
        private readonly RaycastHit[] _hits = new RaycastHit[MaxOverlaps];

        /// <summary>
        /// The ship's physics proxy.
        /// </summary>
        private ShipPhysicsProxy _proxy;

        /// <summary>
        /// The interior volumes under this ship.
        /// </summary>
        private InteriorVolume[] _interiors;

        /// <summary>
        /// The gravity zones under this ship.
        /// </summary>
        private GravityZone[] _gravityZones;

        /// <inheritdoc cref="_hullZoneDistance"/>
        public float HullZoneDistance => _hullZoneDistance;

        /// <inheritdoc cref="_transitionMargin"/>
        public float TransitionMargin => _transitionMargin;

        /// <inheritdoc cref="_inertialDampening"/>
        public float InertialDampening => _inertialDampening;

        /// <summary>
        /// Finds the proxy and every volume under the ship, and caches each volume's pose in
        /// ship-local space.
        /// </summary>
        private void Awake()
        {
            _proxy = GetComponent<ShipPhysicsProxy>();
            _interiors = GetComponentsInChildren<InteriorVolume>(true);
            _gravityZones = GetComponentsInChildren<GravityZone>(true);
            foreach (ShipVolume volume in GetComponentsInChildren<ShipVolume>(true))
                volume.CacheShipSpace(transform);
        }

        /// <summary>
        /// True if a ship-local point belongs to this ship: inside any interior volume grown by
        /// <paramref name="margin"/>, or within the hull zone distance plus margin of the hull.
        /// A positive margin to stay and a negative one to enter gives hysteresis, so bodies don't
        /// flicker between frames at the edge.
        /// </summary>
        public bool IsInShipZone(Vector3 shipLocal, float margin)
        {
            foreach (InteriorVolume interior in _interiors)
            {
                if (interior.Contains(shipLocal, margin))
                    return true;
            }
            return IsNearHull(shipLocal, _hullZoneDistance + margin);
        }

        /// <summary>
        /// The artificial gravity at a ship-local point, as a ship-local acceleration. Zero
        /// outside every gravity zone.
        /// </summary>
        public Vector3 GetGravity(Vector3 shipLocal)
        {
            foreach (GravityZone zone in _gravityZones)
            {
                if (zone.Contains(shipLocal, 0f))
                    return zone.Gravity;
            }
            return Vector3.zero;
        }

        /// <summary>
        /// Finds hull surfaces within <paramref name="reach"/> of a ship-local point. Gives the
        /// distance to the nearest one and an "up" blended from all of them, each pushing away
        /// from its surface weighted by 1/d⁴, so the closest dominates and corners turn smoothly
        /// instead of flipping. False if no hull is in reach.
        /// Concave (non-convex) mesh colliders give no closest point and are ignored. The proxy
        /// offset is a pure translation, so "up" needs no conversion back to ship-local.
        /// </summary>
        public bool TryGetSurface(Vector3 shipLocal, float reach, out Vector3 up, out float distance)
        {
            up = Vector3.zero;
            distance = float.MaxValue;
            Vector3 point = _proxy.ToProxy(shipLocal);
            int count = _proxy.PhysicsScene.OverlapSphere(point, reach, _overlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider hull = _overlaps[i];
                if (!_proxy.IsHullCollider(hull))
                    continue;
                if (hull is MeshCollider { convex: false })
                    continue;
                Vector3 closest = Physics.ClosestPoint(point, hull, hull.transform.position, hull.transform.rotation);
                Vector3 away = point - closest;
                float d = away.magnitude;
                if (d < 0.0001f)
                    continue;
                up += away / d / (d * d * d * d);
                distance = Mathf.Min(distance, d);
            }
            if (up.sqrMagnitude < 1e-12f)
                return false;
            up.Normalize();
            return true;
        }

        /// <summary>
        /// True if any hull collider is within <paramref name="distance"/> of a ship-local point.
        /// </summary>
        public bool IsNearHull(Vector3 shipLocal, float distance)
        {
            int count = _proxy.PhysicsScene.OverlapSphere(_proxy.ToProxy(shipLocal), distance, _overlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_proxy.IsHullCollider(_overlaps[i]))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Finds the nearest hull along a ship-local ray: the point hit and the way its surface
        /// faces, both ship-local. Bodies don't block. False if there is none within
        /// <paramref name="distance"/>.
        /// </summary>
        public bool TryRaycastHull(Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 normal)
        {
            point = Vector3.zero;
            normal = Vector3.up;
            float nearest = float.MaxValue;
            int count = _proxy.PhysicsScene.Raycast(_proxy.ToProxy(from), direction, _hits, distance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].distance >= nearest || !_proxy.IsHullCollider(_hits[i].collider))
                    continue;
                nearest = _hits[i].distance;
                point = _proxy.ToShipLocal(_hits[i].point);
                normal = _hits[i].normal;
            }
            return nearest < float.MaxValue;
        }

        /// <summary>
        /// True if no hull stands between two ship-local points. Bodies don't block.
        /// </summary>
        public bool HasLineOfSight(Vector3 from, Vector3 to)
        {
            Vector3 origin = _proxy.ToProxy(from);
            Vector3 path = _proxy.ToProxy(to) - origin;
            int count = _proxy.PhysicsScene.Raycast(origin, path.normalized, _hits, path.magnitude, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_proxy.IsHullCollider(_hits[i].collider))
                    return false;
            }
            return true;
        }
    }
}
