using System.Collections.Generic;
using UnityEngine;
using WTA.Core;
using WTA.Ships;

namespace WTA.Hauler
{
    /// <summary>
    /// Every way guards can walk on one ship: the <see cref="GuardWaypoint"/> markers and the
    /// straight legs between them. The hull never changes, so the legs are measured once, when the
    /// server starts. Doors do change, so a leg only remembers which doors it goes through and which
    /// it walks on top of, and whether those let a guard pass is looked up each time.
    /// Inside, a leg needs room for a whole guard and a floor (or a stair) all along it; outside it
    /// needs hull close by to hold on to.
    /// All points are ship-local, at the height of a guard's middle. Plain C#, server only. Made by
    /// <see cref="GuardSpawner"/>, shared by every guard's <see cref="GuardNavigator"/>.
    /// New in the slice. A NavMesh can't do this: it knows no walking on walls and ceilings.
    /// </summary>
    public sealed class GuardRoutes
    {
        /// <summary>
        /// Longest leg, in metres. Keeps the number of checks down.
        /// </summary>
        private const float MaxLeg = 25f;

        /// <summary>
        /// Radius that must fit along a leg, in metres. Just thinner than a guard.
        /// </summary>
        private const float PathRadius = 0.38f;

        /// <summary>
        /// The same for a short leg from a guard or to someone it follows, in metres. Thinner, because
        /// they may lean against something, and their round bodies slide past edges.
        /// </summary>
        private const float LooseRadius = 0.25f;

        /// <summary>
        /// How far above and below a guard's middle a leg must be free as well, in metres. Leaves out
        /// what it can step over.
        /// </summary>
        private const float PathHalfHeight = 0.35f;

        /// <summary>
        /// How far below a guard's middle the floor may be, in metres. More than standing height, for
        /// the bends at the ends of stairs.
        /// </summary>
        private const float FloorReach = 1.4f;

        /// <summary>
        /// How near the hull must be all along a leg outside, in metres. A little less than guards
        /// hold on to.
        /// </summary>
        private const float HullReach = 1.3f;

        /// <summary>
        /// The same for a short leg from a guard or to someone it follows, in metres: all that guards
        /// hold on to.
        /// </summary>
        private const float LooseReach = 1.4f;

        /// <summary>
        /// Longest such leg, in metres.
        /// </summary>
        private const float LooseLeg = 3f;

        /// <summary>
        /// Distance between two checks for floor or hull, in metres.
        /// </summary>
        private const float SupportStep = 0.5f;

        /// <summary>
        /// How far in from its frame a doorway counts as something to fall into, in metres. Nearer to
        /// the frame a guard can hold on to that.
        /// </summary>
        private const float DoorwayEdge = 1f;

        /// <summary>
        /// How far from the hull someone may float and still be followed underneath, in metres.
        /// </summary>
        private const float FloaterReach = 15f;

        /// <summary>
        /// How far above the floor someone may be and still be followed underneath, in metres.
        /// </summary>
        private const float JumperReach = 9f;

        /// <summary>
        /// How much longer than a walk the same distance counts if it can only be seen across: enough
        /// for a guard to prefer walking up to the nearest spot.
        /// </summary>
        private const float SightDetour = 4f;

        /// <summary>
        /// A walk from one marker to another.
        /// </summary>
        public readonly struct Leg
        {
            /// <summary>
            /// The marker it leads to.
            /// </summary>
            public readonly int To;

            /// <summary>
            /// Its length, in metres.
            /// </summary>
            public readonly float Length;

            /// <summary>
            /// The doors it goes through.
            /// </summary>
            public readonly ShipDoor[] Through;

            /// <summary>
            /// The doors it walks on top of.
            /// </summary>
            public readonly ShipDoor[] Over;

            /// <summary>
            /// A leg to a marker.
            /// </summary>
            public Leg(int to, float length, ShipDoor[] through, ShipDoor[] over)
            {
                To = to;
                Length = length;
                Through = through;
                Over = over;
            }
        }

        /// <summary>
        /// The ship.
        /// </summary>
        private readonly ShipRoot _ship;

        /// <summary>
        /// Height of a standing guard's middle above what it stands on, in metres.
        /// </summary>
        private readonly float _standingHeight;

