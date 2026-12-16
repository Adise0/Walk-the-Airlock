using System;
using FishNet.Authenticating;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Transporting;
using UnityEngine;
using WTA.Player;

namespace WTA.Session
{
    /// <summary>
    /// Decides who may join. As soon as a client is connected it sends its name; the server lets
    /// it in if there is room, or says why not and disconnects it. Nothing of the raid is sent to
    /// a client before that.
    /// A name that is already taken gets a number behind it, so names stay unique.
    /// Sits on the NetworkManager object, where FishNet's ServerManager finds it.
    /// New in the slice: the PoC let everyone in.
    /// </summary>
    public class CrewAuthenticator : Authenticator
    {
        /// <summary>
        /// Crew size.
        /// </summary>
        [SerializeField]
        private SessionConfig _config;

        /// <inheritdoc/>
        public override event Action<NetworkConnection, bool> OnAuthenticationResult;

        /// <summary>
        /// Client: why the last attempt to join was turned down, or null.
        /// </summary>
        public string Refusal { get; private set; }

        /// <summary>
        /// Server: the name a client joined with.
        /// </summary>
        public static string NameOf(NetworkConnection connection)
        {
            return connection?.CustomData as string ?? "Someone";
        }

        /// <summary>
        /// Server: the name of a player by the id of their object.
        /// </summary>
        public static string NameOf(int playerId)
        {
            foreach (PlayerSim player in PlayerSim.All)
            {
                if (player.ObjectId == playerId)
                    return NameOf(player.Owner);
            }
            return "Someone";
        }

        /// <summary>
        /// Starts listening, on every peer.
        /// </summary>
        public override void InitializeOnce(NetworkManager networkManager)
        {
            base.InitializeOnce(networkManager);
            networkManager.ClientManager.OnClientConnectionState += ClientManager_OnClientConnectionState;
            networkManager.ClientManager.RegisterBroadcast<JoinRefusal>(Client_OnJoinRefusal);
            networkManager.ServerManager.RegisterBroadcast<JoinRequest>(Server_OnJoinRequest, false);
        }

        /// <summary>
        /// Stops listening.
        /// </summary>
        private void OnDestroy()
        {
            if (NetworkManager == null)
                return;
            NetworkManager.ClientManager.OnClientConnectionState -= ClientManager_OnClientConnectionState;
            NetworkManager.ClientManager.UnregisterBroadcast<JoinRefusal>(Client_OnJoinRefusal);
            NetworkManager.ServerManager.UnregisterBroadcast<JoinRequest>(Server_OnJoinRequest);
        }

        /// <summary>
        /// Client: asks to join once connected.
        /// </summary>
        private void ClientManager_OnClientConnectionState(ClientConnectionStateArgs args)
        {
            if (args.ConnectionState == LocalConnectionState.Starting)
                Refusal = null;
            else if (args.ConnectionState == LocalConnectionState.Started)
                NetworkManager.ClientManager.Broadcast(new JoinRequest { Name = PlayerIdentity.Name });
        }

        /// <summary>
        /// Client: remembers why it was turned down.
        /// </summary>
        private void Client_OnJoinRefusal(JoinRefusal refusal, Channel channel)
        {
            Refusal = refusal.Reason;
        }

        /// <summary>
        /// Server: lets a client in or turns it down. One that is already in can't ask again.
        /// </summary>
        private void Server_OnJoinRequest(NetworkConnection connection, JoinRequest request, Channel channel)
        {
            if (connection.IsAuthenticated)
                return;
            if (CountCrew() >= _config.MaxPlayers)
            {
                NetworkManager.ServerManager.Broadcast(connection, new JoinRefusal { Reason = "The crew is full" }, false);
                OnAuthenticationResult?.Invoke(connection, false);
                return;
            }
            connection.CustomData = MakeUnique(PlayerIdentity.Clean(request.Name));
            OnAuthenticationResult?.Invoke(connection, true);
        }

        /// <summary>
        /// Server: how many clients have been let in.
        /// </summary>
        private int CountCrew()
        {
            int count = 0;
            foreach (NetworkConnection connection in NetworkManager.ServerManager.Clients.Values)
            {
                if (connection.IsAuthenticated)
                    count++;
            }
            return count;
        }

        /// <summary>
        /// Server: the name, or the name with the first free number behind it. An empty one becomes
        /// "Pirate".
        /// </summary>
        private string MakeUnique(string name)
        {
            if (name.Length == 0)
                name = "Pirate";
            string unique = name;
            for (int number = 2; IsTaken(unique); number++)
                unique = $"{name} {number}";
            return unique;
        }

        /// <summary>
        /// Server: true if someone in the crew has this name, in capitals or not.
        /// </summary>
        private bool IsTaken(string name)
        {
            foreach (NetworkConnection connection in NetworkManager.ServerManager.Clients.Values)
            {
                if (connection.IsAuthenticated && string.Equals(NameOf(connection), name, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
