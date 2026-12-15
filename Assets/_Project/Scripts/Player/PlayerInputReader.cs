using UnityEngine;
using UnityEngine.InputSystem;

namespace WTA.Player
{
    /// <summary>
    /// Reads the owner's keyboard and mouse through the WTA_Input asset (its generated WTAInput
    /// class). Held keys are read when a tick asks for them; presses ("since the last tick") are
    /// latched every frame so a quick tap between two ticks isn't lost.
    /// Only the Gameplay map is used until the menus exist (M8); until then Esc frees the cursor
    /// and a left click locks it again.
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
        /// Magboots were toggled since the last tick.
        /// </summary>
        private bool _bootsPressed;

        /// <summary>
        /// Interact was pressed since the last tick.
        /// </summary>
        private bool _interactPressed;

        /// <summary>
        /// Drop was pressed since the last tick.
        /// </summary>
        private bool _dropPressed;

        /// <summary>
        /// Throw was pressed since the last tick.
        /// </summary>
        private bool _throwPressed;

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
        /// Latches presses, frees the cursor on Esc and locks it again on a click. A click only
        /// throws if the cursor was already locked.
        /// </summary>
        private void Update()
        {
            if (_input.Gameplay.Jump.WasPressedThisFrame())
                _jumpPressed = true;
            if (_input.Gameplay.Boots.WasPressedThisFrame())
                _bootsPressed = true;
            if (_input.Gameplay.Interact.WasPressedThisFrame())
                _interactPressed = true;
            if (_input.Gameplay.Drop.WasPressedThisFrame())
                _dropPressed = true;
            if (_input.Gameplay.Throw.WasPressedThisFrame() && Cursor.lockState == CursorLockMode.Locked)
                _throwPressed = true;
            if (_input.Gameplay.Pause.WasPressedThisFrame())
                SetCursorLocked(false);
            else if (Cursor.lockState != CursorLockMode.Locked && WasClicked())
                SetCursorLocked(true);
        }

        /// <summary>
        /// True if the left mouse button went down this frame. Read from the mouse itself, since
        /// the Gameplay map only has that button as Throw.
        /// </summary>
        private static bool WasClicked()
        {
            Mouse mouse = Mouse.current;
            return mouse != null && mouse.leftButton.wasPressedThisFrame;
        }

        /// <summary>
        /// This tick's input, with the given look and aimed-at interactable, and clears the latched
        /// presses.
        /// </summary>
        public PlayerInput Consume(Quaternion look, int lookFrame, int interactTarget)
        {
            PlayerInput input = new()
            {
                Move = _input.Gameplay.Move.ReadValue<Vector2>(),
                Look = look,
                LookFrame = lookFrame,
                JumpPressed = _jumpPressed,
                Up = _input.Gameplay.Jump.IsPressed(),
                Down = _input.Gameplay.Down.IsPressed(),
                Sprint = _input.Gameplay.Sprint.IsPressed(),
                BootsToggle = _bootsPressed,
                InteractPressed = _interactPressed,
                InteractHeld = _input.Gameplay.Interact.IsPressed(),
                InteractTarget = interactTarget,
                DropPressed = _dropPressed,
                ThrowPressed = _throwPressed,
            };
            _jumpPressed = false;
            _bootsPressed = false;
            _interactPressed = false;
            _dropPressed = false;
            _throwPressed = false;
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
