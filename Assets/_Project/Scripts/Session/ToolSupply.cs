using System;
using System.Collections.Generic;
using FishNet.Object;
using UnityEngine;
using WTA.Interaction;
using WTA.Loot;
using WTA.Player;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// Hands out tools at the crew ship's <see cref="ToolLocker"/>s: the server makes a new
    /// <see cref="Tool"/> each time, straight into the player's hand. There is no limit on how often,
    /// only on how many lie around; past that the oldest one disappears.
    /// Only the server can make one, so the player has it once the server's answer arrives.
    /// Sits next to <see cref="RaidState"/>, which clears the tools for a new raid.
    /// New in the slice.
    /// </summary>
    [RequireComponent(typeof(RaidState))]
    public class ToolSupply : NetworkBehaviour
    {
        /// <summary>
        /// First id given to lockers: above the ids of the doors' switches and panels.
        /// </summary>
        private const int FirstLockerId = 200000;

        /// <summary>
        /// Most tools of one kind that lie around at once.
        /// </summary>
        private const int MaxLoose = 8;

        /// <summary>
        /// The ship with the lockers.
        /// </summary>
        [SerializeField]
        private ShipRoot _ship;

        /// <summary>
        /// One prefab per kind of tool.
        /// </summary>
        [SerializeField]
        private Tool[] _prefabs = Array.Empty<Tool>();

        /// <summary>
        /// The lockers, in the same order on every peer.
        /// </summary>
        private ToolLocker[] _lockers;

        /// <summary>
        /// Finds the lockers.
        /// </summary>
        private void Awake()
        {
            _lockers = _ship.GetComponentsInChildren<ToolLocker>(true);
            for (int i = 0; i < _lockers.Length; i++)
                _lockers[i].Bind(this, _ship, FirstLockerId + i);
        }

        /// <summary>
        /// Makes the lockers usable, on every peer.
        /// </summary>
        public override void OnStartNetwork()
        {
            foreach (ToolLocker locker in _lockers)
                InteractableRegistry.Register(locker);
        }

        /// <summary>
        /// Makes them unusable again.
        /// </summary>
        public override void OnStopNetwork()
        {
            foreach (ToolLocker locker in _lockers)
                InteractableRegistry.Unregister(locker);
        }

        /// <summary>
        /// Server: makes a new tool for a player.
        /// </summary>
        public void GiveServer(IInteractor user, ToolKind kind)
        {
            Tool prefab = Array.Find(_prefabs, candidate => candidate.Kind == kind);
            if (prefab == null || user is not PlayerSim player)
                return;
            RemoveOldest(kind);
            Tool tool = Instantiate(prefab);
            tool.SetStart(player.InteractorId);
            ServerManager.Spawn(tool.NetworkObject, null, gameObject.scene);
            player.GiveToolServer(tool);
        }

        /// <summary>
        /// Server: removes every tool, for a new raid.
        /// </summary>
        public void ClearServer()
        {
            foreach (Tool tool in new List<Tool>(Tool.All))
                tool.Despawn();
        }

        /// <summary>
        /// Server: if too many tools of a kind lie around, removes the one that was made first.
        /// </summary>
        private static void RemoveOldest(ToolKind kind)
        {
            Tool oldest = null;
            int count = 0;
            foreach (Tool tool in Tool.All)
            {
                if (tool.Kind != kind || tool.IsCarried)
                    continue;
                count++;
                if (oldest == null)
                    oldest = tool;
            }
            if (count >= MaxLoose)
                oldest.Despawn();
        }
    }
}
