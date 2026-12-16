using System;
using UnityEngine;

namespace WTA.Hauler
{
    /// <summary>
    /// Finds one guard's way around its ship: straight to the goal if it can walk there, else
    /// through the markers of <see cref="GuardRoutes"/> by the shortest route that the doors allow
    /// right now.
    /// All points are ship-local, at the height of a guard's middle. Plain C#, one per guard,
    /// server only.
    /// New in the slice.
    /// </summary>
    public sealed class GuardNavigator
    {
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
        /// How close to a marker a leg from there starts, in metres. More than a guard walks between
        /// two requests.
        /// </summary>
        private const float LegStartDistance = 1.2f;

        /// <summary>
        /// Most requests a guard spends on finishing a walk, in case something is in the way there.
        /// About one and a half seconds.
        /// </summary>
        private const int MaxCommitRequests = 8;

        /// <summary>
        /// Requests without getting closer to a marker after which a guard gives up on it, about four
        /// seconds. Long enough to wait for an airlock.
        /// </summary>
        private const int StuckRequests = 20;

        /// <summary>
        /// Requests for which it then looks for a way without that marker, about ten seconds.
        /// </summary>
        private const int AvoidRequests = 50;

        /// <summary>
        /// How much closer counts as getting closer, in metres.
        /// </summary>
        private const float ProgressDistance = 0.3f;

        /// <summary>
        /// The ship's ways.
        /// </summary>
        private readonly GuardRoutes _routes;

        /// <summary>
        /// Length of the way from each marker to the goal.
        /// </summary>
        private readonly float[] _lengths;

        /// <summary>
        /// The marker after each one on that way, or -1 where the goal comes next.
        /// </summary>
        private readonly int[] _after;

        /// <summary>
        /// Markers whose length is final.
        /// </summary>
        private readonly bool[] _done;

        /// <summary>
        /// The marker the guard is walking to, or -1.
        /// </summary>
        private int _current = -1;

        /// <summary>
        /// Requests it has spent on finishing the walk there.
        /// </summary>
        private int _commitRequests;

        /// <summary>
        /// Requests left for which each marker is avoided.
        /// </summary>
        private readonly int[] _avoid;

        /// <summary>
        /// The marker at the start of the leg it is on.
        /// </summary>
        private int _legFrom = -1;

        /// <summary>
        /// The marker at the end of that leg, or -1 if it isn't on one.
        /// </summary>
        private int _legTo = -1;

        /// <summary>
        /// The last marker it was sent to, or -1.
        /// </summary>
        private int _sentTo = -1;

        /// <summary>
        /// The closest it has come to that marker, in metres.
        /// </summary>
        private float _closest;

        /// <summary>
        /// Requests since it last came closer.
        /// </summary>
        private int _waited;

        /// <summary>
        /// A navigator for one guard.
        /// </summary>
        public GuardNavigator(GuardRoutes routes)
        {
            _routes = routes;
            _lengths = new float[routes.Count];
            _after = new int[routes.Count];
            _done = new bool[routes.Count];
            _avoid = new int[routes.Count];
        }

        /// <summary>
        /// The next point to walk to on the way to a goal. False if there is no way. A goal floating
        /// outside is followed on the hull nearest to it.
        /// </summary>
        public bool TryGetNext(Vector3 from, Vector3 goal, out Vector3 next)
        {
            for (int i = 0; i < _avoid.Length; i++)
                _avoid[i] = Mathf.Max(0, _avoid[i] - 1);
            bool found = TryFindNext(from, goal, out next);
            CheckProgress(from);
            return found;
        }

        /// <summary>
        /// Finds the next point to walk to.
        /// </summary>
        private bool TryFindNext(Vector3 from, Vector3 goal, out Vector3 next)
        {
            next = goal;
            if (IsFinishing(from))
            {
                next = _routes.GetPoint(_current);
                return true;
            }
            _current = -1;
            _commitRequests = 0;
            if (!_routes.TryGetStandingPoint(goal, out goal))
                return false;
            next = goal;
            if (_routes.GetLength(from, goal) < float.PositiveInfinity)
                return true;
            return TryFindMarker(from, goal, false, ref next) || TryFindMarker(from, goal, true, ref next);
        }

