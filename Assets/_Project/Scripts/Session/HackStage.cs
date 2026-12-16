namespace WTA.Session
{
    /// <summary>
    /// How far a <see cref="HackPanel"/> is. The server moves it on, one stage at a time;
    /// <see cref="ShipDoors"/> syncs it.
    /// New in the slice.
    /// </summary>
    public enum HackStage : byte
    {
        /// <summary>
        /// The cover is on. Taking it off needs the wrench.
        /// </summary>
        Covered,

        /// <summary>
        /// The cover is off. Hacking it needs the hack kit.
        /// </summary>
        Uncovered,

        /// <summary>
        /// Hacked: its door can be opened from outside.
        /// </summary>
        Hacked,
    }
}
