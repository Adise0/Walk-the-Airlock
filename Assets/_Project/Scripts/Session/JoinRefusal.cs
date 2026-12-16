using FishNet.Broadcast;

namespace WTA.Session
{
    /// <summary>
    /// The server's answer to a <see cref="JoinRequest"/> it turns down, sent just before it
    /// disconnects the client. An accepted client gets no message; it is simply let in.
    /// New in the slice.
    /// </summary>
    public struct JoinRefusal : IBroadcast
    {
        /// <summary>
        /// Why, in words for the player.
        /// </summary>
        public string Reason;
    }
}
