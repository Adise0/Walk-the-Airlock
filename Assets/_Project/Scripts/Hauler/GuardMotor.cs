using UnityEngine;
using WTA.Bodies;
using WTA.Ships;

namespace WTA.Hauler
{
    /// <summary>
    /// Moves a guard's body for one tick. In gravity it walks. Without gravity its boots, which are
    /// always on, hold it to the hull, and it walks on any side of it, over edges too. Knocked off,
    /// it flies slowly back to the hull. It never jumps.
    /// It uses the same surface search as the players' magboots
    /// (<see cref="ShipZones.TryGetSurface"/>), but is a motor of its own: guards have no input,
    /// aren't predicted, and need far less than players do.
    /// Plain C#, one per guard, server only.
    /// New in the slice.
    /// </summary>
    public sealed class GuardMotor
    {
        /// <summary>
        /// How far beyond standing height the boots hold on, in metres.
        /// </summary>
        private const float BootReach = 0.5f;

        /// <summary>
        /// Gap kept between the feet and the hull on boots, in metres.
        /// </summary>
        private const float Clearance = 0.02f;

        /// <summary>
        /// How close to a wall, beyond touching it, walking into it climbs it, in metres.
        /// </summary>
        private const float WallClimbGap = 0.15f;

        /// <summary>
        /// How fast a height error on boots turns into speed toward or off the hull, per second.
        /// </summary>
        private const float HeightCorrection = 10f;

        /// <summary>
        /// Most speed used to correct the height, in m/s.
        /// </summary>
        private const float MaxHeightSpeed = 4f;

        /// <summary>
        /// How far below the feet the ground check reaches, in metres.
        /// </summary>
        private const float GroundSlack = 0.08f;

        /// <summary>
        /// How far a drifting guard looks for hull to return to, in metres.
        /// </summary>
        private const float DriftReach = 8f;

        /// <summary>
        /// Distance along the surface below which a goal counts as reached, in metres.
        /// </summary>
        private const float ArrivedDistance = 0.15f;

        /// <summary>
        /// Distance along the surface below which something is too straight above or below to turn
        /// toward it, in metres.
        /// </summary>
        private const float TurnDistance = 0.3f;

        /// <summary>
        /// The ship the guard belongs to.
        /// </summary>
        private readonly ShipRoot _ship;

        /// <summary>
        /// Guard numbers.
        /// </summary>
        private readonly GuardConfig _config;

        /// <summary>
        /// Which way the surface stood on faces, ship-local. Zero while drifting.
        /// </summary>
        private Vector3 _surfaceUp;

        /// <summary>
        /// A motor for one guard.
        /// </summary>
        public GuardMotor(ShipRoot ship, GuardConfig config)
        {
            _ship = ship;
            _config = config;
        }

        /// <summary>
        /// Runs one tick. <paramref name="goal"/> is where to walk, ship-local, or null to stand;
        /// <paramref name="lookAt"/> is what to face. <paramref name="tick"/> is the tick whose
        /// result the body holds.
        /// </summary>
        public void Step(FrameBody body, Vector3? goal, Vector3 lookAt, long tick, float delta)
        {
            if (body.Ship != _ship)
            {
                _surfaceUp = Vector3.zero;
                ReturnToShip(body, tick, delta);
                return;
            }
            Vector3 gravity = _ship.Zones.GetGravity(body.Position);
            if (gravity != Vector3.zero)
            {
                _surfaceUp = -gravity.normalized;
                Walk(body, goal, lookAt, gravity, delta);
                return;
            }
            float reach = _config.Height * 0.5f + BootReach;
            Vector3 push = goal.HasValue ? (goal.Value - body.Position).normalized : Vector3.zero;
            if (_ship.Zones.TryGetSurface(body.Position, reach, _surfaceUp, push, _config.Radius + WallClimbGap, out Vector3 up, out float distance))
            {
                _surfaceUp = up;
                WalkOnHull(body, goal, lookAt, distance, delta);
                return;
            }
            _surfaceUp = Vector3.zero;
            DriftToHull(body, delta);
        }

        /// <summary>
        /// Walks on a deck, falling if there is none below.
        /// </summary>
        private void Walk(FrameBody body, Vector3? goal, Vector3 lookAt, Vector3 gravity, float delta)
        {
            Vector3 up = _surfaceUp;
            Turn(body, up, lookAt, delta);
            float fall = Vector3.Dot(body.Velocity, up);
            if (IsGrounded(body, -up))
                fall = Mathf.Min(fall, 0f);
            fall -= gravity.magnitude * delta;
            body.SetVelocity(Sideways(body, goal, up, delta) + up * fall);
        }

