using UnityEngine;
using WTA.Bodies;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// Everything a movement mode needs for one tick, gathered once by <see cref="PlayerMotor"/>
    /// so the modes stay small and never look anything up themselves. All vectors are in the
    /// body's frame space.
    /// </summary>
    public readonly struct MotorContext
    {
        /// <summary>
        /// The body being moved.
        /// </summary>
        public readonly FrameBody Body;

        /// <summary>
        /// The view rotation in the body's frame.
        /// </summary>
        public readonly Quaternion Look;

        /// <summary>
        /// This tick's input.
        /// </summary>
        public readonly PlayerInput Input;

        /// <summary>
        /// Movement numbers.
        /// </summary>
        public readonly PlayerTuning Tuning;

        /// <summary>
        /// The ship whose frame the body is in, or null in the world.
        /// </summary>
        public readonly ShipRoot Ship;

        /// <summary>
        /// Artificial gravity at the body. Zero outside gravity zones and in the world.
        /// </summary>
        public readonly Vector3 Gravity;

        /// <summary>
        /// The ship's motion as felt by the body (fictitious acceleration, already scaled by the
        /// ship's inertial dampening). Zero in the world.
        /// </summary>
        public readonly Vector3 Fictitious;

        /// <summary>
        /// Seconds this tick lasts.
        /// </summary>
        public readonly float Delta;

        /// <summary>
        /// Fills every field.
        /// </summary>
        public MotorContext(FrameBody body, Quaternion look, PlayerInput input, PlayerTuning tuning, ShipRoot ship, Vector3 gravity, Vector3 fictitious, float delta)
        {
            Body = body;
            Look = look;
            Input = input;
            Tuning = tuning;
            Ship = ship;
            Gravity = gravity;
            Fictitious = fictitious;
            Delta = delta;
        }
    }
}
