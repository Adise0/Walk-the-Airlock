using System;
using UnityEngine;
using WTA.Core;

namespace WTA.Ships
{
    /// <summary>
    /// A ship door: one or more leaves that slide into the hull or swing on a hinge, open and shut
    /// again. Where the leaves are depends only on the tick and the last order
    /// (<see cref="DoorMotion"/>), so every peer has them in the same place, replays included.
    /// The leaves' colliders are moved in both of the ship's physics copies before each step; the
    /// visible leaves are moved every frame, at the tick being drawn.
    /// Sits on the door in the ship's model, which must stand closed in the prefab. It also answers
    /// what there is to know about the doorway: who stands at it, and whether something is in the
    /// way. It decides nothing and knows nothing about networking: the Session layer's ShipDoors
    /// gives the orders and passes them to <see cref="SetMotion"/> on every peer.
    /// New in the slice: the PoC had no doors.
    /// </summary>
    public class ShipDoor : MonoBehaviour
    {
        /// <summary>
        /// How close someone must come for the door to open by itself, in metres from the door.
        /// </summary>
        private const float SenseReach = 2.5f;

        /// <summary>
        /// How far to both sides of a narrow door to the outside the frame around it goes, in metres.
        /// </summary>
        private const float NarrowInside = 1.2f;

        /// <summary>
        /// How far outside a narrow door someone coming in starts to stand up, in metres.
        /// </summary>
        private const float NarrowOutside = 3.5f;

        /// <summary>
        /// How far beside a narrow doorway still counts as in front of it, in metres.
        /// </summary>
        private const float NarrowMargin = 0.4f;

        /// <summary>
        /// How much of the velocity must go into a narrow doorway to count as going in.
        /// </summary>
        private const float NarrowHeading = 0.3f;

        /// <summary>
        /// Share of an airlock's chamber in which someone counts as being at one of its doors. Under
        /// a half, so nobody is at both.
        /// </summary>
        private const float ChamberShare = 0.45f;

        /// <summary>
        /// How far beside, above and below the doorway someone still counts as in front of it.
        /// </summary>
        private const float SenseMargin = 0.4f;

        /// <summary>
        /// How many places on the way to closed are checked for things in the way.
        /// </summary>
        private const int PathChecks = 6;

        /// <summary>
        /// How much smaller than a leaf the checked space is on every side, so something that only
        /// touches it isn't in the way.
        /// </summary>
        private const float PathSlack = 0.03f;

        /// <summary>
        /// How much faster than the door itself the drawn leaves may move, to catch up when an order
        /// arrived late.
        /// </summary>
        private const float CatchUp = 1.5f;

        /// <summary>
        /// One moving part.
        /// </summary>
        [Serializable]
        private class Leaf
        {
            /// <summary>
            /// The part itself, with its colliders on it.
            /// </summary>
            public Transform Part;

            /// <summary>
            /// How far and which way it slides to be fully open, in ship axes, metres.
            /// </summary>
            public Vector3 Slide;

            /// <summary>
            /// The axis it turns around, in its own axes, through its pivot.
            /// </summary>
            public Vector3 TurnAxis = Vector3.up;

            /// <summary>
            /// How far it turns to be fully open, in degrees. Zero for a sliding leaf.
            /// </summary>
            public float TurnAngle;

            /// <summary>
            /// The share of the door's opening time at which it starts moving.
            /// </summary>
            [Range(0f, 1f)]
            public float Begin;

            /// <summary>
            /// The share of the door's opening time at which it is done.
            /// </summary>
            [Range(0f, 1f)]
            public float End = 1f;

            /// <summary>
            /// Its local position when closed.
            /// </summary>
            [NonSerialized]
            public Vector3 ClosedPosition;

            /// <summary>
            /// Its local rotation when closed.
            /// </summary>
            [NonSerialized]
            public Quaternion ClosedRotation;

            /// <summary>
            /// Turns ship axes into those of its parent.
            /// </summary>
            [NonSerialized]
            public Quaternion ShipToParent;

            /// <summary>
            /// Its pivot when closed, ship-local.
            /// </summary>
            [NonSerialized]
            public Vector3 ShipPivot;

            /// <summary>
            /// Its rotation when closed, ship-local.
            /// </summary>
            [NonSerialized]
            public Quaternion ShipRotation;

            /// <summary>
            /// Its colliders.
            /// </summary>
            [NonSerialized]
            public BoxCollider[] Colliders;
        }

        /// <summary>
        /// The moving parts.
        /// </summary>
        [SerializeField]
        private Leaf[] _leaves = Array.Empty<Leaf>();

        /// <summary>
        /// Seconds from closed to fully open.
        /// </summary>
        [SerializeField, Min(0.1f)]
        private float _openSeconds = 0.4f;

        /// <summary>
        /// It opens by itself when someone comes close, and closes behind them. If not, it has a
        /// switch.
        /// </summary>
        [SerializeField]
        private bool _isAutomatic = true;

