using System;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;
using WTA.Loot;
using WTA.Player;

namespace WTA.Session
{
    /// <summary>
    /// Short messages to the whole crew about what just happened: who joined, left, died, started
    /// the raid or hacked a door, and lost crates. The server writes them, because only it knows
    /// the names; clients show them (<see cref="Received"/>).
    /// Next to <see cref="RaidState"/> in the raid scene, sharing its NetworkObject.
    /// New in the slice.
    /// </summary>
    public class RaidFeed : NetworkBehaviour
    {
        /// <summary>
        /// Client: raised with each message.
        /// </summary>
        public event Action<string> Received;

        /// <summary>
        /// Starts listening to everything worth telling.
        /// </summary>
        public override void OnStartServer()
        {
            ServerManager.OnAuthenticationResult += ServerManager_OnAuthenticationResult;
            ServerManager.OnRemoteConnectionState += ServerManager_OnRemoteConnectionState;
            PlayerSim.LeftPlayServer += PlayerSim_LeftPlayServer;
            Crate.LostServer += Crate_LostServer;
            ShipDoors.HackedServer += ShipDoors_HackedServer;
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        public override void OnStopServer()
        {
            ServerManager.OnAuthenticationResult -= ServerManager_OnAuthenticationResult;
            ServerManager.OnRemoteConnectionState -= ServerManager_OnRemoteConnectionState;
            PlayerSim.LeftPlayServer -= PlayerSim_LeftPlayServer;
            Crate.LostServer -= Crate_LostServer;
            ShipDoors.HackedServer -= ShipDoors_HackedServer;
        }

        /// <summary>
        /// Sends a message to the crew.
        /// </summary>
        [Server]
        public void Announce(string message)
        {
            ShowMessage(message);
        }

        /// <summary>
        /// Passes a message to whoever shows it.
        /// </summary>
        [ObserversRpc]
        private void ShowMessage(string message)
        {
            Received?.Invoke(message);
        }

        /// <summary>
        /// Someone was let in. They don't see it themselves: they are still loading.
        /// </summary>
        private void ServerManager_OnAuthenticationResult(NetworkConnection connection, bool accepted)
        {
            if (accepted)
                Announce($"{CrewAuthenticator.NameOf(connection)} joined the crew");
        }

        /// <summary>
        /// Someone who had been let in is gone.
        /// </summary>
        private void ServerManager_OnRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Stopped && connection.IsAuthenticated)
                Announce($"{CrewAuthenticator.NameOf(connection)} left the crew");
        }

        /// <summary>
        /// Someone died or drifted off.
        /// </summary>
        private void PlayerSim_LeftPlayServer(PlayerSim player)
        {
            string who = CrewAuthenticator.NameOf(player.Owner);
            Announce(player.IsDead ? $"{who} died" : $"{who} drifted into the void");
        }

        /// <summary>
        /// A crate is gone.
        /// </summary>
        private void Crate_LostServer()
        {
            Announce("A crate was lost in space");
        }

        /// <summary>
        /// There is a way into the hauler.
        /// </summary>
        private void ShipDoors_HackedServer(int userId, HackPanel panel)
        {
            Announce($"{CrewAuthenticator.NameOf(userId)} hacked the {panel.DoorName}");
        }
    }
}
