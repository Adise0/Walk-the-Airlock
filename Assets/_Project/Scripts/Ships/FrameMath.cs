using UnityEngine;

namespace WTA.Ships
{
    /// <summary>
    /// Conversions between a frame's space and world space at a tick. A frame is the world
    /// (<see cref="World"/>, where every conversion does nothing) or a ship, by id, whose space is
    /// ship-local: position and rotation relative to the ship's pose at that tick.
    /// Velocities also add or remove the ship's own velocity at that point (rotation included),
    /// so a body standing still on a deck moves with the ship in world space.
    /// Pure and static; used by frame bodies, their views, and player look.
    /// Lives in Ships, not Core as the spec has it, because it needs ship poses by id and point
    /// velocity, which are both Ships code.
    /// Replaces the PoC's ShipFrame.FrameToWorld and the conversions inside ShipPlayer.UpdateFrame.
    /// </summary>
    public static class FrameMath
    {
        /// <summary>
        /// Frame id of the world.
        /// </summary>
        public const int World = -1;

        /// <summary>
        /// A frame's pose at a tick: identity for the world, the ship's pose otherwise. False (and
        /// identity) if the ship doesn't exist or its pose isn't ready.
        /// </summary>
        public static bool TryGetPose(int frame, double tick, out Vector3 position, out Quaternion rotation)
        {
            position = Vector3.zero;
            rotation = Quaternion.identity;
            if (frame == World)
                return true;
            if (!ShipRegistry.TryGet(frame, out ShipRoot ship) || !ship.Pose.IsReady)
                return false;
            ship.Pose.GetPose(tick, out position, out rotation);
            return true;
        }

        /// <summary>
        /// Turns a frame-space position and rotation into world space at a tick.
        /// </summary>
        public static void ToWorld(int frame, double tick, ref Vector3 position, ref Quaternion rotation)
        {
            if (!TryGetPose(frame, tick, out Vector3 shipPosition, out Quaternion shipRotation))
                return;
            position = shipPosition + shipRotation * position;
            rotation = shipRotation * rotation;
        }

        /// <summary>
        /// Turns a world position and rotation into a frame's space at a tick.
        /// </summary>
        public static void ToFrame(int frame, double tick, ref Vector3 position, ref Quaternion rotation)
        {
            if (!TryGetPose(frame, tick, out Vector3 shipPosition, out Quaternion shipRotation))
                return;
            Quaternion inverse = Quaternion.Inverse(shipRotation);
            position = inverse * (position - shipPosition);
            rotation = inverse * rotation;
        }

        /// <summary>
        /// Turns a frame-space rotation into world space at a tick.
        /// </summary>
        public static Quaternion RotationToWorld(int frame, double tick, Quaternion rotation)
        {
            TryGetPose(frame, tick, out _, out Quaternion shipRotation);
            return shipRotation * rotation;
        }

        /// <summary>
        /// Turns a world rotation into a frame's space at a tick.
        /// </summary>
        public static Quaternion RotationToFrame(int frame, double tick, Quaternion rotation)
        {
            TryGetPose(frame, tick, out _, out Quaternion shipRotation);
            return Quaternion.Inverse(shipRotation) * rotation;
        }

        /// <summary>
        /// The world velocity of something at <paramref name="framePosition"/> moving at
        /// <paramref name="frameVelocity"/> in a frame: the frame velocity turned into world axes,
        /// plus the ship's own velocity at that point.
        /// </summary>
        public static Vector3 VelocityToWorld(int frame, double tick, Vector3 framePosition, Vector3 frameVelocity)
        {
            if (frame == World || !ShipRegistry.TryGet(frame, out ShipRoot ship) || !ship.Pose.IsReady)
                return frameVelocity;
            ship.Pose.GetPose(tick, out Vector3 shipPosition, out Quaternion shipRotation);
            Vector3 worldPoint = shipPosition + shipRotation * framePosition;
            return shipRotation * frameVelocity + ShipKinematics.PointVelocity(ship.Pose, tick, worldPoint);
        }

        /// <summary>
        /// The frame velocity of something at <paramref name="worldPosition"/> moving at
        /// <paramref name="worldVelocity"/>: its velocity relative to the ship's own velocity at
        /// that point, in ship axes.
        /// </summary>
        public static Vector3 VelocityToFrame(int frame, double tick, Vector3 worldPosition, Vector3 worldVelocity)
        {
            if (frame == World || !ShipRegistry.TryGet(frame, out ShipRoot ship) || !ship.Pose.IsReady)
                return worldVelocity;
            ship.Pose.GetPose(tick, out _, out Quaternion shipRotation);
            Vector3 pointVelocity = ShipKinematics.PointVelocity(ship.Pose, tick, worldPosition);
            return Quaternion.Inverse(shipRotation) * (worldVelocity - pointVelocity);
        }
    }
}
