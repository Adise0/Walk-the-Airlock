using UnityEngine;
using UnityEngine.InputSystem;
using WTA.Core;
using WTA.Interaction;

namespace WTA.Player
{
    /// <summary>
    /// Reads the owner's keyboard and mouse through the WTA_Input asset (its generated WTAInput
    /// class). Held keys are read when a tick asks for them; presses ("since the last tick") are
    /// latched every frame so a quick tap between two ticks isn't lost.
    /// While a menu is open (<see cref="MenuGate"/>), the cursor is free and no input is sent. If
    /// the window loses the cursor some other way, a left click takes it back.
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
        /// A throw is being readied: the button went down with the cursor locked and no
        /// menu open, and is still down.
        /// </summary>
        private bool _throwHeld;

        /// <summary>
        /// The button was released since the last tick.
        /// </summary>
        private bool _throwReleased;

        /// <summary>
        /// Fire was pressed since the last tick.
        /// </summary>
        private bool _firePressed;

        /// <summary>
        /// Last hotbar key pressed since the last tick, from 1, or 0.
        /// </summary>
        private byte _slotKey;

        /// <summary>
        /// Mouse wheel direction since the last tick.
        /// </summary>
        private sbyte _slotStep;

        /// <summary>
        /// Fire has been held since a press that counted.
        /// </summary>
        private bool _fireHeld;

        /// <summary>
        /// A menu was open last frame.
        /// </summary>
        private bool _menuWasOpen;

        /// <summary>
        /// A menu was closed and the cursor is to be locked again. That waits until Esc is
        /// released, because the editor frees the cursor by itself when Esc goes down.
        /// </summary>
        private bool _lockPending;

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
        /// Latches presses, frees the cursor while a menu is open and locks it again afterwards. A
        /// click only fires if the cursor was already locked.
        /// </summary>
        private void Update()
        {
            if (MenuGate.IsOpen != _menuWasOpen)
            {
                _menuWasOpen = MenuGate.IsOpen;
                _lockPending = !_menuWasOpen;
                if (_menuWasOpen)
                    SetCursorLocked(false);
                _throwHeld = false;
                ClearPresses();
            }
            if (_menuWasOpen)
                return;
            if (_lockPending && !_input.Gameplay.Pause.IsPressed())
            {
                _lockPending = false;
                SetCursorLocked(true);
            }
            if (_input.Gameplay.Jump.WasPressedThisFrame())
                _jumpPressed = true;
            if (_input.Gameplay.Boots.WasPressedThisFrame())
                _bootsPressed = true;
            if (_input.Gameplay.Interact.WasPressedThisFrame())
                _interactPressed = true;
            if (_input.Gameplay.Drop.WasPressedThisFrame())
                _dropPressed = true;
            if (_input.Gameplay.Fire.WasPressedThisFrame() && Cursor.lockState == CursorLockMode.Locked)
                _firePressed = true;
            LatchThrow();
            LatchSlot();
            if (Cursor.lockState != CursorLockMode.Locked && WasClicked())
                SetCursorLocked(true);
        }

        /// <summary>
        /// Follows the button that readies a throw. Opening a menu meanwhile calls the throw off,
        /// because the release is then never reported.
        /// </summary>
        private void LatchThrow()
        {
            if (_input.Gameplay.Throw.WasPressedThisFrame() && Cursor.lockState == CursorLockMode.Locked)
                _throwHeld = true;
            if (!_throwHeld || _input.Gameplay.Throw.IsPressed())
                return;
            _throwHeld = false;
            _throwReleased = true;
        }

        /// <summary>
        /// Latches the hotbar keys and the mouse wheel. Wheel down is the next slot.
        /// </summary>
        private void LatchSlot()
        {
            if (_input.Gameplay.Slot1.WasPressedThisFrame())
                _slotKey = 1;
            if (_input.Gameplay.Slot2.WasPressedThisFrame())
                _slotKey = 2;
            if (_input.Gameplay.Slot3.WasPressedThisFrame())
                _slotKey = 3;
            if (_input.Gameplay.Slot4.WasPressedThisFrame())
                _slotKey = 4;
            float scroll = _input.Gameplay.SlotScroll.ReadValue<float>();
            if (scroll != 0f && Cursor.lockState == CursorLockMode.Locked)
                _slotStep = (sbyte)(scroll < 0f ? 1 : -1);
        }

        /// <summary>
        /// True while firing: the button went down with the cursor locked and is still down, or was
        /// tapped since the last tick.
        /// </summary>
        private bool IsFiring()
        {
            if (!_input.Gameplay.Fire.IsPressed() || Cursor.lockState != CursorLockMode.Locked)
                _fireHeld = false;
            else if (_firePressed)
                _fireHeld = true;
            return _firePressed || _fireHeld;
        }

        /// <summary>
        /// True if the left mouse button went down this frame. Read from the mouse itself, since
        /// the Gameplay map only has that button as Fire.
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
            if (MenuGate.IsOpen)
                return new PlayerInput { Look = look, LookFrame = lookFrame, InteractTarget = InteractionQuery.NoTarget };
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
                ThrowHeld = _throwHeld,
                ThrowReleased = _throwReleased,
                Fire = IsFiring(),
                SlotKey = _slotKey,
                SlotStep = _slotStep,
            };
            ClearPresses();
            return input;
        }

        /// <summary>
        /// Forgets the presses latched since the last tick.
        /// </summary>
        private void ClearPresses()
        {
            _jumpPressed = false;
            _bootsPressed = false;
            _interactPressed = false;
            _dropPressed = false;
            _throwReleased = false;
            _firePressed = false;
            _slotKey = 0;
            _slotStep = 0;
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
