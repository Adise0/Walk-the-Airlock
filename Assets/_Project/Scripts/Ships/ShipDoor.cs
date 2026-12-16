using System;
using UnityEngine;
using WTA.Core;

namespace WTA.Ships
{
    /// <summary>
    /// A sliding ship door made of one or more leaves, each sliding its own way into the hull. It
    /// only opens, and stays open. Where the leaves are depends on nothing but the tick and the
    /// tick it starts opening, so every peer has them in the same place, replays included.
    /// The leaves' colliders are moved in both of the ship's physics copies before each step; the
    /// visible leaves are moved every frame, at the tick being drawn.
    /// Sits on the door group under the ship's hull, with the leaves as children standing closed.
    /// It knows nothing about networking: whoever opens it (the Session layer's HackPanel) syncs
    /// the tick and passes it to <see cref="SetOpenTick"/> on every peer.
    /// New in the slice: the PoC had no doors.
    /// </summary>
    public class ShipDoor : MonoBehaviour
    {
        /// <summary>
        /// Open tick of a door nobody has opened.
        /// </summary>
        public const long NeverOpens = long.MaxValue;

        /// <summary>
        /// One sliding part.
        /// </summary>
        [Serializable]
        private class Leaf
        {
            /// <summary>
            /// The part itself. Its colliders and visuals are it or under it.
            /// </summary>
            public Transform Part;

            /// <summary>
            /// How far and which way it slides to be fully open, in the door group's axes, metres.
            /// </summary>
            public Vector3 Slide;

            /// <summary>
            /// Its local position when closed.
            /// </summary>
            [NonSerialized]
            public Vector3 ClosedPosition;

            /// <summary>
            /// The slide in ship axes, for the physics copies.
            /// </summary>
            [NonSerialized]
            public Vector3 ShipSlide;

            /// <summary>
            /// Its colliders.
            /// </summary>
            [NonSerialized]
            public Collider[] Colliders;
        }

        /// <summary>
        /// The leaves.
        /// </summary>
        [SerializeField]
        private Leaf[] _leaves = Array.Empty<Leaf>();

        /// <summary>
        /// Seconds from closed to fully open.
        /// </summary>
        [SerializeField, Min(0.1f)]
        private float _openSeconds = 2f;

        /// <summary>
        /// The physics of the ship the door is on.
        /// </summary>
        private ShipPhysicsProxy _proxy;

        /// <summary>
        /// Server tick at which it starts opening.
        /// </summary>
        private long _openTick = NeverOpens;

        /// <summary>
        /// How far open the colliders were last put, to skip ticks where nothing changes.
        /// </summary>
        private float _colliderOpenness;

        /// <summary>
        /// True once someone has opened it, even if it hasn't begun to move.
        /// </summary>
        public bool IsOpened => _openTick != NeverOpens;

        /// <summary>
        /// Remembers the closed positions and hooks into the ship's physics step.
        /// </summary>
        private void Awake()
        {
            _proxy = GetComponentInParent<ShipPhysicsProxy>();
            Quaternion toShip = Quaternion.Inverse(_proxy.transform.rotation) * transform.rotation;
            foreach (Leaf leaf in _leaves)
            {
                leaf.ClosedPosition = leaf.Part.localPosition;
                leaf.ShipSlide = toShip * leaf.Slide;
                leaf.Colliders = leaf.Part.GetComponentsInChildren<Collider>(true);
            }
            _proxy.BeforeStep += Proxy_BeforeStep;
        }

        /// <summary>
        /// Unhooks from the physics step.
        /// </summary>
        private void OnDestroy()
        {
            if (_proxy != null)
                _proxy.BeforeStep -= Proxy_BeforeStep;
        }

        /// <summary>
        /// Sets the server tick at which the door starts opening, or <see cref="NeverOpens"/>.
        /// </summary>
        public void SetOpenTick(long tick)
        {
            _openTick = tick;
        }

        /// <summary>
        /// How far open the door is at a tick, from 0 to 1, easing at both ends.
        /// </summary>
        private float GetOpenness(double tick)
        {
            if (_openTick == NeverOpens)
                return 0f;
            double seconds = (tick - _openTick) * SimClock.TickDelta;
            return Mathf.SmoothStep(0f, 1f, (float)(seconds / _openSeconds));
        }

        /// <summary>
        /// Puts the colliders where the leaves are at the tick about to be stepped.
        /// </summary>
        private void Proxy_BeforeStep(long tick)
        {
            float openness = GetOpenness(tick);
            if (openness == _colliderOpenness)
                return;
            _colliderOpenness = openness;
            foreach (Leaf leaf in _leaves)
            {
                foreach (Collider leafCollider in leaf.Colliders)
                    _proxy.OffsetSource(leafCollider, leaf.ShipSlide * openness);
            }
        }

        /// <summary>
        /// Draws the leaves where they are at the render tick.
        /// </summary>
        private void LateUpdate()
        {
            if (!SimClock.IsReady)
                return;
            float openness = GetOpenness(SimClock.RenderTick);
            foreach (Leaf leaf in _leaves)
                leaf.Part.localPosition = leaf.ClosedPosition + leaf.Slide * openness;
        }

        /// <summary>
        /// Draws how far each leaf slides, when selected.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            foreach (Leaf leaf in _leaves)
            {
                if (leaf.Part != null)
                    Gizmos.DrawRay(leaf.Part.position, transform.rotation * leaf.Slide);
            }
        }
    }
}
