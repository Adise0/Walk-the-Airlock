using UnityEngine;
using WTA.Core;

namespace WTA.Ships
{
    /// <summary>
    /// What a ship's motion does to a point on it, worked out from its <see cref="IShipPose"/>
    /// alone: how fast the point moves, and the fictitious acceleration something there feels
    /// (the push backwards when the ship speeds up, the pull outwards when it turns, and so on).
    /// It never needs to know how the pose is made, so any pose source works.
    /// Used by frame bodies, magboots and the path validator.
    /// Replaces the PoC's ShipFrame velocity and acceleration maths.
    /// </summary>
    public static class ShipKinematics
    {
        /// <summary>
        /// Ticks either side of the asked tick that the differences sample. ASSUMPTION: the spec
        /// says ±0.05 tick for velocity, but poses are floats, so a few kilometres from the origin
        /// they are only exact to about half a millimetre. Over 1/30 s that error is negligible;
        /// over a twentieth of that it is not.
        /// </summary>
        private const double StepTicks = 1d;

        /// <summary>
        /// The world velocity of a point fixed to the ship, which is at <paramref name="worldPoint"/>
        /// at <paramref name="tick"/>. Uses the session's tick length.
        /// </summary>
        public static Vector3 PointVelocity(IShipPose pose, double tick, Vector3 worldPoint)
        {
            return PointVelocity(pose, tick, worldPoint, SimClock.TickDelta);
        }

        /// <summary>
        /// <see cref="PointVelocity(IShipPose, double, Vector3)"/> with an explicit tick length,
        /// for callers that run without a session, such as the editor validator.
        /// </summary>
        public static Vector3 PointVelocity(IShipPose pose, double tick, Vector3 worldPoint, double tickDelta)
        {
            Vector3 local = ToLocal(pose, tick, worldPoint);
            Vector3 before = ToWorld(pose, tick - StepTicks, local);
            Vector3 after = ToWorld(pose, tick + StepTicks, local);
            return (after - before) / (float)(2d * StepTicks * tickDelta);
        }

        /// <summary>
        /// The ship's angular velocity in world space, in radians per second. Uses the session's
        /// tick length.
        /// </summary>
        public static Vector3 AngularVelocity(IShipPose pose, double tick)
        {
            return AngularVelocity(pose, tick, SimClock.TickDelta);
        }

        /// <summary>
        /// <see cref="AngularVelocity(IShipPose, double)"/> with an explicit tick length.
        /// </summary>
        public static Vector3 AngularVelocity(IShipPose pose, double tick, double tickDelta)
        {
            pose.GetPose(tick - StepTicks, out _, out Quaternion before);
            pose.GetPose(tick + StepTicks, out _, out Quaternion after);
            (after * Quaternion.Inverse(before)).ToAngleAxis(out float angle, out Vector3 axis);
            if (angle > 180f)
                angle -= 360f;
            if (Mathf.Approximately(angle, 0f) || !float.IsFinite(axis.x))
                return Vector3.zero;
            return axis * (angle * Mathf.Deg2Rad / (float)(2d * StepTicks * tickDelta));
        }

        /// <summary>
        /// The fictitious acceleration felt at <paramref name="worldPoint"/> by something moving at
        /// <paramref name="relativeVelocity"/> relative to the ship (world axes, zero for something
        /// at rest on the deck). It is minus the acceleration of the ship point beneath it (linear,
        /// centrifugal and turning-rate terms together), plus the Coriolis term from moving
        /// relative to a turning ship. Uses the session's tick length.
        /// </summary>
        public static Vector3 FictitiousAcceleration(IShipPose pose, double tick, Vector3 worldPoint, Vector3 relativeVelocity)
        {
            return FictitiousAcceleration(pose, tick, worldPoint, relativeVelocity, SimClock.TickDelta);
        }

        /// <summary>
        /// <see cref="FictitiousAcceleration(IShipPose, double, Vector3, Vector3)"/> with an explicit
        /// tick length.
        /// </summary>
        public static Vector3 FictitiousAcceleration(IShipPose pose, double tick, Vector3 worldPoint, Vector3 relativeVelocity, double tickDelta)
        {
            Vector3 local = ToLocal(pose, tick, worldPoint);
            Vector3 before = ToWorld(pose, tick - StepTicks, local);
            Vector3 now = ToWorld(pose, tick, local);
            Vector3 after = ToWorld(pose, tick + StepTicks, local);
            double step = StepTicks * tickDelta;
            Vector3 pointAcceleration = ((after - now) - (now - before)) / (float)(step * step);
            Vector3 angularVelocity = AngularVelocity(pose, tick, tickDelta);
            return -pointAcceleration - 2f * Vector3.Cross(angularVelocity, relativeVelocity);
        }

        /// <summary>
        /// A world point in the ship's local space at a tick.
        /// </summary>
        private static Vector3 ToLocal(IShipPose pose, double tick, Vector3 worldPoint)
        {
            pose.GetPose(tick, out Vector3 position, out Quaternion rotation);
            return Quaternion.Inverse(rotation) * (worldPoint - position);
        }

        /// <summary>
        /// A ship-local point in world space at a tick.
        /// </summary>
        private static Vector3 ToWorld(IShipPose pose, double tick, Vector3 localPoint)
        {
            pose.GetPose(tick, out Vector3 position, out Quaternion rotation);
            return position + rotation * localPoint;
        }
    }
}
