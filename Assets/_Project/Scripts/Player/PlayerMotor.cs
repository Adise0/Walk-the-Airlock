using UnityEngine;
using WTA.Bodies;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// Moves the player's body for one tick: gathers a <see cref="MotorContext"/> (gravity, the
    /// ship's felt motion and the nearby hull at the body), picks a movement mode and runs it.
    /// The pick: in gravity <see cref="LadderMode"/> on a ladder and else <see cref="WalkMode"/>; else <see cref="BootsMode"/> if the boots can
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
        /// How close to a wall, beyond touching it, pushing into it climbs it, in metres. Enough to
        /// reach over the kick plates and trims in front of it.
        /// </summary>
        private const float WallClimbGap = 0.45f;

        /// <summary>
        /// Cosine of the angle within which walking toward a wall counts as walking straight into
        /// it: about 25°, so brushing along one never climbs it.
        /// </summary>
        private const float ClimbCosine = 0.9f;

        /// <summary>
        /// Cosine of how far a doorway's floor may be from level: 60°, so its outer edge counts too.
        /// </summary>
        private const float DoorwayFloorCosine = 0.5f;

        /// <summary>
        /// Sine of how far down someone must look to step into an opening rather than across it:
        /// about 20°.
        /// </summary>
        private const float StepInSine = 0.34f;

        /// <summary>
        /// Runs one tick of movement and returns the mode used. <paramref name="tick"/> is the
        /// tick whose ship poses apply (the previous one, as the body still holds its result).
        /// <paramref name="grip"/> is what the boots remember from last tick, and is updated.
        /// </summary>
        public static MoveMode Step(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, bool bootsOn, bool carrying, ref BootsGrip grip, long tick, float delta)
        {
            MotorContext context = BuildContext(body, look, input, tuning, bootsOn, carrying, ref grip, tick, delta);
            if (context.Gravity != Vector3.zero)
            {
                grip = new BootsGrip { SurfaceUp = -context.Gravity.normalized, LadderPause = grip.LadderPause };
                if (!LadderMode.TryStep(context, ref grip.LadderPause))
                    WalkMode.Step(context);
                return MoveMode.Walk;
            }
            if (CanBootsHold(context, grip.Attached))
            {
                grip.Attached = BootsMode.Step(context);
                grip.SurfaceUp = grip.Attached ? context.SurfaceUp : Vector3.zero;
                return MoveMode.Boots;
            }
            if (grip.Attached && bootsOn && !context.HasSurface && IsSteppingIn(look, input, grip.SurfaceUp))
                body.SetVelocity(look * Vector3.forward * body.Velocity.magnitude);
            grip = default;
            FloatMode.Step(context);
            return MoveMode.Float;
        }

        /// <summary>
        /// True if a player on boots walks forward while looking down into the surface. At an opening
        /// too narrow to stand in they then go in, where they look, so walking up to an airlock and
        /// looking in is enough to enter it. Looking ahead instead takes them across.
        /// </summary>
        private static bool IsSteppingIn(Quaternion look, in PlayerInput input, Vector3 surfaceUp)
        {
            return input.Move.y > 0f && Vector3.Dot(look * Vector3.forward, -surfaceUp) >= StepInSine;
        }

        /// <summary>
        /// True if the boots hold this tick: a surface in range, and the ship's felt motion within
        /// what the boots can take. Already attached, they keep hold up to standing height plus
        /// the keep distance; to lock on, the surface must be within the shorter reach and the
        /// body not moving away from it. In a narrow doorway to the outside they only lock onto its
        /// floor.
        /// </summary>
        private static bool CanBootsHold(in MotorContext context, bool attached)
        {
            PlayerTuning tuning = context.Tuning;
            if (!context.HasSurface || context.Fictitious.magnitude > tuning.BootHold)
                return false;
            float standing = tuning.CapsuleHeight * 0.5f;
            if (attached)
                return context.SurfaceDistance <= standing + tuning.BootKeep;
            if (context.SurfaceUp.y < DoorwayFloorCosine && context.Ship.Zones.IsInNarrowDoorway(context.Body.Position, context.Body.Velocity, tuning.CapsuleHeight))
                return false;
            return context.SurfaceDistance <= standing + tuning.BootReach
                && Vector3.Dot(context.Body.Velocity, context.SurfaceUp) <= BootLockMaxSeparation;
        }

        /// <summary>
        /// Gathers what the modes need. In a ship: gravity, the ship's felt motion and, when the
        /// boots could hold, the nearby hull. In the world there is none of that. It also counts in
        /// the grip how long the player has been walking into a wall, which decides when they climb.
        /// </summary>
        private static MotorContext BuildContext(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, bool bootsOn, bool carrying, ref BootsGrip grip, long tick, float delta)
        {
            ShipRoot ship = body.Ship;
            if (ship == null || !ship.Pose.IsReady)
                return new MotorContext(body, look, input, tuning, ship, Vector3.zero, Vector3.zero, false, Vector3.up, 0f, carrying, delta);

            Vector3 local = body.Position;
            Vector3 gravity = ship.Zones.GetGravity(local, tick);
            Vector3 fictitious = ship.GetFeltAcceleration(tick, local, body.Velocity);

            bool hasSurface = false;
            Vector3 surfaceUp = Vector3.up;
            float surfaceDistance = 0f;
            if (bootsOn && gravity == Vector3.zero)
            {
                float reach = tuning.CapsuleHeight * 0.5f + tuning.BootKeep;
                SurfaceQuery query = new()
                {
                    Point = local,
                    Reach = reach,
                    Standing = body.Rotation * Vector3.up * (tuning.CapsuleHeight * 0.5f - tuning.CapsuleRadius),
                    CurrentUp = grip.SurfaceUp,
                    Push = PushDirection(body, look, input),
                    PushReach = tuning.CapsuleRadius + WallClimbGap,
                    PushCosine = ClimbCosine,
                    BodyHeight = tuning.CapsuleHeight,
                    StepsIn = grip.Attached && IsSteppingIn(look, input, grip.SurfaceUp),
                    MayClimb = grip.Attached && grip.ClimbTicks * delta >= tuning.BootClimbSeconds,
                };
                hasSurface = ship.Zones.TryGetSurface(query, out surfaceUp, out surfaceDistance, out bool pushesWall);
                grip.ClimbTicks = pushesWall && !query.MayClimb ? grip.ClimbTicks + 1 : 0;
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
