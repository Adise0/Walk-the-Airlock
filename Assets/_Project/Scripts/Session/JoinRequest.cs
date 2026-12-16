using FishNet.Broadcast;

namespace WTA.Session
{
    /// <summary>
    /// The first thing a client sends: who wants to join. Handled by
    /// <see cref="CrewAuthenticator"/>.
    /// New in the slice.
    /// </summary>
    public struct JoinRequest : IBroadcast
    {
        /// <summary>
        /// The name the player chose.
        /// </summary>
        public string Name;
    }
}
