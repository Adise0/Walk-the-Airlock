using System;
using UnityEngine;
using WTA.Ships;

namespace WTA.Hauler
{
    /// <summary>
    /// Finds a guard's way around one ship: straight to the goal if it can walk there, else through
    /// the ship's <see cref="GuardWaypoint"/> markers by the shortest route. Markers stand on both
    /// sides of doorways and along the outer edges of the hull, so every leg of a route is a
    /// straight walk.
    /// A leg works if nothing of the hull is in between and, outside, if there is hull to stand on
    /// all along it. That is checked against the real hull, so a closed door blocks the way and an
    /// open one doesn't, without anyone having to say so, and nobody walks across an open doorway
    /// on the outside.
    /// All points are ship-local, at the height of a guard's middle. Plain C#, one per guard,
    /// server only.
    /// New in the slice. A NavMesh can't do this: it knows no walking on walls and ceilings.
    /// </summary>
    public sealed class GuardNavigator
    {
        /// <summary>
        /// Radius of the ball that must fit along a leg, in metres. A little thinner than a guard,
        /// whose round body slides past edges.
        /// </summary>
        private const float PathRadius = 0.3f;

        /// <summary>
        /// How close to the inside of the ship a point needs no hull next to it, in metres. Guards
        /// on the outer hull are further away than this.
        /// </summary>
        private const float DoorwayMargin = 0.9f;

        /// <summary>
        /// How near hull must be underneath all along a leg outside, in metres. Guards hold on up
        /// to 1.4 m.
        /// </summary>
        private const float SupportReach = 1.2f;

        /// <summary>
        /// How deep in the hull's bounds "underneath" points to, in metres: less than the hull is
        /// thick, so that right at the edge of a doorway it still means the hull next to it.
        /// </summary>
        private const float SupportDepth = 0.2f;

        /// <summary>
        /// Distance between two checks for that, in metres.
        /// </summary>
        private const float SupportStep = 0.5f;

        /// <summary>
        /// How far from the hull someone may float and still be followed underneath, in metres.
        /// </summary>
        private const float FloaterReach = 15f;

        /// <summary>
        /// Markers whose legs are checked again on each request. With about 30 markers, an opened
        /// door is noticed within two seconds, about as long as it takes to open.
        /// </summary>
        private const int RefreshPerRequest = 3;

        /// <summary>
        /// Once this close to a marker, the guard finishes the walk to it before looking for a
        /// shorter way, in metres. Halfway over an edge it would otherwise see a way that it can
        /// only take once it is all the way over.
        /// </summary>
        private const float CommitDistance = 2.5f;

        /// <summary>
        /// How close to a marker counts as there, in metres.
        /// </summary>
        private const float ReachedDistance = 0.4f;

        /// <summary>
        /// Most requests a guard spends on finishing a walk, in case something is in the way there.
        /// About one and a half seconds.
        /// </summary>
        private const int MaxCommitRequests = 8;

        /// <summary>
        /// The ship.
        /// </summary>
        private readonly ShipRoot _ship;

        /// <summary>
        /// Height of a standing guard's middle above the hull, in metres.
        /// </summary>
        private readonly float _standingHeight;

        /// <summary>
        /// The markers.
        /// </summary>
        private readonly Vector3[] _points;

        /// <summary>
        /// Length of the leg between every two markers, or infinity where it doesn't work.
        /// </summary>
        private readonly float[,] _legs;

        /// <summary>
        /// Length of the way from each marker to the goal.
        /// </summary>
        private readonly float[] _lengths;

        /// <summary>
        /// Markers whose length is final.
        /// </summary>
        private readonly bool[] _done;

        /// <summary>
        /// The next marker whose legs are checked again.
        /// </summary>
        private int _refreshNext;

        /// <summary>
        /// The marker the guard is walking to, or -1.
        /// </summary>
        private int _current = -1;

        /// <summary>
        /// Requests it has spent on finishing the walk there.
        /// </summary>
        private int _commitRequests;

        /// <summary>
        /// Reads the ship's markers and measures the legs between them.
        /// </summary>
        public GuardNavigator(ShipRoot ship, float standingHeight)
        {
            _ship = ship;
            _standingHeight = standingHeight;
            GuardWaypoint[] markers = ship.GetComponentsInChildren<GuardWaypoint>();
            _points = new Vector3[markers.Length];
            for (int i = 0; i < markers.Length; i++)
                _points[i] = ship.transform.InverseTransformPoint(markers[i].transform.position);
            _legs = new float[markers.Length, markers.Length];
            _lengths = new float[markers.Length];
            _done = new bool[markers.Length];
            for (int i = 0; i < markers.Length; i++)
                MeasureLegs(i);
        }

