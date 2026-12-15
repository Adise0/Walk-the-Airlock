using UnityEngine;
using WTA.Interaction;
using WTA.Player;

namespace WTA.UI
{
    /// <summary>
    /// TEMPORARY until the real HUD (M8): draws the crosshair and, under it, what F does to the
    /// thing the player aims at, with the hold's progress as a percentage. Blocked uses are grey
    /// and say why. While carrying, it also shows how to secure the crate and let go.
    /// Sits on the player prefab; draws only for the owner, whose targeting is enabled,
    /// and not while they are dead or lost.
    /// </summary>
    public class InteractionPrompt : MonoBehaviour
    {
        /// <summary>
        /// Side of the crosshair dot, in pixels.
        /// </summary>
        private const float DotSize = 4f;

        /// <summary>
        /// The local player, for the hold and for what they may use.
        /// </summary>
        [SerializeField]
        private PlayerSim _sim;

        /// <summary>
        /// What the player aims at.
        /// </summary>
        [SerializeField]
        private PlayerTargeting _targeting;

        /// <summary>
        /// Centred text, created on first use because GUI.skin only exists while drawing.
        /// </summary>
        private GUIStyle _style;

        /// <summary>
        /// Draws the dot and the prompt.
        /// </summary>
        private void OnGUI()
        {
            if (!_targeting.enabled || _sim.Body == null || _sim.IsOut)
                return;
            Vector2 centre = new(Screen.width * 0.5f, Screen.height * 0.5f);
            IInteractable target = _targeting.Target;
            GUI.color = target == null ? new Color(1f, 1f, 1f, 0.4f) : Color.white;
            GUI.DrawTexture(new Rect(centre.x - DotSize * 0.5f, centre.y - DotSize * 0.5f, DotSize, DotSize), Texture2D.whiteTexture);
            if (target != null)
                DrawPrompt(target, centre);
            if (_sim.IsCarrying)
                DrawCarrying(centre);
            GUI.color = Color.white;
        }

        /// <summary>
        /// Draws one line under the crosshair for a target.
        /// </summary>
        private void DrawPrompt(IInteractable target, Vector2 centre)
        {
            bool usable = target.CanUse(_sim.InteractContext, out string blockedReason);
            GUI.color = usable ? Color.white : Color.grey;
            string text = usable ? UsableText(target) : $"{target.Prompt} ({blockedReason})";
            DrawLine(text, centre, 24f);
        }

        /// <summary>
        /// Draws the line for securing, if the player looks at a spot for it and F isn't taken by
        /// something else, and the line for letting go. Each is grey while there is no room.
        /// </summary>
        private void DrawCarrying(Vector2 centre)
        {
            IInteractable target = _targeting.Target;
            bool targetUsable = target != null && target.CanUse(_sim.InteractContext, out _);
            bool canSecure = _sim.CanSecure(out float progress, out bool blocked);
            if (!targetUsable && (canSecure || blocked))
            {
                GUI.color = canSecure ? Color.white : Color.grey;
                string percent = progress > 0f ? $"  {progress * 100f:F0}%" : "";
                DrawLine(canSecure ? $"[Hold F] Secure crate{percent}" : "No room to secure it here", centre, 84f);
            }
            bool room = _sim.CanRelease;
            GUI.color = room ? Color.white : Color.grey;
            DrawLine(room ? "[G] Drop   [LMB] Throw" : "No room to let go", centre, 54f);
        }

        /// <summary>
        /// Draws one centred line, so many pixels under the crosshair, in the current colour.
        /// </summary>
        private void DrawLine(string text, Vector2 centre, float below)
        {
            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 18 };
            GUI.Label(new Rect(centre.x - 300f, centre.y + below, 600f, 30f), text, _style);
        }

        /// <summary>
        /// The key to press, what it does, and the progress while holding.
        /// </summary>
        private string UsableText(IInteractable target)
        {
            if (target.HoldSeconds <= 0f)
                return $"[F] {target.Prompt}";
            float progress = _sim.GetHoldProgress(target);
            return progress > 0f ? $"[Hold F] {target.Prompt}  {progress * 100f:F0}%" : $"[Hold F] {target.Prompt}";
        }
    }
}
