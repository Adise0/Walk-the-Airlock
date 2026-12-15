using UnityEngine;
using UnityEngine.InputSystem;
using WTA.Session;

namespace WTA.DebugTools
{
    /// <summary>
    /// TEMPORARY until the ship's start console exists (M5): pressing F6 on any client asks the
    /// server to start the raid (the hauler starts moving and the raider starts its approach).
    /// Sits next to <see cref="RaidState"/> in the raid scene. Delete it once the console calls
    /// RaidState.StartRaid.
    /// </summary>
    [RequireComponent(typeof(RaidState))]
    public class DevApproachKey : MonoBehaviour
    {
        /// <summary>
        /// The raid state on this object.
        /// </summary>
        private RaidState _raidState;

        /// <summary>
        /// Finds the raid state.
        /// </summary>
        private void Awake()
        {
            _raidState = GetComponent<RaidState>();
        }

        /// <summary>
        /// Sends the request when F6 is pressed on a connected client.
        /// </summary>
        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.f6Key.wasPressedThisFrame)
                return;
            if (_raidState.IsClientStarted && !_raidState.IsRaidStarted)
                _raidState.RequestStartRaid();
        }
    }
}
