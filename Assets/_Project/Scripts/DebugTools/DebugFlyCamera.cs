#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine;
using UnityEngine.InputSystem;
using WTA.Core;

namespace WTA.DebugTools
{
    /// <summary>
    /// A free camera for the server editor, which has no player of its own: hold the right mouse
    /// button to look, WASD to move, Q/E down/up, Shift to go faster. It does nothing on a peer
    /// with a client running, where the player's camera rig drives the camera instead.
    /// Sits on the raid scene's camera. Compiled only in the editor and development builds.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class DebugFlyCamera : MonoBehaviour
    {
        /// <summary>
        /// Flying speed, in m/s.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _speed = 15f;

        /// <summary>
        /// Speed multiplier while Shift is held.
        /// </summary>
        [SerializeField, Min(1f)]
        private float _fastMultiplier = 5f;

        /// <summary>
        /// Degrees turned per mouse count.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _sensitivity = 0.15f;

        /// <summary>
        /// Degrees around world up.
        /// </summary>
        private float _yaw;

        /// <summary>
        /// Degrees up or down.
        /// </summary>
        private float _pitch;

        /// <summary>
        /// Starts from the camera's current facing.
        /// </summary>
        private void Start()
        {
            Vector3 euler = transform.eulerAngles;
            _yaw = euler.y;
            _pitch = euler.x > 180f ? euler.x - 360f : euler.x;
        }

        /// <summary>
        /// Looks and flies, on a peer that runs only the server.
        /// </summary>
        private void Update()
        {
            if (!SimClock.IsServerOnly)
                return;
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (keyboard == null || mouse == null)
                return;
            if (mouse.rightButton.isPressed)
            {
                Vector2 delta = mouse.delta.ReadValue() * _sensitivity;
                _yaw += delta.x;
                _pitch = Mathf.Clamp(_pitch - delta.y, -89f, 89f);
                transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            }
            Vector3 move = new(
                (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.eKey.isPressed ? 1f : 0f) - (keyboard.qKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));
            float speed = keyboard.leftShiftKey.isPressed ? _speed * _fastMultiplier : _speed;
            transform.position += transform.rotation * move * (speed * Time.deltaTime);
        }
    }
}
#endif
