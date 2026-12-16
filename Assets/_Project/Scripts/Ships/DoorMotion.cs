namespace WTA.Ships
{
    /// <summary>
    /// The last order a door got: open or close, from when, and how far open it was then. Together
    /// with the tick this gives where the door is, on every peer, so nothing else is sent.
    /// Decided by the Session layer's ShipDoors on the server and synced by it; followed by
    /// <see cref="ShipDoor"/>. The default value is a closed door.
    /// New in the slice.
    /// </summary>
    public struct DoorMotion
    {
        /// <summary>
        /// Server tick at which it starts moving.
        /// </summary>
        public long StartTick;

        /// <summary>
        /// How far open it was at that tick, from 0 to 1.
        /// </summary>
        public float From;

        /// <summary>
        /// True if it opens, false if it closes.
        /// </summary>
        public bool Opens;
    }
}
