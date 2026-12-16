using UnityEngine;

namespace WTA.Player
{
    /// <summary>
    /// Floating in zero-g on suit thrusters. The body turns toward the look; thrust follows the
    /// look (WASD in its plane, Space/Ctrl along its up) and momentum is kept: there is no brake,
    /// so stopping means thrusting the other way. Inside a ship's frame the ship's felt motion
    /// pushes the body too. In a narrow doorway to the outside the body stands up by itself, as it
    /// wouldn't fit through on its side; the view isn't turned.
    /// Called by <see cref="PlayerMotor"/> whenever neither gravity nor magboots hold the body,
    /// in a ship's frame or the world.
    /// Replaces the PoC's ShipPlayer.Float.
    /// </summary>
    public static class FloatMode
    {
        /// <summary>
        /// Runs one floating tick.
        /// </summary>
        public static void Step(in MotorContext context)
        {
            PlayerTuning tuning = context.Tuning;
            PlayerInput input = context.Input;
            float delta = context.Delta;
            float vertical = (input.Up ? 1f : 0f) - (input.Down ? 1f : 0f);
            Vector3 thrust = Vector3.ClampMagnitude(context.Look * new Vector3(input.Move.x, vertical, input.Move.y), 1f);
            float strength = context.Carrying ? tuning.FloatThrust * tuning.CarryThrustMultiplier : tuning.FloatThrust;
            context.Body.SetVelocity(context.Body.Velocity + (context.Fictitious + thrust * strength) * delta);

            bool standsUp = context.Ship != null && context.Ship.Zones.IsInNarrowDoorway(context.Body.Position, context.Body.Velocity, tuning.CapsuleHeight);
            Quaternion facing = standsUp ? Quaternion.LookRotation(WalkMode.Heading(context.Look, Vector3.up), Vector3.up) : context.Look;
            float turnSpeed = standsUp ? tuning.BootTurnSpeed : tuning.UprightTurnSpeed;
            context.Body.SetRotation(Quaternion.RotateTowards(context.Body.Rotation, facing, turnSpeed * delta));
        }
    }
}
