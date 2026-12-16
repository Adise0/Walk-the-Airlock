using UnityEngine;

namespace WTA.Core
{
    /// <summary>
    /// Where a ship is at a server-aligned tick. The only question anyone outside a pose class may
    /// ask about a ship's motion: players, crates, guards, zones and the physics proxy all go
    /// through this (and ShipKinematics, which is built on it), so a scripted path can later be
    /// swapped for a player-flown or NPC-driven pose without touching them.
    /// Implemented by the scripted paths of ShipPairPath; read through ShipRoot.
    /// Replaces the PoC's ShipFrame.GetPose, which only worked for its helm timeline.
    /// </summary>
    public interface IShipPose
    {
        /// <summary>
        /// True once poses can be asked for (for example once the tick is known).
        /// </summary>
        bool IsReady { get; }

        /// <summary>
        /// The ship's world position and rotation at a tick. Fractional ticks give the pose
        /// between ticks: simulation asks for whole ticks, drawing for fractional ones.
        /// </summary>
        void GetPose(double tick, out Vector3 position, out Quaternion rotation);
    }
}
