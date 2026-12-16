using UnityEngine;
using WTA.Bodies;

namespace WTA.Player
{
    /// <summary>
    /// Walking in artificial gravity, with down set by the gravity zone. The body eases upright
    /// toward minus gravity, faces where the player looks, and controls its velocity sharply on
    /// the ground and loosely in the air. On a slope it walks along the slope, so stairs (a ramp to
    /// the physics) are climbed and descended at walking speed. Jumping only works when grounded. Gravity is applied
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
        /// Cosine of the steepest slope that can be walked on: 50°.
        /// </summary>
        private const float SteepestCosine = 0.64f;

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

            TurnUpright(context, up, forward);

            Vector3 velocity = context.Body.Velocity + context.Fictitious * delta;
            bool grounded = TryGetGround(context, up, out Vector3 ground) && Vector3.Dot(velocity, ground) <= GroundedRiseTolerance;

            float speed = context.Input.Sprint ? tuning.SprintSpeed : tuning.WalkSpeed;
            if (context.Carrying)
                speed *= tuning.CarryWalkMultiplier;
            Vector2 move = Vector2.ClampMagnitude(context.Input.Move, 1f);
            Vector3 wish = (forward * move.y + right * move.x) * speed;
            float fall = context.Gravity.magnitude * delta;
            if (!grounded)
            {
                Vector3 sideways = Vector3.MoveTowards(Vector3.ProjectOnPlane(velocity, up), wish, tuning.AirAcceleration * delta);
                context.Body.SetVelocity(sideways + up * (Vector3.Dot(velocity, up) - fall));
                return;
            }

            Vector3 along = Vector3.ProjectOnPlane(wish, ground).normalized * wish.magnitude;
            Vector3 walk = Vector3.MoveTowards(Vector3.ProjectOnPlane(velocity, ground), along, tuning.GroundAcceleration * delta);
            if (context.Input.JumpPressed)
                context.Body.SetVelocity(Vector3.ProjectOnPlane(walk, up) + up * (tuning.JumpSpeed - fall));
            else
                context.Body.SetVelocity(walk + ground * (Mathf.Min(Vector3.Dot(velocity, ground), 0f) - fall));
        }

        /// <summary>
        /// Eases the body upright and faces it where the player looks.
        /// </summary>
        public static void TurnUpright(in MotorContext context, Vector3 up, Vector3 forward)
        {
            Vector3 bodyUp = Vector3.RotateTowards(context.Body.Rotation * Vector3.up, up, context.Tuning.UprightTurnSpeed * Mathf.Deg2Rad * context.Delta, 0f);
            Vector3 facing = Vector3.ProjectOnPlane(forward, bodyUp);
            context.Body.SetRotation(Quaternion.LookRotation(facing.sqrMagnitude > 0.0001f ? facing : forward, bodyUp));
        }

        /// <summary>
        /// True if the body stands on something and isn't just leaving it.
        /// </summary>
        public static bool IsGrounded(in MotorContext context, Vector3 up)
        {
            return TryGetGround(context, up, out Vector3 ground) && Vector3.Dot(context.Body.Velocity, ground) <= GroundedRiseTolerance;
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
        /// True if there is ground just below the capsule, and which way it faces: a slightly
        /// thinner sphere swept down from the body's centre, in the body's own physics scene.
        /// Sweeps ignore colliders they start inside, so the body's own capsule isn't hit. Ground
        /// too steep to walk on, like the edge of a box, holds the body up but counts as level.
        /// </summary>
        private static bool TryGetGround(in MotorContext context, Vector3 up, out Vector3 ground)
        {
            PlayerTuning tuning = context.Tuning;
            float castRadius = tuning.CapsuleRadius * 0.95f;
            float distance = tuning.CapsuleHeight * 0.5f - castRadius + GroundCheckSlack;
            bool found = context.Body.Scene.SphereCast(context.Body.Body.position, castRadius, -up, out RaycastHit hit, distance, BodyLayers.GroundMask, QueryTriggerInteraction.Ignore);
            ground = found && Vector3.Dot(hit.normal, up) >= SteepestCosine ? hit.normal : up;
            return found;
        }
    }
}
