#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using WTA.Core;
using WTA.Ships;

namespace WTA.DebugTools
{
    /// <summary>
    /// F3 text overlay for checking that every peer agrees. It shows the clock (local and server
    /// ticks, offset, and whether the offset is exact or estimated) and, per ship, a hash of its
    /// pose at the latest tick divisible by 30. That tick is the same on every peer, so the
    /// hashes must match across the server and all clients: if one differs, the pose isn't a pure
    /// function of the tick. Below each ship it shows how many times that ship's physics proxy
    /// stepped for the last tick: 1 normally, more right after a replay.
    /// Sits on a debug object in the raid scene. Compiled only in the editor and development
    /// builds. Replaces the PoC's on-screen tick readout.
    /// </summary>
    public class DebugOverlay : MonoBehaviour
    {
        /// <summary>
        /// Ticks between hashed poses: one second at 30 ticks per second.
        /// </summary>
        private const long HashInterval = 30;

        /// <summary>
        /// Whether the overlay is showing.
        /// </summary>
        [SerializeField]
        private bool _visible = true;

        /// <summary>
        /// Reused to build the overlay text each frame.
        /// </summary>
        private readonly StringBuilder _text = new();

        /// <summary>
        /// Toggles the overlay on F3.
        /// </summary>
        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.f3Key.wasPressedThisFrame)
                _visible = !_visible;
        }

        /// <summary>
        /// Draws the overlay in the top-right corner.
        /// </summary>
        private void OnGUI()
        {
            if (!_visible)
                return;
            BuildText();
            GUI.Label(new Rect(Screen.width - 330, 10, 320, 400), _text.ToString());
        }

        /// <summary>
        /// Writes the clock lines, then one line per ship.
        /// </summary>
        private void BuildText()
        {
            _text.Clear();
            if (!SimClock.IsReady)
            {
                _text.AppendLine("SimClock: not ready");
                return;
            }
            long hashTick = SimClock.SimTick / HashInterval * HashInterval;
            _text.AppendLine($"SimTick {SimClock.SimTick}   RenderTick {SimClock.RenderTick:F2}");
            _text.AppendLine($"Offset {SimClock.Offset} ({(SimClock.HasExactOffset ? "exact" : "estimated")})");
            _text.AppendLine($"Pose hashes at tick {hashTick}:");
            foreach (ShipRoot ship in ShipRegistry.All)
                AppendShip(ship, hashTick);
        }

        /// <summary>
        /// One ship's line: id, role, pose hash at the hash tick, and the approach start for the
        /// raider.
        /// </summary>
        private void AppendShip(ShipRoot ship, long hashTick)
        {
            if (!ship.Pose.IsReady)
            {
                _text.AppendLine($"  #{ship.ShipId} {ship.Role}: not ready");
                return;
            }
            ship.Pose.GetPose(hashTick, out Vector3 position, out Quaternion rotation);
            _text.Append($"  #{ship.ShipId} {ship.Role}: {HashPose(position, rotation):X8}");
            if (ship.Role == ShipRole.Raider)
            {
                long start = ship.Path.ApproachStartTick;
                _text.Append(start == ShipPairPath.NotStarted ? "  approach: waiting" : $"  approach at {start}");
            }
            _text.AppendLine();
            if (ship.Proxy != null)
                _text.AppendLine($"      proxy steps last tick {ship.Proxy.StepsLastTick} (max {ship.Proxy.MaxStepsPerTick})");
        }

        /// <summary>
        /// A hash of the exact bits of a pose, so even a last-digit difference between peers shows.
        /// </summary>
        private static uint HashPose(Vector3 position, Quaternion rotation)
        {
            uint hash = 2166136261;
            hash = Mix(hash, position.x);
            hash = Mix(hash, position.y);
            hash = Mix(hash, position.z);
            hash = Mix(hash, rotation.x);
            hash = Mix(hash, rotation.y);
            hash = Mix(hash, rotation.z);
            hash = Mix(hash, rotation.w);
            return hash;
        }

        /// <summary>
        /// One FNV-1a step over a float's bits.
        /// </summary>
        private static uint Mix(uint hash, float value)
        {
            return (hash ^ (uint)System.BitConverter.SingleToInt32Bits(value)) * 16777619;
        }
    }
}
#endif
