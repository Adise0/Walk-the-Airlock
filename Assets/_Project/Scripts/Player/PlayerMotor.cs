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
        /// How close to a wall, beyond touching it, pushing into it climbs it, in metres.
        /// </summary>
        private const float WallClimbGap = 0.15f;

        /// <summary>
        /// Runs one tick of movement and returns the mode used. <paramref name="tick"/> is the
        /// tick whose ship poses apply (the previous one, as the body still holds its result).
        /// <paramref name="attached"/> is whether the boots held last tick, and
        /// <paramref name="surfaceUp"/> which way the surface they held faces (zero if none); both
        /// are updated.
        /// </summary>
        public static MoveMode Step(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, bool bootsOn, bool carrying, ref bool attached, ref Vector3 surfaceUp, long tick, float delta)
        {
            Vector3 standingOn = attached ? surfaceUp : Vector3.zero;
            surfaceUp = Vector3.zero;
            MotorContext context = BuildContext(body, look, input, tuning, bootsOn, carrying, standingOn, tick, delta);
            if (context.Gravity != Vector3.zero)
            {
                attached = false;
                WalkMode.Step(context);
                return MoveMode.Walk;
            }
            if (CanBootsHold(context, attached))
            {
                attached = BootsMode.Step(context);
                surfaceUp = context.SurfaceUp;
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
        /// Gathers what the modes need. In a ship: gravity, the ship's felt motion and, when the
        /// boots could hold, the nearby hull. In the world there is none of that.
        /// </summary>
        private static MotorContext BuildContext(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, bool bootsOn, bool carrying, Vector3 standingOn, long tick, float delta)
        {
            ShipRoot ship = body.Ship;
            if (ship == null || !ship.Pose.IsReady)
                return new MotorContext(body, look, input, tuning, ship, Vector3.zero, Vector3.zero, false, Vector3.up, 0f, carrying, delta);

            Vector3 local = body.Position;
            Vector3 gravity = ship.Zones.GetGravity(local);
            Vector3 fictitious = ship.GetFeltAcceleration(tick, local, body.Velocity);

            bool hasSurface = false;
            Vector3 surfaceUp = Vector3.up;
            float surfaceDistance = 0f;
            if (bootsOn && gravity == Vector3.zero)
            {
                float reach = tuning.CapsuleHeight * 0.5f + tuning.BootKeep;
                Vector3 push = PushDirection(body, look, input);
                hasSurface = ship.Zones.TryGetSurface(local, reach, standingOn, push, tuning.CapsuleRadius + WallClimbGap, out surfaceUp, out surfaceDistance);
            }
            return new MotorContext(body, look, input, tuning, ship, gravity, fictitious, hasSurface, surfaceUp, surfaceDistance, carrying, delta);
        }

        /// <summary>
        /// The direction WASD pushes a body walking on boots, in frame space. Zero without input.
        /// </summary>
        private static Vector3 PushDirection(FrameBody body, Quaternion look, in PlayerInput input)
        {
            Vector3 bodyUp = body.Rotation * Vector3.up;
            Vector3 forward = WalkMode.Heading(look, bodyUp);
            Vector3 right = Vector3.Cross(bodyUp, forward);
            return (forward * input.Move.y + right * input.Move.x).normalized;
        }
    }
}
