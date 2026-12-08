using UnityEngine;
using WTA.Bodies;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// Moves the player's body for one tick: gathers a <see cref="MotorContext"/> (gravity and
    /// the ship's felt motion at the body), picks a movement mode and runs it.
    /// M3 has Walk only: in a gravity zone the player walks; anywhere else the body just keeps
    /// its momentum until FloatMode and BootsMode arrive in M4.
    /// Called by PlayerSim's replicate, on the owner, the server and (for drawing) other clients.
    /// Replaces the PoC's ShipPlayer.SimulateInShip and the mode switch in RunInputs.
    /// </summary>
    public static class PlayerMotor
    {
        /// <summary>
        /// Runs one tick of movement and returns the mode used. <paramref name="tick"/> is the
        /// tick whose ship poses apply (the previous one, as the body still holds its result).
        /// </summary>
        public static MoveMode Step(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, long tick, float delta)
        {
            MotorContext context = BuildContext(body, look, input, tuning, tick, delta);
            if (context.Gravity != Vector3.zero)
            {
                WalkMode.Step(context);
                return MoveMode.Walk;
            }
            return MoveMode.Float;
        }

        /// <summary>
        /// Gathers gravity and the felt ship motion at the body. Fictitious acceleration is worked
        /// out at the body's world position with its velocity relative to the ship, then turned
        /// back into ship axes and scaled by (1 − inertial dampening).
        /// </summary>
        private static MotorContext BuildContext(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, long tick, float delta)
        {
            ShipRoot ship = body.Ship;
            if (ship == null || !ship.Pose.IsReady)
                return new MotorContext(body, look, input, tuning, ship, Vector3.zero, Vector3.zero, delta);

            Vector3 local = body.Position;
            Vector3 gravity = ship.Zones.GetGravity(local);
            ship.Pose.GetPose(tick, out Vector3 shipPosition, out Quaternion shipRotation);
            Vector3 worldPoint = shipPosition + shipRotation * local;
            Vector3 relativeVelocity = shipRotation * body.Velocity;
            Vector3 fictitiousWorld = ShipKinematics.FictitiousAcceleration(ship.Pose, tick, worldPoint, relativeVelocity);
            Vector3 fictitious = Quaternion.Inverse(shipRotation) * fictitiousWorld * (1f - ship.Zones.InertialDampening);
            return new MotorContext(body, look, input, tuning, ship, gravity, fictitious, delta);
        }
    }
}
