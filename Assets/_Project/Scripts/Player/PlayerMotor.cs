using UnityEngine;
using WTA.Bodies;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// Moves the player's body for one tick: gathers a <see cref="MotorContext"/> (gravity, the
    /// ship's felt motion and the nearby hull at the body), picks a movement mode and runs it.
    /// The pick: <see cref="WalkMode"/> in gravity; else <see cref="BootsMode"/> if the boots can
    /// hold; else <see cref="FloatMode"/>, which also covers the world frame.
    /// Called by PlayerSim's replicate, on the owner, the server and (for drawing) other clients.
    /// Replaces the PoC's ShipPlayer.SimulateInShip and the mode switch in RunInputs.
    /// </summary>
    public static class PlayerMotor
    {
        /// <summary>
        /// Speed away from a surface above which magboots won't lock on, in m/s, so a body that
        /// just pushed off isn't caught again.
        /// </summary>
        private const float BootLockMaxSeparation = 0.1f;

        /// <summary>
        /// Runs one tick of movement and returns the mode used. <paramref name="tick"/> is the
        /// tick whose ship poses apply (the previous one, as the body still holds its result).
        /// <paramref name="attached"/> is whether the boots held last tick, and is updated.
        /// </summary>
        public static MoveMode Step(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, bool bootsOn, ref bool attached, long tick, float delta)
        {
            MotorContext context = BuildContext(body, look, input, tuning, bootsOn, tick, delta);
            if (context.Gravity != Vector3.zero)
            {
                attached = false;
                WalkMode.Step(context);
                return MoveMode.Walk;
            }
            if (CanBootsHold(context, attached))
            {
                attached = BootsMode.Step(context);
                return MoveMode.Boots;
            }
            attached = false;
            FloatMode.Step(context);
            return MoveMode.Float;
        }

        /// <summary>
        /// True if the boots hold this tick: a surface in range, and the ship's felt motion within
        /// what the boots can take. Already attached, they keep hold up to standing height plus
        /// the keep distance; to lock on, the surface must be within the shorter reach and the
        /// body not moving away from it.
        /// </summary>
        private static bool CanBootsHold(in MotorContext context, bool attached)
        {
            PlayerTuning tuning = context.Tuning;
            if (!context.HasSurface || context.Fictitious.magnitude > tuning.BootHold)
                return false;
            float standing = tuning.CapsuleHeight * 0.5f;
            if (attached)
                return context.SurfaceDistance <= standing + tuning.BootKeep;
            return context.SurfaceDistance <= standing + tuning.BootReach
                && Vector3.Dot(context.Body.Velocity, context.SurfaceUp) <= BootLockMaxSeparation;
        }

        /// <summary>
        /// Gathers what the modes need. In a ship: gravity, felt motion (fictitious acceleration at
        /// the body's world position with its velocity relative to the ship, turned back into ship
        /// axes and scaled by (1 − inertial dampening)) and, when the boots could hold, the nearby
        /// hull. In the world: only the velocity floating brakes toward.
        /// </summary>
        private static MotorContext BuildContext(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, bool bootsOn, long tick, float delta)
        {
            ShipRoot ship = body.Ship;
            if (ship == null)
                return new MotorContext(body, look, input, tuning, null, Vector3.zero, Vector3.zero, NearestShipVelocity(body.Position, tick), false, Vector3.up, 0f, delta);
            if (!ship.Pose.IsReady)
                return new MotorContext(body, look, input, tuning, ship, Vector3.zero, Vector3.zero, Vector3.zero, false, Vector3.up, 0f, delta);

            Vector3 local = body.Position;
            Vector3 gravity = ship.Zones.GetGravity(local);
            ship.Pose.GetPose(tick, out Vector3 shipPosition, out Quaternion shipRotation);
            Vector3 worldPoint = shipPosition + shipRotation * local;
            Vector3 relativeVelocity = shipRotation * body.Velocity;
            Vector3 fictitiousWorld = ShipKinematics.FictitiousAcceleration(ship.Pose, tick, worldPoint, relativeVelocity);
            Vector3 fictitious = Quaternion.Inverse(shipRotation) * fictitiousWorld * (1f - ship.Zones.InertialDampening);

            bool hasSurface = false;
            Vector3 surfaceUp = Vector3.up;
            float surfaceDistance = 0f;
            if (bootsOn && gravity == Vector3.zero)
                hasSurface = ship.Zones.TryGetSurface(local, tuning.CapsuleHeight * 0.5f + tuning.BootKeep, out surfaceUp, out surfaceDistance);
            return new MotorContext(body, look, input, tuning, ship, gravity, fictitious, Vector3.zero, hasSurface, surfaceUp, surfaceDistance, delta);
        }

        /// <summary>
        /// The world velocity of the nearest ship at a world point, or zero if no ship is ready.
        /// </summary>
        private static Vector3 NearestShipVelocity(Vector3 worldPoint, long tick)
        {
            ShipRoot nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (ShipRoot ship in ShipRegistry.All)
            {
                if (!ship.Pose.IsReady)
                    continue;
                ship.Pose.GetPose(tick, out Vector3 shipPosition, out _);
                float distance = Vector3.Distance(worldPoint, shipPosition);
                if (distance >= nearestDistance)
                    continue;
                nearest = ship;
                nearestDistance = distance;
            }
            return nearest == null ? Vector3.zero : ShipKinematics.PointVelocity(nearest.Pose, tick, worldPoint);
        }
    }
}