        /// <summary>
        /// There is open space on its other side. It stays shut until the raid starts.
        /// </summary>
        [SerializeField]
        private bool _leadsOutside;

        /// <summary>
        /// The other door of the same airlock, if it is part of one. Only one of the two is ever
        /// open.
        /// </summary>
        [SerializeField]
        private ShipDoor _partner;

        /// <summary>
        /// The physics of the ship the door is on.
        /// </summary>
        private ShipPhysicsProxy _proxy;

        /// <summary>
        /// The box around its closed leaves, ship-local.
        /// </summary>
        private Bounds _doorway;

        /// <summary>
        /// The last order.
        /// </summary>
        private DoorMotion _motion;

        /// <summary>
        /// The order before that. Replays can go back to before the last one.
        /// </summary>
        private DoorMotion _previous;

        /// <summary>
        /// How far open the colliders were last put, to skip ticks where nothing changes.
        /// </summary>
        private float _colliderProgress;

        /// <summary>
        /// How far open the leaves are drawn.
        /// </summary>
        private float _drawnProgress;

        /// <inheritdoc cref="_isAutomatic"/>
        public bool IsAutomatic => _isAutomatic;

        /// <inheritdoc cref="_leadsOutside"/>
        public bool LeadsOutside => _leadsOutside;

        /// <inheritdoc cref="_partner"/>
        public ShipDoor Partner => _partner;

        /// <summary>
        /// True if the last order was to open, even if it is still on its way.
        /// </summary>
        public bool IsOpen => _motion.Opens;

        /// <inheritdoc cref="_doorway"/>
        public Bounds Doorway => _doorway;

        /// <summary>
        /// Server tick of the last order.
        /// </summary>
        public long LastOrderTick => _motion.StartTick;

