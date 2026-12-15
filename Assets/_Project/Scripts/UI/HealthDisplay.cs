using UnityEngine;
using WTA.Core;
using WTA.Player;

namespace WTA.UI
{
    /// <summary>
    /// TEMPORARY until the real HUD (M8): draws the player's health as a bar above the hotbar,
    /// flashes the screen red when they are hit, and while dead or lost darkens it and counts down
    /// to the respawn.
    /// Sits on the player prefab; draws only for the owner, whose targeting is enabled.
    /// </summary>
    public class HealthDisplay : MonoBehaviour
    {
        /// <summary>
        /// Size of the bar, in pixels.
        /// </summary>
        private static readonly Vector2 _barSize = new(214f, 8f);

        /// <summary>
        /// Height of the bar above the bottom of the screen, in pixels: just over the hotbar.
        /// </summary>
        private const float BarBottom = 62f;

        /// <summary>
        /// Seconds the red flash takes to fade.
        /// </summary>
        private const float FlashSeconds = 0.4f;

        /// <summary>
        /// Share of health that must go at once to count as a hit. Corrections can shift a refill
        /// by a little.
        /// </summary>
        private const float HitShare = 0.05f;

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
        /// Health share last frame, to notice a hit.
        /// </summary>
        private float _lastShare = 1f;

        /// <summary>
        /// How strong the flash still is, from 1 to 0.
        /// </summary>
        private float _flash;

        /// <summary>
        /// Centred text, created on first use because GUI.skin only exists while drawing.
        /// </summary>
        private GUIStyle _style;

        /// <summary>
        /// Starts a flash when health went down, and fades it.
        /// </summary>
        private void Update()
        {
            float share = _sim.HealthShare;
            _flash = share < _lastShare - HitShare ? 1f : Mathf.MoveTowards(_flash, 0f, Time.deltaTime / FlashSeconds);
            _lastShare = share;
        }

        /// <summary>
        /// Draws the flash, then the bar or the countdown.
        /// </summary>
        private void OnGUI()
        {
            if (!_targeting.enabled || _sim.Body == null)
                return;
            Rect screen = new(0f, 0f, Screen.width, Screen.height);
            if (_flash > 0f)
                Fill(screen, new Color(0.8f, 0f, 0f, 0.35f * _flash));
            if (_sim.IsOut)
                DrawOut(screen);
            else
                DrawBar();
            GUI.color = Color.white;
        }

        /// <summary>
        /// Draws the bar, redder the less is left.
        /// </summary>
        private void DrawBar()
        {
            Rect bar = new((Screen.width - _barSize.x) * 0.5f, Screen.height - BarBottom - _barSize.y, _barSize.x, _barSize.y);
            Fill(bar, new Color(0f, 0f, 0f, 0.5f));
            bar.width *= _sim.HealthShare;
            Fill(bar, Color.Lerp(new Color(0.9f, 0.2f, 0.15f), Color.white, _sim.HealthShare));
        }

        /// <summary>
        /// Darkens the screen and says what happened and when the player is back.
        /// </summary>
        private void DrawOut(Rect screen)
        {
            Fill(screen, new Color(0f, 0f, 0f, 0.6f));
            _style ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 28 };
            double seconds = (_sim.RespawnAtTick - SimClock.SimTick) * SimClock.TickDelta;
            GUI.color = Color.white;
            GUI.Label(screen, $"{(_sim.IsDead ? "You died" : "Lost in space")}\nBack in {Mathf.Max(0f, (float)seconds):F1} s", _style);
        }

        /// <summary>
        /// Fills a rectangle with one colour.
        /// </summary>
        private static void Fill(Rect area, Color color)
        {
            GUI.color = color;
            GUI.DrawTexture(area, Texture2D.whiteTexture);
        }
    }
}
