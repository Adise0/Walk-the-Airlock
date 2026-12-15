using UnityEngine;

namespace WTA.Player
{
    /// <summary>
    /// Walking in artificial gravity, with down set by the gravity zone. The body eases upright
    /// toward minus gravity, faces where the player looks, and controls its velocity sharply on
    /// the ground and loosely in the air. Jumping only works when grounded. Gravity is applied
    /// every tick, and the ship's felt motion is added too (the ground grip cancels most of it).
    /// Called by <see cref="PlayerMotor"/>. All vectors are ship-local, which is also the proxy's
    /// space (the proxy offset is a translation only, so directions need no conversion).
    /// Replaces the PoC's ShipPlayer.WalkWithGravity and IsGrounded.
    /// </summary>
    public static class WalkMode
    {
        /// <summary>
        /// Upward speed below which a body touching the ground counts as grounded, in m/s, so a
        /// body just starting a jump isn't pulled back down.
        /// </summary>
        private const float GroundedRiseTolerance = 0.1f;

        /// <summary>
        /// How far below the capsule's bottom the ground check reaches, in metres.
        /// </summary>
        private const float GroundCheckSlack = 0.08f;

        /// <summary>
        /// Runs one walking tick.
        /// </summary>
        public static void Step(in MotorContext context)
        {
            PlayerTuning tuning = context.Tuning;
            float delta = context.Delta;
            Vector3 up = -context.Gravity.normalized;
            Vector3 forward = Heading(context.Look, up);
            Vector3 right = Vector3.Cross(up, forward);

            Vector3 bodyUp = Vector3.RotateTowards(context.Body.Rotation * Vector3.up, up, tuning.UprightTurnSpeed * Mathf.Deg2Rad * delta, 0f);
            Vector3 facing = Vector3.ProjectOnPlane(forward, bodyUp);
            context.Body.SetRotation(Quaternion.LookRotation(facing.sqrMagnitude > 0.0001f ? facing : forward, bodyUp));

            Vector3 velocity = context.Body.Velocity + context.Fictitious * delta;
            bool grounded = Vector3.Dot(velocity, up) <= GroundedRiseTolerance && IsGrounded(context, -up);

            float speed = context.Input.Sprint ? tuning.SprintSpeed : tuning.WalkSpeed;
            if (context.Carrying)
                speed *= tuning.CarryWalkMultiplier;
            Vector2 move = Vector2.ClampMagnitude(context.Input.Move, 1f);
            Vector3 wish = (forward * move.y + right * move.x) * speed;
            Vector3 horizontal = Vector3.ProjectOnPlane(velocity, up);
            float acceleration = grounded ? tuning.GroundAcceleration : tuning.AirAcceleration;
            horizontal = Vector3.MoveTowards(horizontal, wish, acceleration * delta);

            float vertical = Vector3.Dot(velocity, up);
            if (grounded)
                vertical = context.Input.JumpPressed ? tuning.JumpSpeed : Mathf.Min(vertical, 0f);
            vertical -= context.Gravity.magnitude * delta;

            context.Body.SetVelocity(horizontal + up * vertical);
        }

        /// <summary>
        /// The look direction flattened onto the plane of <paramref name="up"/>. Looking straight
        /// along up or down, it takes the heading from the view's own up instead.
        /// </summary>
        public static Vector3 Heading(Quaternion look, Vector3 up)
        {
            Vector3 forward = Vector3.ProjectOnPlane(look * Vector3.forward, up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.ProjectOnPlane(look * Vector3.up, up);
            return forward.normalized;
        }

        /// <summary>
        /// True if there is ground just below the capsule: a slightly thinner sphere swept down
        /// from the body's centre, in the body's own physics scene. Sweeps ignore colliders they
        /// start inside, so the body's own capsule isn't hit.
        /// </summary>
        private static bool IsGrounded(in MotorContext context, Vector3 down)
        {
            PlayerTuning tuning = context.Tuning;
            float castRadius = tuning.CapsuleRadius * 0.95f;
            float distance = tuning.CapsuleHeight * 0.5f - castRadius + GroundCheckSlack;
            return context.Body.Scene.SphereCast(context.Body.Body.position, castRadius, down, out _, distance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
        }
    }
}
