namespace WTA.Session
{
    /// <summary>
    /// How a raid ended. The server fills it when someone sells, and sends it to everyone for the
    /// results screen.
    /// New in the slice.
    /// </summary>
    public struct RaidResult
    {
        /// <summary>
        /// Name of who sold.
        /// </summary>
        public string SoldBy;

        /// <summary>
        /// Crates secured on the crew ship.
        /// </summary>
        public int Crates;

        /// <summary>
        /// What they are worth together.
        /// </summary>
        public int Value;

        /// <summary>
        /// Seconds from starting the raid to selling.
        /// </summary>
        public float Seconds;

        /// <summary>
        /// One entry for each player still in the crew.
        /// </summary>
        public CrewResult[] Crew;
    }
}
