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
        /// Where the search for the nearest hull starts, in metres.
        /// </summary>
        private const float FirstReach = 1.5f;

        /// <summary>
        /// Most colliders one proxy overlap can return.
        /// </summary>
        private const int MaxOverlaps = 256;

        /// <summary>
        /// Cosine of the angle within which a surface counts as the one already stood on: 60°.
        /// </summary>
        private const float SameSurfaceCosine = 0.5f;

        /// <summary>
        /// Cosine of the angle within which a face simply continues the one stood on: about 18°.
        /// Anything steeper, like the slanted foot of a wall, is only taken once that one ends.
        /// </summary>
        private const float SameFaceCosine = 0.95f;

        /// <summary>
        /// How much more the feet count than the waist when a first surface is picked. Above 1, so
        /// that a floor stood on wins from a wall that is touched.
        /// </summary>
        private const float FeetWeight = 1.5f;

        /// <summary>
        /// How far to both sides a wall must go on to be climbed, in metres. Keeps people off the
        /// edges of doorways.
        /// </summary>
        private const float ClimbHalfWidth = 0.3f;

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

        /// <summary>
        /// The ladders under this ship.
        /// </summary>
        private LadderVolume[] _ladders;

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
            _ladders = GetComponentsInChildren<LadderVolume>(true);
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
        /// The artificial gravity at a ship-local point now, as a ship-local acceleration. Zero
        /// outside every gravity zone. For guards, whose ship never switches its zones; what is
        /// simulated in a replayed tick must ask for that tick instead.
        /// </summary>
        public Vector3 GetGravity(Vector3 shipLocal)
        {
            return GetGravity(shipLocal, long.MaxValue);
        }

        /// <summary>
        /// The artificial gravity at a ship-local point at a tick, as a ship-local acceleration.
        /// Zero outside every gravity zone, and in zones that were switched off then.
        /// </summary>
        public Vector3 GetGravity(Vector3 shipLocal, long tick)
        {
            foreach (GravityZone zone in _gravityZones)
            {
                if (zone.IsOnAt(tick) && zone.Contains(shipLocal, 0f))
                    return zone.Gravity;
            }
            return Vector3.zero;
        }

        /// <summary>
        /// Finds the ladder that feet at a ship-local point are on, within a margin in metres.
        /// </summary>
        public bool TryGetLadder(Vector3 feet, float margin, out LadderVolume ladder)
        {
            foreach (LadderVolume candidate in _ladders)
            {
                if (!candidate.Contains(feet, margin))
                    continue;
                ladder = candidate;
                return true;
            }
            ladder = null;
            return false;
        }

        /// <summary>
        /// The hull nearest to a ship-local point: which way is away from it there, and how far it is.
        /// For someone floating, up to <paramref name="reach"/> away. It searches wider and wider,
        /// because around a big ship more hull is within a wide reach than one search can hold, and
        /// the nearest might be missing.
        /// </summary>
        public bool TryGetNearestSurface(Vector3 point, float reach, out Vector3 up, out float distance)
        {
            up = Vector3.up;
            distance = float.MaxValue;
            for (float step = FirstReach; step < reach * 2f; step *= 2f)
            {
                if (TryGetSurface(new SurfaceQuery { Point = point, Reach = Mathf.Min(step, reach) }, out up, out distance, out _))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Finds the hull surface magboots stand on: which way it faces and how far it is. False
        /// if no hull is within reach.
        /// Standing already (the current up isn't zero), the surface stays the one facing roughly
        /// that way, however close other walls are. Only pushing into a wall right next to the body
        /// moves over to it, and only if the caller allows it; <paramref name="pushesWall"/> says
        /// that someone is pushing. Otherwise the surface nearest to the body is taken, counting
        /// from the feet rather than the waist.
        /// A face squarely below beats edges, so seams between flat pieces and small ledges don't
        /// tilt anyone. With only an edge left (walking off the end of a wall), "up" points from
        /// the edge to the body and turns smoothly around it onto the next face.
        /// Hull without grip (<see cref="NoBootGrip"/>) is only ever stepped over. Concave
        /// (non-convex) mesh colliders give no closest point and are ignored. The proxy
        /// offset is a pure translation, so directions need no conversion back to ship-local.
        /// </summary>
        public bool TryGetSurface(in SurfaceQuery query, out Vector3 up, out float distance, out bool pushesWall)
        {
            Vector3 point = _proxy.ToProxy(query.Point);
            Vector3 currentUp = query.CurrentUp;
            bool standing = currentUp != Vector3.zero;
            Surface face = Surface.None;
            Surface slanted = Surface.None;
            Surface edge = Surface.None;
            Surface pushed = Surface.None;
            Surface any = Surface.None;
            float anyScore = float.MaxValue;
            float ledge = float.MaxValue;
            int count = _proxy.PhysicsScene.OverlapSphere(point, query.Reach, _overlaps, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (!TryGetNearestPoint(_overlaps[i], point, out Surface found))
                    continue;
                bool sameWay = standing && Vector3.Dot(found.Up, currentUp) >= SameSurfaceCosine;
                if (!_proxy.HasBootGrip(_overlaps[i]))
                {
                    if (sameWay)
                        ledge = Mathf.Min(ledge, LedgeDistance(found, currentUp));
                    continue;
                }
                float score = found.Distance - Mathf.Max(0f, Vector3.Dot(found.Up, query.Standing)) * FeetWeight;
                if (score < anyScore)
                {
                    anyScore = score;
                    any = found;
                }
                if (sameWay)
                {
                    if (found.IsFace && Vector3.Dot(found.Up, currentUp) >= SameFaceCosine)
                        face = Surface.Nearer(face, found);
                    else if (found.IsFace)
                        slanted = Surface.Nearer(slanted, found);
                    else
                        edge = Surface.Nearer(edge, found);
                    ledge = Mathf.Min(ledge, LedgeDistance(found, currentUp));
                }
                if (standing && found.Distance < pushed.Distance && IsPushed(found, query, point))
                    pushed = found;
            }

            pushesWall = pushed.Exists;
            bool climbs = pushesWall && query.MayClimb;
            Surface best = any;
            if (climbs)
                best = pushed;
            else if (face.Exists)
                best = face;
            else if (slanted.Exists)
                best = slanted;
            else if (edge.Exists)
                best = edge;
            up = best.Up;
            distance = best.Distance;
            if (!climbs && face.Exists && ledge >= distance - MaxLedge)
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
        /// True if the body pushes straight into a surface that stands up from the one it is on, and
        /// that surface is wide enough to walk on. The direction is compared along the surface stood
        /// on, so the slanted foot of a wall counts like the wall.
        /// </summary>
        private bool IsPushed(in Surface found, in SurfaceQuery query, Vector3 point)
        {
            if (!found.IsFace || found.Distance > query.PushReach || Vector3.Dot(found.Up, query.CurrentUp) >= SameFaceCosine)
                return false;
            Vector3 away = Vector3.ProjectOnPlane(found.Up, query.CurrentUp).normalized;
            if (Vector3.Dot(away, query.Push) > -query.PushCosine)
                return false;
            Vector3 side = Vector3.Cross(query.CurrentUp, away) * ClimbHalfWidth;
            return GoesOn(found, point + side) && GoesOn(found, point - side);
        }

        /// <summary>
        /// True if a surface is also there as seen from a proxy-space point beside the body.
        /// </summary>
        private bool GoesOn(in Surface found, Vector3 point)
        {
            return TryRaycastHull(_proxy.ToShipLocal(point), -found.Up, found.Distance + 0.1f, out _, out Vector3 normal)
                && Vector3.Dot(normal, found.Up) >= FaceCosine;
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
            return TryRaycastHull(from, direction, distance, out point, out normal, out _);
        }

        /// <summary>
        /// The same, and whether the hull hit is part of a door (<paramref name="moves"/>).
        /// </summary>
        public bool TryRaycastHull(Vector3 from, Vector3 direction, float distance, out Vector3 point, out Vector3 normal, out bool moves)
        {
            point = Vector3.zero;
            normal = Vector3.up;
            moves = false;
            float nearest = float.MaxValue;
            int count = _proxy.PhysicsScene.Raycast(_proxy.ToProxy(from), direction, _hits, distance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].distance >= nearest || !_proxy.IsHullCollider(_hits[i].collider))
                    continue;
                nearest = _hits[i].distance;
                point = _proxy.ToShipLocal(_hits[i].point);
                normal = _hits[i].normal;
                moves = _proxy.IsMoving(_hits[i].collider);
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
        /// True if a capsule of this radius can go straight from one ship-local point to another
        /// without touching hull. <paramref name="halfHeight"/> leads from its middle to the centre
        /// of its upper end; zero makes it a ball. Bodies and doors don't block.
        /// </summary>
        public bool HasClearPath(Vector3 from, Vector3 to, Vector3 halfHeight, float radius)
        {
            Vector3 origin = _proxy.ToProxy(from);
            Vector3 path = _proxy.ToProxy(to) - origin;
            int count = _proxy.PhysicsScene.CapsuleCast(origin + halfHeight, origin - halfHeight, radius, path.normalized, _hits, path.magnitude, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_proxy.IsHullCollider(_hits[i].collider) && !_proxy.IsMoving(_hits[i].collider))
                    return false;
            }
            return true;
        }
    }
}
