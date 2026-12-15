using UnityEngine;

namespace WTA.Player
{
    /// <summary>
    /// Walking on a hull surface with magboots, with down into the surface. The surface is
    /// the one already stood on until the player walks over its edge, which rolls the body onto the
    /// next face, or pushes into a wall, which climbs it. The body hovers at standing height rather than resting on the hull:
    /// contacts don't replay exactly, and avoiding them keeps prediction clean. Jumping pushes off
    /// and lets go.
    /// Called by <see cref="PlayerMotor"/> once it has decided the boots hold this tick.
    /// Replaces the PoC's ShipPlayer.WalkOnSurface.
    /// </summary>
    public static class BootsMode
    {
        /// <summary>
        /// Extra gap kept between the capsule and the hull, in metres, so the body never grinds
        /// into it.
        /// </summary>
        private const float StandingClearance = 0.02f;

        /// <summary>
        /// How fast a height error turns into a speed toward or away from the surface, per second.
        /// </summary>
        private const float HeightCorrectionRate = 10f;

        /// <summary>
        /// Most speed used to correct the height, in m/s.
        /// </summary>
        private const float MaxHeightCorrectionSpeed = 4f;

        /// <summary>
        /// Runs one magboots tick. Returns false if the body pushed off and let go.
        /// </summary>
        public static bool Step(in MotorContext context)
        {
            PlayerTuning tuning = context.Tuning;
            float delta = context.Delta;
            Vector3 surfaceUp = context.SurfaceUp;

            Vector3 bodyUp = Vector3.RotateTowards(context.Body.Rotation * Vector3.up, surfaceUp, tuning.BootTurnSpeed * Mathf.Deg2Rad * delta, 0f);
            Vector3 forward = WalkMode.Heading(context.Look, bodyUp);
            Vector3 right = Vector3.Cross(bodyUp, forward);
            context.Body.SetRotation(Quaternion.LookRotation(forward, bodyUp));

            Vector3 velocity = context.Body.Velocity;
            float speed = context.Input.Sprint ? tuning.SprintSpeed : tuning.WalkSpeed;
            if (context.Carrying)
                speed *= tuning.CarryWalkMultiplier;
            Vector2 move = Vector2.ClampMagnitude(context.Input.Move, 1f);
            Vector3 wish = Vector3.ProjectOnPlane((forward * move.y + right * move.x) * speed, surfaceUp);
            Vector3 tangent = Vector3.MoveTowards(Vector3.ProjectOnPlane(velocity, surfaceUp), wish, tuning.GroundAcceleration * delta);

            float standing = StandingHeight(tuning, bodyUp, surfaceUp);
            float targetSpeed = Mathf.Clamp((standing + StandingClearance - context.SurfaceDistance) * HeightCorrectionRate, -MaxHeightCorrectionSpeed, MaxHeightCorrectionSpeed);
            float normalSpeed = Mathf.MoveTowards(Vector3.Dot(velocity, surfaceUp), targetSpeed, tuning.BootPull * delta);

            bool pushOff = context.Input.JumpPressed;
            if (pushOff)
                normalSpeed = tuning.JumpSpeed;
            context.Body.SetVelocity(tangent + surfaceUp * normalSpeed);
            return !pushOff;
        }

        /// <summary>
        /// How far the capsule reaches from its centre toward the surface at its current tilt:
        /// half its height when upright on it, its radius when lying flat. While the body is still
        /// turning (rolling over an edge) it hovers instead of digging into the hull.
        /// </summary>
        private static float StandingHeight(PlayerTuning tuning, Vector3 bodyUp, Vector3 surfaceUp)
        {
            float radius = tuning.CapsuleRadius;
            return radius + (tuning.CapsuleHeight * 0.5f - radius) * Mathf.Abs(Vector3.Dot(bodyUp, surfaceUp));
        }
    }
}
