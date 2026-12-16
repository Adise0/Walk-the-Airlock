namespace WTA.Core
{
    /// <summary>
    /// The tick from which the game stands still because the raid is over. Players then ignore
    /// input and guards stop. It is a tick rather than a flag so the server and every client stop
    /// at the same point of the simulation, replays included.
    /// Set by the Session layer's RaidState on every peer; read by whatever moves by itself.
    /// New in the slice.
    /// </summary>
    public static class PlayStop
    {
        /// <summary>
        /// The tick while play goes on.
        /// </summary>
        public const long Never = long.MaxValue;

        /// <summary>
        /// First tick without play.
        /// </summary>
        private static long _tick = Never;

        /// <summary>
        /// True if play is stopped at the current tick.
        /// </summary>
        public static bool IsStopped => _tick != Never && SimClock.IsReady && SimClock.SimTick >= _tick;

        /// <summary>
        /// Sets the first tick without play, or <see cref="Never"/>.
        /// </summary>
        public static void Set(long tick)
        {
            _tick = tick;
        }
    }
}
