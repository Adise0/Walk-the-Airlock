namespace WTA.Session
{
    /// <summary>
    /// Where this client is on its way into a raid. Kept by <see cref="ClientSession"/>; each menu
    /// shows itself in its own phases.
    /// New in the slice.
    /// </summary>
    public enum SessionPhase
    {
        /// <summary>
        /// Not connected: the main menu.
        /// </summary>
        Offline,

        /// <summary>
        /// Trying to reach the server, or waiting to be let in.
        /// </summary>
        Connecting,

        /// <summary>
        /// Let in; the raid is loading.
        /// </summary>
        Loading,

        /// <summary>
        /// The player is aboard.
        /// </summary>
        Playing,
    }
}
