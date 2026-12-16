using UnityEngine.UIElements;

namespace WTA.UI
{
    /// <summary>
    /// A screen opened from the main menu or the pause menu, on top of it, with a Back button.
    /// The pause menu also closes it on Esc.
    /// Base of <see cref="ControlsScreen"/> and <see cref="SettingsScreen"/>.
    /// New in the slice.
    /// </summary>
    public abstract class MenuOverlay : MenuScreen
    {
        /// <inheritdoc/>
        protected override void Build()
        {
            Screen.Q<Button>("back").clicked += Close;
        }

        /// <summary>
        /// Shows the screen.
        /// </summary>
        public virtual void Open()
        {
            SetShown(true);
        }

        /// <summary>
        /// Goes back to the menu below.
        /// </summary>
        public virtual void Close()
        {
            SetShown(false);
        }
    }
}