        /// <summary>
        /// The ship's doors.
        /// </summary>
        private readonly ShipDoor[] _doors;

        /// <summary>
        /// The markers.
        /// </summary>
        private readonly Vector3[] _points;

        /// <summary>
        /// The legs from each marker.
        /// </summary>
        private readonly Leg[][] _legs;

        /// <summary>
        /// The doors the leg being measured goes through.
        /// </summary>
        private readonly List<ShipDoor> _through = new();

        /// <summary>
        /// The doors the leg being measured walks on top of.
        /// </summary>
        private readonly List<ShipDoor> _over = new();

        /// <summary>
        /// Reads the ship's markers and measures every leg between them.
        /// </summary>
        public GuardRoutes(ShipRoot ship, float standingHeight)
        {
            _ship = ship;
            _standingHeight = standingHeight;
            _doors = ship.GetComponentsInChildren<ShipDoor>();
            GuardWaypoint[] markers = ship.GetComponentsInChildren<GuardWaypoint>();
            _points = new Vector3[markers.Length];
            List<Leg>[] legs = new List<Leg>[markers.Length];
            for (int i = 0; i < markers.Length; i++)
            {
                _points[i] = ship.transform.InverseTransformPoint(markers[i].transform.position);
                legs[i] = new List<Leg>();
            }
            for (int i = 0; i < _points.Length; i++)
            {
                for (int j = 0; j < i; j++)
                {
                    float length = Measure(_points[i], _points[j], PathRadius, HullReach);
                    if (float.IsPositiveInfinity(length))
                        continue;
                    ShipDoor[] through = _through.ToArray();
                    ShipDoor[] over = _over.ToArray();
                    legs[i].Add(new Leg(j, length, through, over));
                    legs[j].Add(new Leg(i, length, through, over));
                }
            }
            _legs = System.Array.ConvertAll(legs, list => list.ToArray());
        }

        /// <summary>
        /// How many markers there are.
        /// </summary>
        public int Count => _points.Length;

        /// <summary>
        /// Where a marker is.
        /// </summary>
        public Vector3 GetPoint(int marker)
        {
            return _points[marker];
        }

        /// <summary>
        /// The legs from a marker.
        /// </summary>
        public Leg[] GetLegs(int marker)
        {
            return _legs[marker];
        }

        /// <summary>
        /// True if the doors on a leg let a guard pass right now.
        /// </summary>
        public bool IsOpen(in Leg leg)
        {
            return ArePassable(leg.Through, leg.Over);
        }

        /// <summary>
        /// Length of the straight walk between two points, at least one of them not a marker, or
        /// infinity if it doesn't work right now.
        /// </summary>
        public float GetLength(Vector3 from, Vector3 to)
        {
            float length = Measure(from, to, PathRadius, HullReach);
            if (float.IsPositiveInfinity(length) && Vector3.Distance(from, to) < LooseLeg)
                length = Measure(from, to, LooseRadius, LooseReach);
            return ArePassable(_through, _over) ? length : float.PositiveInfinity;
        }

        /// <summary>
        /// Roughly how long the way from a marker to a goal is that nobody can walk up to, like one
        /// behind a desk, or infinity if the goal isn't in sight from there.
        /// </summary>
        public float GetSightLength(int marker, Vector3 goal)
        {
            float distance = Vector3.Distance(_points[marker], goal);
            return distance <= MaxLeg && _ship.Zones.HasLineOfSight(_points[marker], goal) ? distance * SightDetour : float.PositiveInfinity;
        }

        /// <summary>
        /// Where a guard would stand to be at a goal: on the floor below it inside, on the hull
        /// nearest to it outside. False if it is too far out.
        /// </summary>
        public bool TryGetStandingPoint(Vector3 goal, out Vector3 standing)
        {
            standing = goal;
            Vector3 gravity = _ship.Zones.GetGravity(goal);
            if (gravity != Vector3.zero)
            {
                Vector3 down = gravity.normalized;
                if (_ship.Zones.TryRaycastHull(goal, down, JumperReach, out Vector3 floor, out _))
                    standing = floor - down * _standingHeight;
                return true;
            }
            if (!_ship.Zones.TryGetNearestSurface(goal, FloaterReach, out Vector3 up, out float distance))
                return false;
            standing = goal - up * (distance - _standingHeight);
            return true;
        }

