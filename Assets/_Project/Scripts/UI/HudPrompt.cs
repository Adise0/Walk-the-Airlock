using UnityEngine.UIElements;
using WTA.Interaction;
using WTA.Player;

namespace WTA.UI
{
    /// <summary>
    /// The middle of the screen: the crosshair, what F would do, what can be done with a carried
    /// crate or the tool in hand, and the ring that fills during a hold or before a throw. What can't be done now is grey, with the
    /// reason.
    /// Part of the <see cref="Hud"/>; plain C#.
    /// Replaces the temporary InteractionPrompt.
    /// </summary>
    public sealed class HudPrompt
    {
        /// <summary>
        /// USS class of the crosshair on something that can be used.
        /// </summary>
        private const string ActiveClass = "crosshair--active";

        /// <summary>
        /// USS class of a line that can't be done now.
        /// </summary>
        private const string BlockedClass = "prompt--blocked";

        /// <summary>
        /// The dot.
        /// </summary>
        private readonly VisualElement _crosshair;

        /// <summary>
        /// The ring around it.
        /// </summary>
        private readonly HoldRing _ring = new();

        /// <summary>
        /// What F does to what is looked at.
        /// </summary>
        private readonly Label _use;

        /// <summary>
        /// Dropping and throwing.
        /// </summary>
        private readonly Label _release;

        /// <summary>
        /// Securing the crate.
        /// </summary>
        private readonly Label _secure;

        /// <summary>
        /// Finds the parts and adds the ring.
        /// </summary>
        public HudPrompt(VisualElement root)
        {
            _crosshair = root.Q("crosshair");
            _use = root.Q<Label>("use");
            _release = root.Q<Label>("release");
            _secure = root.Q<Label>("secure");
            root.Q("centre").Add(_ring);
        }

        /// <summary>
        /// Shows what the player can do now. <paramref name="target"/> is what they look at, or
        /// null. While carrying, F goes to the target if it can be used, and else to securing, as
        /// in the simulation.
        /// </summary>
        public void Show(PlayerSim player, IInteractable target)
        {
            bool usable = false;
            string use = null;
            float progress = 0f;
            if (target != null)
            {
                usable = target.CanUse(player.InteractContext, out string reason);
                progress = usable ? player.GetHoldProgress(target) : 0f;
                use = usable ? $"[{(target.HoldSeconds > 0f ? "Hold F" : "F")}] {target.Prompt}" : $"{target.Prompt} ({reason})";
            }
            SetLine(_use, use, usable);
            _crosshair.EnableInClassList(ActiveClass, usable);

            string release = null;
            string secure = null;
            bool canRelease = false;
            bool canSecure = false;
            if (player.IsCarrying)
            {
                canRelease = player.CanRelease;
                release = canRelease ? ReleaseText(player.ThrowCharge) : "No room to let go";
                canSecure = player.CanSecure(out float secured, out bool blocked);
                if (!usable && canSecure)
                    progress = secured;
                if (!usable && (canSecure || blocked))
                    secure = canSecure ? "[Hold F] Secure crate" : "No room to secure it here";
            }
            else if (player.Tool != ToolKind.None)
            {
                canRelease = true;
                release = ReleaseText(player.ThrowCharge);
            }
            if (canRelease && progress <= 0f)
                progress = player.ThrowCharge;
            SetLine(_release, release, canRelease);
            SetLine(_secure, secure, canSecure);
            _ring.SetProgress(progress);
        }

        /// <summary>
        /// How to let go of what is in hand, or how to go on with a throw being readied.
        /// </summary>
        private static string ReleaseText(float charge)
        {
            if (charge <= 0f)
                return "[G] Drop   [Hold right mouse] Throw";
            return charge < 1f ? "Keep holding to throw" : "Release to throw";
        }

        /// <summary>
        /// Writes a line in capitals, or hides it if there is no text.
        /// </summary>
        private static void SetLine(Label line, string text, bool usable)
        {
            Hud.SetVisible(line, text != null);
            line.text = text == null ? "" : text.ToUpperInvariant();
            line.EnableInClassList(BlockedClass, !usable);
        }
    }
}
