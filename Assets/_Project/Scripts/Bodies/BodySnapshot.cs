using UnityEngine;
using WTA.Ships;

namespace WTA.Bodies
{
    /// <summary>
    /// Where a loose body was at one server tick and how it was moving, as sent by
    /// <see cref="LooseBodySync"/>. What is sent is always relative to a ship, even while the body is out in space (then it's the
    /// nearest one). Ships move fast and clients see loose bodies slightly late, so a late world
    /// position would trail behind the ship; a late position relative to the ship doesn't.
    /// Clients also keep their own crates' past states as snapshots, in the frame the body was in.
    /// </summary>
    public struct BodySnapshot
    {
        /// <summary>
        /// The server tick this pose is the result of.
        /// </summary>
        public long Tick;

        /// <summary>
        /// The ship the pose is relative to. <see cref="FrameMath.World"/> only if there is
        /// no ship at all, or in a client's own past states.
        /// </summary>
        public int Ship;

        /// <summary>
        /// True if the body is in that ship's frame, false if it's in the world frame near it.
        /// </summary>
        public bool Aboard;

        /// <summary>
        /// Position relative to the ship at <see cref="Tick"/>.
        /// </summary>
        public Vector3 Position;

        /// <summary>
        /// Rotation relative to the ship at <see cref="Tick"/>.
        /// </summary>
        public Quaternion Rotation;

        /// <summary>
        /// Velocity relative to the ship at <see cref="Tick"/>.
        /// </summary>
        public Vector3 Velocity;

        /// <summary>
        /// Spin relative to the ship at <see cref="Tick"/>, in radians per second.
        /// </summary>
        public Vector3 Spin;

        /// <summary>
        /// A body's state in the frame it is in. It must be the result of this tick.
        /// </summary>
        public static BodySnapshot Of(FrameBody body, long tick)
        {
            return new BodySnapshot
            {
                Tick = tick,
                Ship = body.Frame,
                Aboard = body.Ship != null,
                Position = body.Position,
                Rotation = body.Rotation,
                Velocity = body.Velocity,
                Spin = body.Body.angularVelocity,
            };
        }

        /// <summary>
        /// The same state relative to another frame: a ship, or the world.
        /// </summary>
        public BodySnapshot InFrame(int frame)
        {
            if (frame == Ship)
                return this;
            BodySnapshot result = this;
            result.Velocity = FrameMath.VelocityToWorld(Ship, Tick, Position, Velocity);
            result.Spin = FrameMath.RotationToWorld(Ship, Tick, Quaternion.identity) * Spin + GetShipSpin(Ship);
            FrameMath.ToWorld(Ship, Tick, ref result.Position, ref result.Rotation);
            result.Velocity = FrameMath.VelocityToFrame(frame, Tick, result.Position, result.Velocity);
            result.Spin = FrameMath.RotationToFrame(frame, Tick, Quaternion.identity) * (result.Spin - GetShipSpin(frame));
            FrameMath.ToFrame(frame, Tick, ref result.Position, ref result.Rotation);
            result.Ship = frame;
            return result;
        }

        /// <summary>
        /// How fast a frame itself turns at <see cref="Tick"/>, in world axes. Zero for the world.
        /// </summary>
        private Vector3 GetShipSpin(int frame)
        {
            if (frame == FrameMath.World || !ShipRegistry.TryGet(frame, out ShipRoot ship) || !ship.Pose.IsReady)
                return Vector3.zero;
            return ShipKinematics.AngularVelocity(ship.Pose, Tick);
        }
    }
}
