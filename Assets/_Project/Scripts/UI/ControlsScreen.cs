using UnityEngine.UIElements;

namespace WTA.UI
{
    /// <summary>
    /// A read-only list of the keys, on top of the main menu or the pause menu. The list itself is
    /// in Controls.uxml.
    /// ASSUMPTION: typed by hand, since keys can't be changed in the slice; update it together with
    /// the WTA_Input asset.
    /// New in the slice.
    /// </summary>
    public class ControlsScreen : MenuScreen
    {
        /// <inheritdoc/>
        protected override void Build()
        {
            Screen.Q<Button>("back").clicked += Close;
        }

        /// <summary>
        /// Shows the list.
        /// </summary>
        public void Open()
        {
            SetShown(true);
        }

        /// <summary>
        /// Goes back to the menu below.
        /// </summary>
        public void Close()
        {
            SetShown(false);
        }
    }
}
