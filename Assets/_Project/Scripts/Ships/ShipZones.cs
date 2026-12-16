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
        /// How far apart the rays are that look for a wall to climb, in metres. Keeps people off posts
        /// and the edges of doorways.
        /// </summary>
        private const float ClimbHalfWidth = 0.3f;

        /// <summary>
        /// How much further away one part of a wall may be than the next, in metres.
        /// </summary>
        private const float WallUnevenness = 0.25f;

        /// <summary>
        /// Radius of the space looked at to see if someone can stand somewhere, in metres. Thinner
        /// than a body, so that brushing past something doesn't count as having no room.
        /// </summary>
        private const float RoomRadius = 0.25f;

        /// <summary>
        /// Rays used to find the faces on both sides of an edge.
        /// </summary>
        private const int RimRays = 8;

        /// <summary>
        /// How far beside an edge those rays aim, in metres.
        /// </summary>
        private const float RimStep = 0.05f;

        /// <summary>
        /// How far past an edge those rays go on, in metres.
        /// </summary>
        private const float RimDepth = 0.5f;

        /// <summary>
        /// How far an edge may be from the plane of a face that meets at it, in metres.
        /// </summary>
        private const float RimTolerance = 0.02f;

        /// <summary>
        /// How far past the rim of a narrow opening the boots still hold on, in metres: enough to walk
        /// across one.
        /// </summary>
        private const float RimOverhang = 0.95f;

        /// <summary>
        /// The same for someone who wants to go into the opening.
        /// </summary>
        private const float StepInOverhang = 0.3f;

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
        /// Reused buffer for what stands in the way of a body, used while the other one is being read.
        /// </summary>
        private readonly Collider[] _blockers = new Collider[MaxOverlaps];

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

        /// <summary>
        /// Doors to the outside.
        /// </summary>
        private ShipDoor[] _outsideDoors;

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
            _outsideDoors = System.Array.FindAll(GetComponentsInChildren<ShipDoor>(true), door => door.LeadsOutside);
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
        /// True if someone floating at a ship-local point has to stand up, head toward the ship's
        /// top, to fit through a door to the outside they are in or going into.
        /// </summary>
        public bool IsInNarrowDoorway(Vector3 shipLocal, Vector3 velocity, float height)
        {
            foreach (ShipDoor door in _outsideDoors)
            {
                if (door.NeedsStandingUp(shipLocal, velocity, height))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// Finds the hull surface magboots stand on: which way it faces and how far it is. False
        /// if no hull is within reach.
        /// Standing already (the current up isn't zero), the surface stays the one facing roughly
        /// that way, however close other walls are. At the rim of an opening too narrow to stand in,
        /// like a small airlock, the body stays as it is and walks across instead of wrapping onto its
        /// side, or the boots let go if it wants to step in. Only pushing into a wall right next to the body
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
                if (score < anyScore && CanStandOn(found, point, query.BodyHeight))
                {
                    anyScore = score;
                    any = found;
                }
                if (sameWay)
                {
                    if (found.IsFace && Vector3.Dot(found.Up, currentUp) >= SameFaceCosine)
                        face = Surface.Nearer(face, found);
                    else if (found.IsFace && found.Distance < slanted.Distance && HasRoom(point - found.Up * found.Distance, found.Up, query.BodyHeight))
                        slanted = found;
                    else if (!found.IsFace)
                        edge = Surface.Nearer(edge, found);
                    ledge = Mathf.Min(ledge, LedgeDistance(found, currentUp));
                }
            }

            Surface pushed = Surface.None;
            pushesWall = standing && TryGetPushedWall(query, point, out pushed);
            bool climbs = pushesWall && query.MayClimb;
            Surface best = any;
            if (climbs)
                best = pushed;
            else if (face.Exists)
                best = face;
            else if (slanted.Exists)
                best = slanted;
            else if (edge.Exists && TryGetOpenEdge(count, point, currentUp, query.BodyHeight, out Surface open))
                best = open;
            else if (edge.Exists && TryGetOverhang(edge, currentUp, query.StepsIn ? StepInOverhang : RimOverhang, out Surface overhang))
                best = overhang;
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
        /// True if a surface newly stepped onto leaves room to stand, and isn't the rim of a narrow
        /// opening.
        /// </summary>
        private bool CanStandOn(in Surface found, Vector3 point, float height)
        {
            return HasRoom(point - found.Up * found.Distance, found.Up, height)
                && (found.IsFace || !IsNarrowRim(found, point, Vector3.zero, height));
        }

        /// <summary>
        /// The nearest edge among the first <paramref name="count"/> overlaps that the body can roll
        /// over: facing roughly the way it stands, and not the rim of a narrow opening.
        /// </summary>
        private bool TryGetOpenEdge(int count, Vector3 point, Vector3 currentUp, float height, out Surface open)
        {
            open = Surface.None;
            for (int i = 0; i < count; i++)
            {
                if (!_proxy.HasBootGrip(_overlaps[i]) || !TryGetNearestPoint(_overlaps[i], point, out Surface found))
                    continue;
                if (found.Distance < open.Distance && Vector3.Dot(found.Up, currentUp) >= SameSurfaceCosine && !IsNarrowRim(found, point, currentUp, height))
                    open = found;
            }
            return open.Exists;
        }

        /// <summary>
        /// The surface stood on, carried on past its edge. False once the body is further out than
        /// <paramref name="furthest"/>.
        /// </summary>
        private static bool TryGetOverhang(in Surface edge, Vector3 currentUp, float furthest, out Surface overhang)
        {
            Vector3 away = edge.Up * edge.Distance;
            float height = Vector3.Dot(away, currentUp);
            overhang = new Surface(currentUp, height, false);
            return (away - currentUp * height).magnitude <= furthest;
        }

        /// <summary>
        /// Finds the wall the body pushes straight into: three rays next to each other at waist height,
        /// of which two must meet the same wall with room to stand on it. So a wall still counts next
        /// to its end, behind a trim or above a kick plate, and a post or the edge of a door
        /// doesn't. The direction is compared along the surface stood on, so a leaning wall counts too.
        /// </summary>
        private bool TryGetPushedWall(in SurfaceQuery query, Vector3 point, out Surface wall)
        {
            wall = Surface.None;
            Vector3 push = Vector3.ProjectOnPlane(query.Push, query.CurrentUp).normalized;
            if (push == Vector3.zero)
                return false;
            Vector3 side = Vector3.Cross(query.CurrentUp, push) * ClimbHalfWidth;
            Surface middle = GetWallAhead(query, point, push);
            Surface left = GetWallAhead(query, point - side, push);
            Surface right = GetWallAhead(query, point + side, push);
            if (IsSameWall(middle, left) || IsSameWall(middle, right))
                wall = middle;
            else if (IsSameWall(left, right))
                wall = Surface.Nearer(left, right);
            return wall.Exists && HasRoom(point + push * wall.Distance, wall.Up, query.BodyHeight);
        }

        /// <summary>
        /// The nearest hull with grip straight ahead of a proxy-space point, if the push goes squarely
        /// enough into it. Its distance is along the push.
        /// </summary>
        private Surface GetWallAhead(in SurfaceQuery query, Vector3 point, Vector3 push)
        {
            Surface nearest = Surface.None;
            int count = _proxy.PhysicsScene.Raycast(point, push, _hits, query.PushReach, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_hits[i].distance < nearest.Distance && _proxy.HasBootGrip(_hits[i].collider))
                    nearest = new Surface(_hits[i].normal, _hits[i].distance, true);
            }
            if (!nearest.Exists || Vector3.Dot(nearest.Up, query.CurrentUp) >= SameFaceCosine)
                return Surface.None;
            Vector3 away = Vector3.ProjectOnPlane(nearest.Up, query.CurrentUp).normalized;
            return Vector3.Dot(away, push) <= -query.PushCosine ? nearest : Surface.None;
        }

        /// <summary>
        /// True if two rays met the same wall, give or take a panel or a rib.
        /// </summary>
        private static bool IsSameWall(in Surface a, in Surface b)
        {
            return a.Exists && b.Exists && Mathf.Abs(a.Distance - b.Distance) <= WallUnevenness && Vector3.Dot(a.Up, b.Up) >= SameFaceCosine;
        }

        /// <summary>
        /// True if someone of this height can stand up at a proxy-space point of a surface facing
        /// <paramref name="up"/>. Small ledges at the feet and doors don't count. Always true for a
        /// height of zero.
        /// </summary>
        private bool HasRoom(Vector3 foot, Vector3 up, float height)
        {
            if (height <= 0f)
                return true;
            int count = _proxy.PhysicsScene.OverlapCapsule(foot + up * (MaxLedge + RoomRadius), foot + up * (height - RoomRadius), RoomRadius, _blockers, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                if (_proxy.IsHullCollider(_blockers[i]) && !_proxy.IsMoving(_blockers[i]))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// True if an edge leads onto a face without room to stand, like the rim of a doorway narrower
        /// than a person is tall. The faces on both sides of the edge are found with rays just past it;
        /// those facing the same way as <paramref name="currentUp"/> are already stood on and don't count,
        /// and neither do other faces that just happen to be near.
        /// Also true for an edge hidden behind other hull, as nobody can step onto that.
        /// </summary>
        private bool IsNarrowRim(in Surface edge, Vector3 point, Vector3 currentUp, float height)
        {
            if (height <= 0f)
                return false;
            Vector3 rim = point - edge.Up * edge.Distance;
            Vector3 across = Vector3.Cross(edge.Up, Mathf.Abs(edge.Up.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            bool visible = false;
            for (int i = 0; i < RimRays; i++)
            {
                Vector3 target = rim + Quaternion.AngleAxis(360f * i / RimRays, edge.Up) * across * RimStep;
                Vector3 direction = (target - point).normalized;
                if (!TryRaycastHull(_proxy.ToShipLocal(point), direction, edge.Distance + RimDepth, out Vector3 hit, out Vector3 normal))
                    continue;
                if (Mathf.Abs(Vector3.Dot(_proxy.ToProxy(hit) - rim, normal)) > RimTolerance)
                    continue;
                visible = true;
                if (Vector3.Dot(normal, currentUp) < SameSurfaceCosine && !HasRoom(_proxy.ToProxy(hit), normal, height))
                    return true;
            }
            return !visible;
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