        /// <summary>
        /// Remembers how the leaves stand closed and hooks into the ship's physics step.
        /// </summary>
        private void Awake()
        {
            _proxy = GetComponentInParent<ShipPhysicsProxy>();
            Transform ship = _proxy.transform;
            Quaternion worldToShip = Quaternion.Inverse(ship.rotation);
            bool first = true;
            foreach (Leaf leaf in _leaves)
            {
                leaf.ClosedPosition = leaf.Part.localPosition;
                leaf.ClosedRotation = leaf.Part.localRotation;
                leaf.ShipToParent = Quaternion.Inverse(worldToShip * leaf.Part.parent.rotation);
                leaf.ShipPivot = ship.InverseTransformPoint(leaf.Part.position);
                leaf.ShipRotation = worldToShip * leaf.Part.rotation;
                leaf.Colliders = leaf.Part.GetComponents<BoxCollider>();
                foreach (BoxCollider box in leaf.Colliders)
                {
                    Vector3 half = box.size * 0.5f;
                    for (int corner = 0; corner < 8; corner++)
                    {
                        Vector3 offset = new((corner & 1) == 0 ? -half.x : half.x, (corner & 2) == 0 ? -half.y : half.y, (corner & 4) == 0 ? -half.z : half.z);
                        Vector3 point = leaf.ShipPivot + leaf.ShipRotation * (box.center + offset);
                        if (first)
                            _doorway = new Bounds(point, Vector3.zero);
                        first = false;
                        _doorway.Encapsulate(point);
                    }
                }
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
        /// Gives the door a new order.
        /// </summary>
        public void SetMotion(DoorMotion motion)
        {
            _previous = _motion;
            _motion = motion;
        }

        /// <summary>
        /// How far along the door is at a tick, from 0 (closed) to 1 (open).
        /// </summary>
        public float GetProgress(double tick)
        {
            DoorMotion motion = tick < _motion.StartTick ? _previous : _motion;
            double seconds = Math.Max(0d, (tick - motion.StartTick) * SimClock.TickDelta);
            return Mathf.MoveTowards(motion.From, motion.Opens ? 1f : 0f, (float)Math.Min(1d, seconds / _openSeconds));
        }

        /// <summary>
        /// True if someone floating at a ship-local point is in this doorway, or just outside it and
        /// on the way in, and it is too narrow to go through lying on their side. Only meant for
        /// doors to the outside.
        /// ASSUMPTION: such doors are in the ship's outer sides, so outside is away from the ship's
        /// middle.
        /// </summary>
        public bool NeedsStandingUp(Vector3 shipLocal, Vector3 velocity, float height)
        {
            Vector3 point = shipLocal - _doorway.center;
            Vector3 half = _doorway.extents;
            int through = half.x < half.z ? 0 : 2;
            int across = 2 - through;
            if (half[across] * 2f >= height)
                return false;
            float outward = Mathf.Sign(_doorway.center[through]);
            float depth = point[through] * outward;
            if (depth < -NarrowInside || depth > NarrowOutside || Mathf.Abs(point[across]) > half[across] + NarrowMargin || Mathf.Abs(point.y) > half.y + NarrowMargin)
                return false;
            return depth <= NarrowInside || -velocity[through] * outward > velocity.magnitude * NarrowHeading;
        }

        /// <summary>
        /// Whether a ship-local point is right in front of the door, on either side.
        /// </summary>
        public DoorPresence Sense(Vector3 shipLocal)
        {
            Vector3 point = shipLocal - _doorway.center;
            Vector3 half = _doorway.extents;
            int through = half.x < half.z ? 0 : 2;
            int across = 2 - through;
            if (Mathf.Abs(point[across]) > half[across] + SenseMargin || Mathf.Abs(point.y) > half.y + SenseMargin)
                return DoorPresence.None;
            bool inChamber = false;
            float reach = SenseReach;
            if (_partner != null)
            {
                float toPartner = _partner._doorway.center[through] - _doorway.center[through];
                inChamber = point[through] * toPartner > 0f;
                if (inChamber)
                    reach = Mathf.Min(reach, Mathf.Abs(toPartner) * ChamberShare);
            }
            if (Mathf.Abs(point[through]) > reach)
                return DoorPresence.None;
            return inChamber ? DoorPresence.InChamber : DoorPresence.InFront;
        }

        /// <summary>
        /// True if nothing is where the leaves have to go to close from where they are at a tick: no
        /// player, guard or crate, aboard or outside.
        /// </summary>
        public bool CanClose(long tick)
        {
            float progress = GetProgress(tick);
            for (int i = 1; i <= PathChecks; i++)
            {
                float there = progress * (1f - (float)i / PathChecks);
                foreach (Leaf leaf in _leaves)
                {
                    GetLeafMove(leaf, there, out Vector3 offset, out Quaternion turn);
                    foreach (BoxCollider box in leaf.Colliders)
                    {
                        Vector3 centre = leaf.ShipPivot + offset + turn * (leaf.ShipRotation * box.center);
                        if (_proxy.HasBodyIn(centre, box.size * 0.5f - Vector3.one * PathSlack, turn * leaf.ShipRotation, tick))
                            return false;
                    }
                }
            }
            return true;
        }

        /// <summary>
        /// How far a leaf has gone when the door is this far along, easing at both ends.
        /// </summary>
        private static float GetShare(Leaf leaf, float progress)
        {
            return Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(leaf.Begin, leaf.End, progress));
        }

        /// <summary>
        /// How a leaf has moved from where it stands closed, in ship axes: an offset, and a turn
        /// around its pivot.
        /// </summary>
        private static void GetLeafMove(Leaf leaf, float progress, out Vector3 offset, out Quaternion turn)
        {
            float share = GetShare(leaf, progress);
            offset = leaf.Slide * share;
            turn = leaf.TurnAngle == 0f ? Quaternion.identity : Quaternion.AngleAxis(leaf.TurnAngle * share, leaf.ShipRotation * leaf.TurnAxis);
        }

        /// <summary>
        /// Puts the colliders where the leaves are at the tick about to be stepped.
        /// </summary>
        private void Proxy_BeforeStep(long tick)
        {
            float progress = GetProgress(tick);
            if (progress == _colliderProgress)
                return;
            _colliderProgress = progress;
            foreach (Leaf leaf in _leaves)
            {
                GetLeafMove(leaf, progress, out Vector3 offset, out Quaternion turn);
                foreach (BoxCollider box in leaf.Colliders)
                    _proxy.MoveSource(box, leaf.ShipPivot, offset, turn);
            }
        }

        /// <summary>
        /// Draws the leaves where they are at the render tick, or on their way there.
        /// </summary>
        private void LateUpdate()
        {
            if (!SimClock.IsReady)
                return;
            float progress = Mathf.MoveTowards(_drawnProgress, GetProgress(SimClock.RenderTick), Time.deltaTime * CatchUp / _openSeconds);
            if (progress == _drawnProgress)
                return;
            _drawnProgress = progress;
            foreach (Leaf leaf in _leaves)
            {
                float share = GetShare(leaf, progress);
                leaf.Part.localPosition = leaf.ClosedPosition + leaf.ShipToParent * (leaf.Slide * share);
                leaf.Part.localRotation = leaf.ClosedRotation * Quaternion.AngleAxis(leaf.TurnAngle * share, leaf.TurnAxis);
            }
        }

        /// <summary>
        /// Draws how far each leaf slides and a line to the airlock's other door, when selected.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            ShipRoot ship = GetComponentInParent<ShipRoot>();
            Gizmos.color = Color.yellow;
            foreach (Leaf leaf in _leaves)
            {
                if (leaf.Part != null && ship != null)
                    Gizmos.DrawRay(leaf.Part.position, ship.transform.rotation * leaf.Slide);
            }
            Gizmos.color = Color.cyan;
            if (_partner != null)
                Gizmos.DrawLine(transform.position, _partner.transform.position);
        }
    }
}