        /// <summary>
        /// Walks on the hull, hovering just off it like the players do on magboots. While still
        /// turning over an edge the body reaches less far down, so it may come closer.
        /// </summary>
        private void WalkOnHull(FrameBody body, Vector3? goal, Vector3 lookAt, float distance, float delta)
        {
            Vector3 up = _surfaceUp;
            Turn(body, up, lookAt, delta);
            float upright = Mathf.Abs(Vector3.Dot(body.Rotation * Vector3.up, up));
            float standing = _config.Radius + (_config.Height * 0.5f - _config.Radius) * upright + Clearance;
            float wanted = Mathf.Clamp((standing - distance) * HeightCorrection, -MaxHeightSpeed, MaxHeightSpeed);
            float rise = Mathf.MoveTowards(Vector3.Dot(body.Velocity, up), wanted, _config.Acceleration * delta);
            body.SetVelocity(Sideways(body, goal, up, delta) + up * rise);
        }

        /// <summary>
        /// The velocity along the surface, brought closer to the wanted one. With the goal straight
        /// above or below it stands still.
        /// </summary>
        private Vector3 Sideways(FrameBody body, Vector3? goal, Vector3 up, float delta)
        {
            Vector3 wish = Vector3.zero;
            if (goal.HasValue)
            {
                Vector3 across = Vector3.ProjectOnPlane(goal.Value - body.Position, up);
                if (across.magnitude > ArrivedDistance)
                    wish = across.normalized * _config.WalkSpeed;
            }
            return Vector3.MoveTowards(Vector3.ProjectOnPlane(body.Velocity, up), wish, _config.Acceleration * delta);
        }

        /// <summary>
        /// Turns the body upright on the surface and toward what it looks at.
        /// </summary>
        private void Turn(FrameBody body, Vector3 up, Vector3 lookAt, float delta)
        {
            Vector3 forward = Vector3.ProjectOnPlane(lookAt - body.Position, up);
            if (forward.magnitude < TurnDistance)
                forward = Vector3.ProjectOnPlane(body.Rotation * Vector3.forward, up);
            if (forward.sqrMagnitude < 0.0001f)
                forward = Vector3.ProjectOnPlane(body.Rotation * Vector3.up, up);
            Quaternion wanted = Quaternion.LookRotation(forward, up);
            body.SetRotation(Quaternion.RotateTowards(body.Rotation, wanted, _config.TurnSpeed * delta));
        }

        /// <summary>
        /// Flies to the nearest hull, or to the middle of the ship if none is near.
        /// </summary>
        private void DriftToHull(FrameBody body, float delta)
        {
            Vector3 way = _ship.HullBounds.center - body.Position;
            if (_ship.Zones.TryGetSurface(body.Position, DriftReach, Vector3.zero, Vector3.zero, 0f, out Vector3 up, out _))
                way = -up;
            body.SetVelocity(Vector3.MoveTowards(body.Velocity, way.normalized * _config.DriftSpeed, _config.DriftAcceleration * delta));
        }

        /// <summary>
        /// Outside its ship's frame: flies back to it, keeping up with how the ship moves.
        /// </summary>
        private void ReturnToShip(FrameBody body, long tick, float delta)
        {
            Vector3 position = body.Position;
            Quaternion rotation = body.Rotation;
            FrameMath.ToWorld(body.Frame, tick, ref position, ref rotation);
            Vector3 world = position;
            FrameMath.ToFrame(_ship.ShipId, tick, ref position, ref rotation);
            Vector3 way = (_ship.HullBounds.center - position).normalized * _config.DriftSpeed;
            Vector3 wanted = FrameMath.VelocityToWorld(_ship.ShipId, tick, position, way);
            wanted = FrameMath.VelocityToFrame(body.Frame, tick, world, wanted);
            body.SetVelocity(Vector3.MoveTowards(body.Velocity, wanted, _config.DriftAcceleration * delta));
        }

        /// <summary>
        /// True if there is something to stand on just below the feet. The sweep starts inside the
        /// guard's own capsule, which sweeps ignore.
        /// </summary>
        private bool IsGrounded(FrameBody body, Vector3 down)
        {
            float radius = _config.Radius * 0.95f;
            float distance = _config.Height * 0.5f - radius + GroundSlack;
            return body.Scene.SphereCast(body.Body.position, radius, down, out _, distance, Physics.AllLayers, QueryTriggerInteraction.Ignore);
        }
    }
}