        /// <summary>
        /// The next point to walk to on the way to a goal. False if there is no way. A goal floating
        /// outside is followed on the hull nearest to it.
        /// </summary>
        public bool TryGetNext(Vector3 from, Vector3 goal, out Vector3 next)
        {
            next = goal;
            for (int i = 0; i < RefreshPerRequest && i < _points.Length; i++)
            {
                MeasureLegs(_refreshNext);
                _refreshNext = (_refreshNext + 1) % _points.Length;
            }
            if (IsFinishing(from))
            {
                next = _points[_current];
                return true;
            }
            _current = -1;
            _commitRequests = 0;
            if (!TryGetStandingPoint(goal, out goal))
                return false;
            next = goal;
            float shortest = LegLength(from, goal);
            if (shortest < float.PositiveInfinity)
                return true;
            MeasureToGoal(goal);
            for (int i = 0; i < _points.Length; i++)
            {
                if (_lengths[i] >= shortest)
                    continue;
                float length = LegLength(from, _points[i]) + _lengths[i];
                if (length >= shortest)
                    continue;
                shortest = length;
                next = _points[i];
                _current = i;
            }
            return shortest < float.PositiveInfinity;
        }

        /// <summary>
        /// True if the guard is on the last bit to its marker and should go on.
        /// </summary>
        private bool IsFinishing(Vector3 from)
        {
            if (_current < 0)
                return false;
            float distance = Vector3.Distance(from, _points[_current]);
            if (distance < ReachedDistance || distance > CommitDistance || _commitRequests >= MaxCommitRequests)
                return false;
            _commitRequests++;
            return true;
        }

        /// <summary>
        /// Where a guard would stand to be at a goal: the goal itself inside, the nearest spot on
        /// the hull outside. False if it is too far out.
        /// </summary>
        private bool TryGetStandingPoint(Vector3 goal, out Vector3 standing)
        {
            standing = goal;
            if (_ship.Zones.IsInside(goal, DoorwayMargin))
                return true;
            if (!_ship.Zones.TryGetSurface(goal, FloaterReach, Vector3.zero, Vector3.zero, 0f, out Vector3 up, out float distance))
                return false;
            standing = goal - up * (distance - _standingHeight);
            return true;
        }

        /// <summary>
        /// Measures the legs from one marker to all others.
        /// </summary>
        private void MeasureLegs(int marker)
        {
            for (int i = 0; i < _points.Length; i++)
            {
                float length = LegLength(_points[marker], _points[i]);
                _legs[marker, i] = length;
                _legs[i, marker] = length;
            }
        }

        /// <summary>
        /// Works out the way from every marker to the goal, nearest first (Dijkstra).
        /// </summary>
        private void MeasureToGoal(Vector3 goal)
        {
            for (int i = 0; i < _points.Length; i++)
                _lengths[i] = LegLength(_points[i], goal);
            Array.Clear(_done, 0, _done.Length);
            for (int round = 0; round < _points.Length; round++)
            {
                int nearest = -1;
                for (int i = 0; i < _points.Length; i++)
                {
                    if (!_done[i] && (nearest < 0 || _lengths[i] < _lengths[nearest]))
                        nearest = i;
                }
                if (float.IsPositiveInfinity(_lengths[nearest]))
                    return;
                _done[nearest] = true;
                for (int i = 0; i < _points.Length; i++)
                    _lengths[i] = Mathf.Min(_lengths[i], _legs[i, nearest] + _lengths[nearest]);
            }
        }

        /// <summary>
        /// Length of the straight walk between two points, or infinity if it doesn't work.
        /// </summary>
        private float LegLength(Vector3 from, Vector3 to)
        {
            float distance = Vector3.Distance(from, to);
            if (distance < 0.01f)
                return distance;
            return _ship.Zones.HasClearPath(from, to, PathRadius) && IsSupported(from, to, distance) ? distance : float.PositiveInfinity;
        }

        /// <summary>
        /// True if a guard has something to stand on all along a leg: the part outside must have
        /// hull underneath.
        /// </summary>
        private bool IsSupported(Vector3 from, Vector3 to, float distance)
        {
            int steps = Mathf.CeilToInt(distance / SupportStep);
            for (int i = 1; i < steps; i++)
            {
                Vector3 point = Vector3.Lerp(from, to, i / (float)steps);
                if (!_ship.Zones.IsInside(point, DoorwayMargin) && !HasHullUnderneath(point))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// True if there is hull between a point outside and the ship. Hull off to the side, like
        /// the frame of an open doorway, doesn't count.
        /// ASSUMPTION: ships are roughly boxes, so "underneath" is straight toward their bounds.
        /// </summary>
        private bool HasHullUnderneath(Vector3 point)
        {
            Bounds core = _ship.HullBounds;
            core.Expand(-2f * SupportDepth);
            Vector3 down = core.ClosestPoint(point) - point;
            return _ship.Zones.TryRaycastHull(point, down.normalized, SupportReach, out _, out _);
        }
    }
}
