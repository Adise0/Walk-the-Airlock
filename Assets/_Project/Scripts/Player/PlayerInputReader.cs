using UnityEngine;

namespace WTA.Player
{
    /// <summary>
    /// Reads the owner's keyboard and mouse through the WTA_Input asset (its generated WTAInput
    /// class). Held keys are read when a tick asks for them; presses ("since the last tick") are
    /// latched every frame so a quick tap between two ticks isn't lost.
    /// Only the Gameplay map is used until the menus exist (M8); until then Esc frees or locks
    /// the cursor.
    /// Sits on the player prefab and is enabled only for the owner by PlayerSim. PlayerLook reads
    /// the mouse from here; PlayerSim builds each tick's PlayerInput from here.
    /// Replaces the PoC's input region in ShipPlayer (the template actions plus hand-made extras).
    /// </summary>
    public class PlayerInputReader : MonoBehaviour
    {
        /// <summary>
        /// The generated input wrapper.
        /// </summary>
        private WTAInput _input;

        /// <summary>
        /// Jump was pressed since the last tick.
        /// </summary>
        private bool _jumpPressed;

        /// <summary>
        /// Mouse movement this frame, in counts. Zero while the cursor is free.
        /// </summary>
        public Vector2 LookDelta => Cursor.lockState == CursorLockMode.Locked ? _input.Gameplay.Look.ReadValue<Vector2>() : Vector2.zero;

        /// <summary>
        /// Q/E this frame: positive rolls counter-clockwise.
        /// </summary>
        public float Roll => _input.Gameplay.Roll.ReadValue<float>();

        /// <summary>
        /// Creates the input wrapper.
        /// </summary>
        private void Awake()
        {
            _input = new WTAInput();
        }

        /// <summary>
        /// Turns the Gameplay map on and locks the cursor.
        /// </summary>
        private void OnEnable()
        {
            _input.Gameplay.Enable();
            SetCursorLocked(true);
        }

        /// <summary>
        /// Turns the Gameplay map off and frees the cursor.
        /// </summary>
        private void OnDisable()
        {
            _input.Gameplay.Disable();
            SetCursorLocked(false);
        }

        /// <summary>
        /// Releases the input wrapper.
        /// </summary>
        private void OnDestroy()
        {
            _input.Dispose();
        }

        /// <summary>
        /// Latches presses and handles Esc.
        /// </summary>
        private void Update()
        {
            if (_input.Gameplay.Jump.WasPressedThisFrame())
                _jumpPressed = true;
            if (_input.Gameplay.Pause.WasPressedThisFrame())
                SetCursorLocked(Cursor.lockState != CursorLockMode.Locked);
        }

        /// <summary>
        /// This tick's input, with the given look, and clears the latched presses.
        /// </summary>
        public PlayerInput Consume(Quaternion look, int lookFrame)
        {
            PlayerInput input = new()
            {
                Move = _input.Gameplay.Move.ReadValue<Vector2>(),
                Look = look,
                LookFrame = lookFrame,
                JumpPressed = _jumpPressed,
                Sprint = _input.Gameplay.Sprint.IsPressed(),
            };
            _jumpPressed = false;
            return input;
        }

        /// <summary>
        /// Locks and hides the cursor, or frees and shows it.
        /// </summary>
        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }
    }
}
