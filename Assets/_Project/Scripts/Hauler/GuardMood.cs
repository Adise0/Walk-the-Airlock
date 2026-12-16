namespace WTA.Hauler
{
    /// <summary>
    /// What a guard is up to, as far as players can see. Sent by the server.
    /// </summary>
    public enum GuardMood : byte
    {
        /// <summary>
        /// At its post, or on the way back to it.
        /// </summary>
        Calm,

        /// <summary>
        /// After someone.
        /// </summary>
        Hunting,

        /// <summary>
        /// Dead, for good.
        /// </summary>
        Dead,
    }
}
