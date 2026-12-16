using System;

namespace WTA.Interaction
{
    /// <summary>
    /// The kinds of tools. Lives here, not with the player's hotbar, so an interactable can ask for
    /// a tool (see <see cref="InteractContext"/>) without knowing about players. The values can be
    /// combined, to say which ones someone has.
    /// New in the slice.
    /// </summary>
    [Flags]
    public enum ToolKind : byte
    {
        /// <summary>
        /// No tool.
        /// </summary>
        None = 0,

        /// <summary>
        /// The wrench, for taking the covers off hack panels.
        /// </summary>
        Wrench = 1,

        /// <summary>
        /// The hack kit, for hacking them once the cover is off.
        /// </summary>
        HackKit = 2,
    }
}
