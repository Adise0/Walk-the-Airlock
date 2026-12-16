using System.Collections.Generic;

namespace WTA.Core
{
    /// <summary>
    /// Knows whether a menu is open on this peer. Menus open and close it; while any is open, the
    /// player's input reader frees the cursor and sends no input. It sits in Core so the player
    /// code doesn't need to know any screens.
    /// New in the slice.
    /// </summary>
    public static class MenuGate
    {
        /// <summary>
        /// The menus that are open now.
        /// </summary>
        private static readonly HashSet<object> _open = new();

        /// <summary>
        /// True while any menu is open.
        /// </summary>
        public static bool IsOpen => _open.Count > 0;

        /// <summary>
        /// True while a screen is open that Esc closes, so the pause menu leaves that press alone.
        /// </summary>
        public static bool IsEscapeTaken { get; set; }

        /// <summary>
        /// Marks a menu as open or closed. Saying the same twice does nothing.
        /// </summary>
        public static void Set(object menu, bool open)
        {
            if (open)
                _open.Add(menu);
            else
                _open.Remove(menu);
        }
    }
}
