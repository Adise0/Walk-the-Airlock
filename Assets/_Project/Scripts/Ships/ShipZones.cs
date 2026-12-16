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
        /// Cosine of the angle within which a surface counts as the one already stood on: 60°.
        /// </summary>
        private const float SameSurfaceCosine = 0.5f;

        /// <summary>
        /// Cosine of the angle within which moving toward a wall counts as pushing into it: about
        /// 45°, so walking along a wall never climbs it.
        /// </summary>
        private const float PushCosine = 0.7f;

        /// <summary>
        /// Cosine of how far off a face's own direction may be for it to count as a face: about 8°.
        /// </summary>
        private const float FaceCosine = 0.99f;

        /// <summary>
        /// How far to the side a ledge still counts as underfoot, in metres: just over the player's
        /// radius.
        /// </summary>
        private const float LedgeRadius = 0.45f;

        /// <summary>
        /// Highest ledge the boots step onto by themselves, in metres.
        /// </summary>
        private const float MaxLedge = 0.35f;

        /// <summary>
        /// The nearest point of a hull piece, as seen from a body.
        /// </summary>
        private readonly struct Surface
        {
            /// <summary>
            /// Nothing found.
            /// </summary>
            public static readonly Surface None = new(Vector3.up, float.MaxValue, false);

            /// <summary>
            /// Direction from the point to the body.
            /// </summary>
            public readonly Vector3 Up;

            /// <summary>
            /// Distance from the point to the body.
            /// </summary>
            public readonly float Distance;

            /// <summary>
            /// True if the point is on a face, false if it's on an edge or corner.
            /// </summary>
            public readonly bool IsFace;

            /// <summary>
            /// Fills every field.
            /// </summary>
            public Surface(Vector3 up, float distance, bool isFace)
            {
                Up = up;
                Distance = distance;
                IsFace = isFace;
            }

            /// <summary>
            /// False for <see cref="None"/>.
            /// </summary>
            public bool Exists => Distance < float.MaxValue;

            /// <summary>
            /// The nearer of two.
            /// </summary>
            public static Surface Nearer(in Surface a, in Surface b)
            {
                return b.Distance < a.Distance ? b : a;
            }
        }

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
        /// True if a ship-local point is inside the ship, not just near its hull. With a
        /// <paramref name="margin"/>, also if it is that close to the inside.
        /// </summary>
        public bool IsInside(Vector3 shipLocal, float margin = 0f)
        {
            foreach (InteriorVolume interior in _interiors)
            {
                if (interior.Contains(shipLocal, margin))
                    return true;
            }
            return false;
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
        /// Finds the hull surface magboots stand on: which way it faces and how far it is. False
        /// if no hull is within <paramref name="reach"/>.
        /// Standing already (<paramref name="currentUp"/> isn't zero), the surface stays the one
        /// facing roughly that way, however close other walls are. Only pushing into a wall right
        /// next to the body (<paramref name="push"/>, within <paramref name="pushReach"/>) moves
        /// over to it. Otherwise the nearest surface is taken.
        /// A face squarely below beats edges, so seams between flat pieces and small ledges don't
        /// tilt anyone. With only an edge left (walking off the end of a wall), "up" points from
        /// the edge to the body and turns smoothly around it onto the next face.
        /// Concave (non-convex) mesh colliders give no closest point and are ignored. The proxy
        /// offset is a pure translation, so directions need no conversion back to ship-local.
        /// </summary>
        public bool TryGetSurface(Vector3 shipLocal, float reach, Vector3 currentUp, Vector3 push, float pushReach, out Vector3 up, out float distance)
        {
            Vector3 point = _proxy.ToProxy(shipLocal);
            bool standing = currentUp != Vector3.zero;
            Surface face = Surface.None;
            Surface edge = Surface.None;
            Surface pushed = Surface.None;
            Surface any = Surface.None;
            float ledge = float.MaxValue;
            int count = _proxy.PhysicsScene.OverlapSphere(point, reach, _overlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!TryGetNearestPoint(_overlaps[i], point, out Surface found))
                    continue;
                any = Surface.Nearer(any, found);
                if (!standing || Vector3.Dot(found.Up, currentUp) >= SameSurfaceCosine)
                {
                    if (found.IsFace)
                        face = Surface.Nearer(face, found);
                    else
                        edge = Surface.Nearer(edge, found);
                    ledge = Mathf.Min(ledge, LedgeDistance(found, currentUp));
                }
                else if (found.IsFace && found.Distance <= pushReach && Vector3.Dot(found.Up, push) <= -PushCosine)
                {
                    pushed = Surface.Nearer(pushed, found);
                }
            }

            Surface best = any;
            if (pushed.Exists)
                best = pushed;
            else if (face.Exists)
                best = face;
            else if (edge.Exists)
                best = edge;
            up = best.Up;
            distance = best.Distance;
            if (!pushed.Exists && face.Exists && ledge >= distance - MaxLedge)
                distance = Mathf.Min(distance, ledge);
            return best.Exists;
        }

        /// <summary>
        /// The point of one collider nearest to a proxy-space point, as a surface. It counts as a
        /// face if the collider really faces that way there, and as an edge if the nearest point is
        /// on its rim. False if it isn't hull or the point is inside it.
        /// </summary>
        private bool TryGetNearestPoint(Collider hull, Vector3 point, out Surface found)
        {
            found = Surface.None;
            if (!_proxy.IsHullCollider(hull) || hull is MeshCollider { convex: false })
                return false;
            Vector3 away = point - Physics.ClosestPoint(point, hull, hull.transform.position, hull.transform.rotation);
            float distance = away.magnitude;
            if (distance < 0.0001f)
                return false;
            Vector3 up = away / distance;
            bool isFace = hull.Raycast(new Ray(point, -up), out RaycastHit hit, distance + 0.05f) && Vector3.Dot(hit.normal, up) >= FaceCosine;
            found = new Surface(up, distance, isFace);
            return true;
        }

        /// <summary>
        /// How far below the body, along its current up, something nearly underfoot is, so the body
        /// rises before it bumps into a small ledge. Infinite for anything off to the side.
        /// </summary>
        private static float LedgeDistance(in Surface found, Vector3 currentUp)
        {
            Vector3 away = found.Up * found.Distance;
            float height = Vector3.Dot(away, currentUp);
            return (away - currentUp * height).magnitude <= LedgeRadius ? height : float.MaxValue;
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

        /// <summary>
        /// True if a ball of this radius can go straight from one ship-local point to another
        /// without touching hull. Bodies don't block.
        /// </summary>
        public bool HasClearPath(Vector3 from, Vector3 to, float radius)
        {
            Vector3 origin = _proxy.ToProxy(from);
            Vector3 path = _proxy.ToProxy(to) - origin;
            int count = _proxy.PhysicsScene.SphereCast(origin, radius, path.normalized, _hits, path.magnitude, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_proxy.IsHullCollider(_hits[i].collider))
                    return false;
            }
            return true;
        }
    }
}