        /// <summary>
        /// Length of the straight walk between two points if every door on it let guards pass, or
        /// infinity if it doesn't work at all. Leaves those doors in <see cref="_through"/> and
        /// <see cref="_over"/>.
        /// </summary>
        private float Measure(Vector3 from, Vector3 to, float radius, float reach)
        {
            _through.Clear();
            _over.Clear();
            float distance = Vector3.Distance(from, to);
            if (distance < 0.01f)
                return distance;
            if (distance > MaxLeg)
                return float.PositiveInfinity;
            Vector3 gravity = _ship.Zones.GetGravity(from);
            bool walks = gravity != Vector3.zero && gravity == _ship.Zones.GetGravity(to);
            Vector3 halfHeight = walks ? -gravity.normalized * PathHalfHeight : Vector3.zero;
            if (!_ship.Zones.HasClearPath(from, to, halfHeight, radius))
                return float.PositiveInfinity;
            Ray ray = new(from, to - from);
            foreach (ShipDoor door in _doors)
            {
                if (door.Doorway.IntersectRay(ray, out float along) && along <= distance)
                    _through.Add(door);
            }
            int steps = Mathf.CeilToInt(distance / SupportStep);
            for (int i = 0; i <= steps; i++)
            {
                if (!IsSupported(Vector3.Lerp(from, to, i / (float)steps), reach))
                    return float.PositiveInfinity;
            }
            return distance;
        }

        /// <summary>
        /// True if a guard has something to stand on at a point, or outside, hull within reach. If that is a door, it is added to
        /// <see cref="_over"/>.
        /// </summary>
        private bool IsSupported(Vector3 point, float reach)
        {
            Vector3 gravity = _ship.Zones.GetGravity(point);
            if (gravity == Vector3.zero)
            {
                foreach (ShipDoor door in _doors)
                {
                    if (!_through.Contains(door) && IsOnTop(door.Doorway, point))
                        AddOver(door);
                }
                return _ship.Zones.IsNearHull(point, reach);
            }
            Vector3 down = gravity.normalized;
            if (_ship.Zones.TryRaycastHull(point, down, FloorReach, out _, out _, out bool moves) && !moves)
                return true;
            foreach (ShipDoor door in _doors)
            {
                if (!door.Doorway.IntersectRay(new Ray(point, down), out float depth) || depth > FloorReach)
                    continue;
                AddOver(door);
                return true;
            }
            return false;
        }

        /// <summary>
        /// True if a point outside is just above the open middle of a doorway.
        /// </summary>
        private static bool IsOnTop(Bounds doorway, Vector3 point)
        {
            Vector3 half = doorway.extents;
            int through = half.x < half.y ? (half.x < half.z ? 0 : 2) : (half.y < half.z ? 1 : 2);
            Vector3 offset = point - doorway.center;
            for (int axis = 0; axis < 3; axis++)
            {
                float reach = axis == through ? half[axis] + HullReach + DoorwayEdge : half[axis] - DoorwayEdge;
                if (Mathf.Abs(offset[axis]) > reach)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Adds a door the leg being measured walks on top of.
        /// </summary>
        private void AddOver(ShipDoor door)
        {
            if (!_over.Contains(door))
                _over.Add(door);
        }

        /// <summary>
        /// True if a guard can go through and over these doors right now. Automatic doors open for
        /// guards; those with a switch they leave alone.
        /// </summary>
        private static bool ArePassable(IReadOnlyList<ShipDoor> through, IReadOnlyList<ShipDoor> over)
        {
            for (int i = 0; i < through.Count; i++)
            {
                if (!through[i].IsAutomatic && (!through[i].IsOpen || through[i].GetProgress(SimClock.SimTick) < 1f))
                    return false;
            }
            for (int i = 0; i < over.Count; i++)
            {
                if (over[i].IsOpen || over[i].GetProgress(SimClock.SimTick) > 0f)
                    return false;
            }
            return true;
        }
    }
}
