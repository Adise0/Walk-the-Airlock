using UnityEngine;
using WTA.Player;

namespace WTA.UI
{
    /// <summary>
    /// TEMPORARY until the real HUD (M8): draws the hotbar at the bottom of the screen, with the
    /// slot in use lit. While carrying a crate every slot is grey, since both hands are taken.
    /// Sits on the player prefab; draws only for the owner, whose targeting is enabled,
    /// and not while they are dead or lost.
    /// </summary>
    public class HotbarDisplay : MonoBehaviour
    {
        /// <summary>
        /// Width of one slot, in pixels.
        /// </summary>
        private const float SlotWidth = 110f;

        /// <summary>
        /// Height of one slot, in pixels.
        /// </summary>
        private const float SlotHeight = 36f;

        /// <summary>
        /// Slot names, in <see cref="HotbarSlot"/> order.
        /// </summary>
        private static readonly string[] _names = { "1  Hands", "2  Rifle" };

        /// <summary>
        /// The local player.
        /// </summary>
        [SerializeField]
        private PlayerSim _sim;

        /// <summary>
        /// Enabled for the owner only, which tells whose screen this is.
        /// </summary>
        [SerializeField]
        private PlayerTargeting _targeting;

        /// <summary>
        /// Draws the slots side by side.
        /// </summary>
        private void OnGUI()
        {
            if (!_targeting.enabled || _sim.Body == null || _sim.IsOut)
                return;
            float left = (Screen.width - SlotWidth * _names.Length) * 0.5f;
            for (int i = 0; i < _names.Length; i++)
            {
                bool selected = (int)_sim.Slot == i && !_sim.IsCarrying;
                GUI.color = selected ? Color.white : new Color(1f, 1f, 1f, 0.35f);
                GUI.Box(new Rect(left + SlotWidth * i, Screen.height - SlotHeight - 16f, SlotWidth - 6f, SlotHeight), _names[i]);
            }
            GUI.color = Color.white;
        }
    }
}