        /// <summary>
        /// Finds the marker to walk to next. With <paramref name="inSight"/> the route ends at a
        /// marker from where the goal can be seen, for goals that can't be walked up to.
        /// </summary>
        private bool TryFindMarker(Vector3 from, Vector3 goal, bool inSight, ref Vector3 next)
        {
            float shortest = float.PositiveInfinity;
            MeasureToGoal(goal, inSight);
            for (int i = 0; i < _lengths.Length; i++)
            {
                Vector3 point = _routes.GetPoint(i);
                if (_avoid[i] > 0 || _lengths[i] + Vector3.Distance(from, point) >= shortest)
                    continue;
                float length = _routes.GetLength(from, point) + _lengths[i];
                if (length >= shortest)
                    continue;
                shortest = length;
                next = point;
                _current = i;
            }
            if (IsOnLeg(shortest))
            {
                _current = _legTo;
                next = _routes.GetPoint(_legTo);
                return true;
            }
            if (float.IsPositiveInfinity(shortest))
                return false;
            if (Vector3.Distance(from, next) < ReachedDistance)
                GoOn(goal, inSight, ref next);
            RememberLeg(from);
            return true;
        }

        /// <summary>
        /// True if the guard is on its way from one marker to the next and, a little beside the
        /// straight line, finds no way but back, although the way on is still the right one.
        /// </summary>
        private bool IsOnLeg(float shortest)
        {
            if (_legTo < 0 || _avoid[_legTo] > 0 || float.IsPositiveInfinity(_lengths[_legTo]))
                return false;
            return float.IsPositiveInfinity(shortest) || _current == _legFrom && _after[_legFrom] == _legTo;
        }

        /// <summary>
        /// Notes the leg it is on when it goes from the marker it was sent to, to another.
        /// </summary>
        private void RememberLeg(Vector3 from)
        {
            if (_current >= 0 && _current == _legTo)
                return;
            bool starts = _current >= 0 && _sentTo >= 0 && _current != _sentTo && Vector3.Distance(from, _routes.GetPoint(_sentTo)) < LegStartDistance;
            _legFrom = _sentTo;
            _legTo = starts ? _current : -1;
        }

        /// <summary>
        /// Sends a guard that is at its marker on to the one after it, or to the goal. That leg is
        /// known to work from the marker, while from a hand's width beside it, it may not seem to.
        /// </summary>
        private void GoOn(Vector3 goal, bool inSight, ref Vector3 next)
        {
            int after = _after[_current];
            if (after >= 0 && _avoid[after] == 0)
            {
                _current = after;
                next = _routes.GetPoint(after);
            }
            else if (after < 0 && !inSight)
            {
                _current = -1;
                next = goal;
            }
        }

        /// <summary>
        /// True if the guard is on the last bit to its marker and should go on.
        /// </summary>
        private bool IsFinishing(Vector3 from)
        {
            if (_current < 0)
                return false;
            float distance = Vector3.Distance(from, _routes.GetPoint(_current));
            if (distance < ReachedDistance || distance > CommitDistance || _commitRequests >= MaxCommitRequests)
                return false;
            _commitRequests++;
            return true;
        }

        /// <summary>
        /// Notices when something, like a crate, keeps the guard from its marker, and has it look for
        /// another way for a while.
        /// </summary>
        private void CheckProgress(Vector3 from)
        {
            float distance = _current < 0 ? 0f : Vector3.Distance(from, _routes.GetPoint(_current));
            if (_current < 0 || _current != _sentTo || distance < ReachedDistance || distance < _closest - ProgressDistance)
            {
                _sentTo = _current;
                _closest = distance;
                _waited = 0;
                return;
            }
            if (++_waited < StuckRequests)
                return;
            _avoid[_current] = AvoidRequests;
            _current = -1;
        }

        /// <summary>
        /// Works out the way from every marker to the goal, or to where it can be seen, nearest first
        /// (Dijkstra).
        /// </summary>
        private void MeasureToGoal(Vector3 goal, bool inSight)
        {
            for (int i = 0; i < _lengths.Length; i++)
                _lengths[i] = inSight ? _routes.GetSightLength(i, goal) : _routes.GetLength(_routes.GetPoint(i), goal);
            Array.Fill(_after, -1);
            Array.Clear(_done, 0, _done.Length);
            for (int round = 0; round < _lengths.Length; round++)
            {
                int nearest = -1;
                for (int i = 0; i < _lengths.Length; i++)
                {
                    if (!_done[i] && (nearest < 0 || _lengths[i] < _lengths[nearest]))
                        nearest = i;
                }
                if (float.IsPositiveInfinity(_lengths[nearest]))
                    return;
                _done[nearest] = true;
                foreach (GuardRoutes.Leg leg in _routes.GetLegs(nearest))
                {
                    float length = _lengths[nearest] + leg.Length;
                    if (length >= _lengths[leg.To] || !_routes.IsOpen(leg))
                        continue;
                    _lengths[leg.To] = length;
                    _after[leg.To] = nearest;
                }
            }
        }
    }
}
