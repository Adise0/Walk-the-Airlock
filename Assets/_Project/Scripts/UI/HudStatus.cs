using UnityEngine;
using UnityEngine.UIElements;
using WTA.Loot;
using WTA.Player;

namespace WTA.UI
{
    /// <summary>
    /// How the player is doing: health, what is in hand, whether they are in gravity, holding on
    /// with the boots or floating, whether the boots are on, and the crew's secured cargo. It also
    /// flashes the screen red on a hit.
    /// Part of the <see cref="Hud"/>; plain C#. Which icon goes with what is in Hud.uss.
    /// Replaces the temporary HealthDisplay and HotbarDisplay.
    /// </summary>
    public sealed class HudStatus
    {
        /// <summary>
        /// Seconds the red flash takes to fade.
        /// </summary>
        private const float FlashSeconds = 0.4f;

        /// <summary>
        /// Opacity of the flash at its strongest.
        /// </summary>
        private const float FlashOpacity = 0.35f;

        /// <summary>
        /// Share of health that must go at once to count as a hit, so small corrections don't flash.
        /// </summary>
        private const float HitShare = 0.05f;

        /// <summary>
        /// Share of health below which the bar turns red.
        /// </summary>
        private const float LowShare = 0.35f;

        /// <summary>
        /// Segments of the health bar.
        /// </summary>
        private const int SegmentCount = 20;

        /// <summary>
        /// The full-screen flash.
        /// </summary>
        private readonly VisualElement _flashElement;

        /// <summary>
        /// The health bar with its icon.
        /// </summary>
        private readonly VisualElement _health;

        /// <summary>
        /// The segments of the bar, from left to right.
        /// </summary>
        private readonly VisualElement[] _segments = new VisualElement[SegmentCount];

        /// <summary>
        /// Health in figures.
        /// </summary>
        private readonly Label _healthText;

        /// <summary>
        /// The hotbar slots, in the order of <see cref="HotbarSlot"/>.
        /// </summary>
        private readonly VisualElement[] _slots;

        /// <summary>
        /// Icon for how the player moves.
        /// </summary>
        private readonly VisualElement _modeIcon;

        /// <summary>
        /// The same in words.
        /// </summary>
        private readonly Label _modeName;

        /// <summary>
        /// Icon for the boots.
        /// </summary>
        private readonly VisualElement _bootsIcon;

        /// <summary>
        /// The same in words.
        /// </summary>
        private readonly Label _bootsName;

        /// <summary>
        /// Crates secured and their value.
        /// </summary>
        private readonly Label _cargo;

        /// <summary>
        /// Health last frame.
        /// </summary>
        private float _lastShare = 1f;

        /// <summary>
        /// How strong the flash is now, from 0 to 1.
        /// </summary>
        private float _flash;

        /// <summary>
        /// Finds the parts and fills the health bar with its segments.
        /// </summary>
        public HudStatus(VisualElement root)
        {
            _flashElement = root.Q("flash");
            _health = root.Q("health");
            _healthText = root.Q<Label>("health-text");
            VisualElement bar = root.Q("health-bar");
            for (int i = 0; i < SegmentCount; i++)
            {
                _segments[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                _segments[i].AddToClassList("health__segment");
                bar.Add(_segments[i]);
            }
            _slots = new[] { root.Q("slot-hands"), root.Q("slot-rifle"), root.Q("slot-wrench"), root.Q("slot-hackkit") };
            _modeIcon = root.Q("mode-icon");
            _modeName = root.Q<Label>("mode-name");
            _bootsIcon = root.Q("boots-icon");
            _bootsName = root.Q<Label>("boots-name");
            _cargo = root.Q<Label>("cargo-text");
        }

        /// <summary>
        /// Shows the player's state now. While carrying, no slot is in use. The slot of a
        /// missing tool is empty.
        /// </summary>
        public void Show(PlayerSim player, float delta)
        {
            ShowHealth(player.HealthShare, delta);
            for (int i = 0; i < _slots.Length; i++)
            {
                _slots[i].EnableInClassList("slot--selected", !player.IsCarrying && (int)player.Slot == i);
                _slots[i].EnableInClassList("slot--empty", !player.HasSlot((HotbarSlot)i));
            }
            ShowMovement(player);
            Crate.GetSecured(out int count, out int value);
            _cargo.text = $"{count} {(count == 1 ? "CRATE" : "CRATES")}  {value} CR";
        }

        /// <summary>
        /// Sets the bar and flashes on a hit.
        /// </summary>
        private void ShowHealth(float share, float delta)
        {
            _flash = share < _lastShare - HitShare ? 1f : Mathf.MoveTowards(_flash, 0f, delta / FlashSeconds);
            _lastShare = share;
            _flashElement.style.opacity = _flash * FlashOpacity;
            int lit = Mathf.CeilToInt(share * SegmentCount);
            for (int i = 0; i < SegmentCount; i++)
                _segments[i].EnableInClassList("health__segment--on", i < lit);
            _healthText.text = $"{Mathf.CeilToInt(share * 100f)}%";
            _health.EnableInClassList("health--low", share < LowShare);
        }

        /// <summary>
        /// Shows how the player moves, and the boots.
        /// </summary>
        private void ShowMovement(PlayerSim player)
        {
            bool holding = player.Mode == MoveMode.Boots;
            bool floating = player.Mode == MoveMode.Float;
            _modeIcon.EnableInClassList("icon--gravity", !holding && !floating);
            _modeIcon.EnableInClassList("icon--attached", holding);
            _modeIcon.EnableInClassList("icon--floating", floating);
            _modeName.text = holding ? "BOOTS ATTACHED" : floating ? "FLOATING" : "GRAVITY";
            _bootsIcon.EnableInClassList("icon--boots-on", player.BootsOn);
            _bootsIcon.EnableInClassList("icon--boots-off", !player.BootsOn);
            _bootsName.text = player.BootsOn ? "BOOTS ON" : "BOOTS OFF";
        }
    }
}
