using UnityEngine;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// Climbing a <see cref="LadderVolume"/> in gravity. Walking toward the ladder climbs, walking
    /// away from it goes down, and standing still holds on. At the top, walking on steps onto the
    /// floor there; walking off that floor over the ladder goes down it. Jumping lets go.
    /// On the ground it takes over only once the player walks at the ladder, so one can walk past.
    /// Called by <see cref="PlayerMotor"/> before <see cref="WalkMode"/>, which does everything the
    /// ladder doesn't. All vectors are ship-local.
    /// New in the slice.
    /// </summary>
    public static class LadderMode
    {
        /// <summary>
        /// How far outside the ladder's box the feet may be, in metres.
        /// </summary>
        private const float Margin = 0.1f;

        /// <summary>
        /// Share of the movement that must go toward the ladder to get on it from the ground.
        /// </summary>
        private const float MountShare = 0.5f;

        /// <summary>
        /// How far above the upper floor the feet are lifted to step onto it, in metres.
        /// </summary>
        private const float StepHeight = 0.05f;

        /// <summary>
        /// How quickly a climber is drawn to the middle of the ladder: share of the way per second,
        /// and at most this many m/s.
        /// </summary>
        private const float CentreRate = 8f, CentreSpeed = 2f;

        /// <summary>
        /// Speed of a jump off the ladder, away from it and up, in m/s.
        /// </summary>
        private const float JumpAway = 4.5f, JumpUp = 2.5f;

        /// <summary>
        /// Seconds after a jump before a ladder can be held again.
        /// </summary>
        private const float PauseSeconds = 0.5f;

        /// <summary>
        /// Runs one tick on a ladder. False, with nothing done, if the player isn't on one.
        /// <paramref name="pauseTicks"/> is how long ladders are still ignored, and is set by a jump.
        /// </summary>
        public static bool TryStep(in MotorContext context, ref int pauseTicks)
        {
            if (pauseTicks > 0)
            {
                pauseTicks--;
                return false;
            }
            PlayerTuning tuning = context.Tuning;
            Vector3 up = -context.Gravity.normalized;
            Vector3 feet = context.Body.Position - up * (tuning.CapsuleHeight * 0.5f);
            if (!context.Ship.Zones.TryGetLadder(feet, Margin, out LadderVolume ladder))
                return false;

            Vector3 forward = WalkMode.Heading(context.Look, up);
            Vector2 move = Vector2.ClampMagnitude(context.Input.Move, 1f);
            Vector3 wish = forward * move.y + Vector3.Cross(up, forward) * move.x;
            float toward = Vector3.Dot(wish, ladder.Into);
            Vector3 place = ladder.Locate(feet);
            bool isAtTop = place.y > -StepHeight;
            if (WalkMode.IsGrounded(context, up) && (isAtTop || toward < MountShare || context.Input.JumpPressed))
                return false;

            WalkMode.TurnUpright(context, up, forward);
            if (context.Input.JumpPressed)
            {
                pauseTicks = Mathf.CeilToInt(PauseSeconds / context.Delta);
                context.Body.SetVelocity(ladder.Up * JumpUp - ladder.Into * JumpAway);
                return true;
            }

            float speed = tuning.LadderSpeed * (context.Carrying ? tuning.CarryWalkMultiplier : 1f);
            float climb = Mathf.Min(toward * speed, (StepHeight - place.y) / context.Delta);
            float inward = isAtTop && toward > 0f ? toward * tuning.WalkSpeed : Centre(place.z);
            context.Body.SetVelocity(ladder.Up * climb + ladder.Into * inward + ladder.Right * Centre(place.x));
            return true;
        }

        /// <summary>
        /// The speed that brings a climber back to the middle, from how far off they are.
        /// </summary>
        private static float Centre(float offset)
        {
            return Mathf.Clamp(-offset * CentreRate, -CentreSpeed, CentreSpeed);
        }
    }
}
