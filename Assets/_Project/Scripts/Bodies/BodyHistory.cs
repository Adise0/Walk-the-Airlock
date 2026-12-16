using System.Collections.Generic;
using UnityEngine;

namespace WTA.Bodies
{
    /// <summary>
    /// Where a body was over the last second, tick by tick, so the server can look up where a
    /// client saw it. The owner adds the body's state after every tick.
    /// Plain C#, used by guards on the server.
    /// New in the slice.
    /// </summary>
    public sealed class BodyHistory
    {
        /// <summary>
        /// Ticks kept: one second. Nobody's shot is rewound further than that.
        /// </summary>
        private const int Capacity = 30;

        /// <summary>
        /// The states, oldest first.
        /// </summary>
        private readonly List<BodySnapshot> _states = new();

        /// <summary>
        /// Adds the body's state, which must be the result of this tick.
        /// </summary>
        public void Add(FrameBody body, long tick)
        {
            _states.Add(BodySnapshot.Of(body, tick));
            if (_states.Count > Capacity)
                _states.RemoveAt(0);
        }

        /// <summary>
        /// The pose at a tick, blended between the two ticks around it. Older or newer than what is
        /// kept gives the oldest or newest. False if nothing is kept yet.
        /// </summary>
        public bool TryGet(double tick, out BodySnapshot state)
        {
            state = default;
            if (_states.Count == 0)
                return false;
            state = _states[0];
            foreach (BodySnapshot next in _states)
            {
                if (next.Tick >= tick && next.Tick > state.Tick)
                {
                    BodySnapshot from = state.InFrame(next.Ship);
                    float blend = Mathf.Clamp01((float)((tick - from.Tick) / (next.Tick - from.Tick)));
                    state = next;
                    state.Position = Vector3.Lerp(from.Position, next.Position, blend);
                    state.Rotation = Quaternion.Slerp(from.Rotation, next.Rotation, blend);
                    return true;
                }
                state = next;
            }
            return true;
        }
    }
}
