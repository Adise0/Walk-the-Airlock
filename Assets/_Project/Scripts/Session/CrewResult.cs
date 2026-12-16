namespace WTA.Session
{
    /// <summary>
    /// One player's part in a <see cref="RaidResult"/>.
    /// New in the slice.
    /// </summary>
    public struct CrewResult
    {
        /// <summary>
        /// The player's name.
        /// </summary>
        public string Name;

        /// <summary>
        /// Crates they secured that were still secured at the end.
        /// </summary>
        public int Crates;

        /// <summary>
        /// Guards they killed.
        /// </summary>
        public int Kills;

        /// <summary>
        /// Times they were killed.
        /// </summary>
        public int Deaths;

        /// <summary>
        /// Times they got lost in space.
        /// </summary>
        public int TimesLost;
    }
}
