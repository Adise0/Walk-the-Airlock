using UnityEngine;
using WTA.Bodies;
using WTA.Core;
using WTA.Ships;

namespace WTA.Player
{
    /// <summary>
    /// The owner's view, kept relative to the frame the body is drawn in, so a turning ship
    /// doesn't drag the aim. Two kinds, picked by the mode of the latest simulated tick:
    /// - Upright (walking or on magboots): yaw and pitch around the body's up. The basis follows
    ///   the body's up as it changes, and any tilt left over from entering the upright view at an
    ///   angle eases out at the upright turn speed.
    /// - Free (floating): full 6-DoF; the mouse turns the view around its own axes and Q/E rolls
    ///   it.
    /// When the drawn frame changes, the view is carried over through world space, so it doesn't
    /// snap.
    /// Outputs: <see cref="LookRotation"/> and <see cref="LookFrame"/> (sent with each tick's
    /// input) and <see cref="WorldLook"/> (for the camera).
    /// Sits on the player prefab, enabled for the owner only; runs in Update.
    /// Replaces the PoC's ShipPlayer.UpdateLook and EnterUprightLook.
    /// </summary>
    public class PlayerLook : MonoBehaviour
    {
        /// <summary>
        /// Most the view pitches up or down, in degrees.
        /// </summary>
        private const float MaxPitch = 89f;

        /// <summary>
        /// Movement numbers (sensitivity, turn speed).
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

        /// <summary>
        /// The owner's mouse.
        /// </summary>
        [SerializeField]
        private PlayerInputReader _input;

        /// <summary>
        /// The drawn body, for its frame and up.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// The player's simulation, for the current movement mode.
        /// </summary>
        [SerializeField]
        private PlayerSim _sim;

        /// <summary>
        /// The view's base orientation: its up follows the body's up.
        /// </summary>
        private Quaternion _basis = Quaternion.identity;

        /// <summary>
        /// Leftover tilt from entering the upright view at an angle; eases back to none.
        /// </summary>
        private Quaternion _align = Quaternion.identity;

        /// <summary>
        /// Degrees turned around the basis's up.
        /// </summary>
        private float _yaw;

        /// <summary>
        /// Degrees looked up (negative) or down (positive).
        /// </summary>
        private float _pitch;

        /// <summary>
        /// True once the basis has been set up from the current view.
        /// </summary>
        private bool _upright;

        /// <summary>
        /// The view rotation, relative to <see cref="LookFrame"/>.
        /// </summary>
        public Quaternion LookRotation { get; private set; } = Quaternion.identity;

        /// <summary>
        /// The frame <see cref="LookRotation"/> is relative to.
        /// </summary>
        public int LookFrame { get; private set; } = FrameMath.World;

        /// <summary>
        /// The view rotation in world space, at the render tick.
        /// </summary>
        public Quaternion WorldLook { get; private set; } = Quaternion.identity;

        /// <summary>
        /// Starts looking the way a body faces, in its frame. Called by PlayerSim when the owner's
        /// body is placed at its spawn.
        /// </summary>
        public void ResetTo(int frame, Quaternion rotationInFrame)
        {
            LookFrame = frame;
            LookRotation = rotationInFrame;
            _upright = false;
        }

        /// <summary>
        /// Follows the drawn frame, then applies this frame's mouse movement.
        /// </summary>
        private void Update()
        {
            if (!SimClock.IsReady)
                return;
            double renderTick = SimClock.RenderTick;
            if (_view.DrawnFrame != LookFrame)
                CarryOverToFrame(_view.DrawnFrame, renderTick);

            Vector2 delta = _input.LookDelta * (_tuning.MouseSensitivity * GameSettings.Sensitivity);
            if (GameSettings.InvertY)
                delta.y = -delta.y;
            if (_sim.Mode == MoveMode.Float)
                UpdateFree(delta);
            else
                UpdateUpright(delta);
            WorldLook = FrameMath.RotationToWorld(LookFrame, renderTick, LookRotation);
        }

        /// <summary>
        /// Yaw and pitch around the drawn body's up, setting the basis up first if the view just
        /// became upright.
        /// </summary>
        private void UpdateUpright(Vector2 delta)
        {
            Vector3 bodyUp = _view.DrawnRotationInFrame * Vector3.up;
            if (!_upright)
                EnterUpright(bodyUp);
            else
                _basis = Quaternion.FromToRotation(_basis * Vector3.up, bodyUp) * _basis;

            _yaw += delta.x;
            _pitch = Mathf.Clamp(_pitch - delta.y, -MaxPitch, MaxPitch);
            _align = Quaternion.RotateTowards(_align, Quaternion.identity, _tuning.UprightTurnSpeed * Time.deltaTime);
            LookRotation = _align * _basis * Quaternion.Euler(_pitch, _yaw, 0f);
        }

        /// <summary>
        /// Turns the view around its own axes: mouse for pitch and yaw, Q/E for roll. The upright
        /// basis is set up again next time the view becomes upright.
        /// </summary>
        private void UpdateFree(Vector2 delta)
        {
            _upright = false;
            float roll = _input.Roll * _tuning.RollSpeed * Time.deltaTime;
            LookRotation = Quaternion.Normalize(LookRotation * Quaternion.Euler(-delta.y, delta.x, roll));
        }

        /// <summary>
        /// Re-expresses the view in a new frame through world space, so it keeps pointing the same
        /// way, and sets the upright basis up again from there.
        /// </summary>
        private void CarryOverToFrame(int frame, double renderTick)
        {
            Quaternion world = FrameMath.RotationToWorld(LookFrame, renderTick, LookRotation);
            LookRotation = FrameMath.RotationToFrame(frame, renderTick, world);
            LookFrame = frame;
            _upright = false;
        }

        /// <summary>
        /// Splits the current view into a basis around the body's up, a pitch, and a leftover
        /// tilt that will ease out, so entering the upright view never snaps.
        /// </summary>
        private void EnterUpright(Vector3 bodyUp)
        {
            Vector3 forward = LookRotation * Vector3.forward;
            Vector3 heading = Vector3.ProjectOnPlane(forward, bodyUp);
            if (heading.sqrMagnitude < 0.0001f)
                heading = Vector3.ProjectOnPlane(LookRotation * (Vector3.Dot(forward, bodyUp) > 0f ? Vector3.down : Vector3.up), bodyUp);
            _basis = Quaternion.LookRotation(heading, bodyUp);
            Vector3 relative = Quaternion.Inverse(_basis) * forward;
            _yaw = 0f;
            _pitch = Mathf.Clamp(-Mathf.Asin(Mathf.Clamp(relative.y, -1f, 1f)) * Mathf.Rad2Deg, -MaxPitch, MaxPitch);
            _align = LookRotation * Quaternion.Inverse(_basis * Quaternion.Euler(_pitch, 0f, 0f));
            _upright = true;
        }
    }
}
