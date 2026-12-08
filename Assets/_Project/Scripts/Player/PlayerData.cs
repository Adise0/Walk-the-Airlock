using FishNet.Object.Prediction;
using UnityEngine;

namespace WTA.Player
{
    /// <summary>
    /// One tick of a player's input, sent from the owner to the server and replayed on
    /// corrections. Only the fields M3 uses; boots, float, interaction and carrying add theirs in
    /// later milestones.
    /// Built by PlayerSim from PlayerInputReader and PlayerLook; consumed by PlayerSim's replicate.
    /// Replaces the PoC's ShipPlayerInput.
    /// </summary>
    public struct PlayerInput : IReplicateData
    {
        /// <summary>
        /// WASD, each axis from -1 to 1.
        /// </summary>
        public Vector2 Move;

        /// <summary>
        /// The view rotation, relative to <see cref="LookFrame"/>, so a turning ship doesn't drag
        /// the aim.
        /// </summary>
        public Quaternion Look;

        /// <summary>
        /// The frame <see cref="Look"/> is relative to.
        /// </summary>
        public int LookFrame;

        /// <summary>
        /// Space was pressed since the last tick.
        /// </summary>
        public bool JumpPressed;

        /// <summary>
        /// Shift is held: sprint on foot.
        /// </summary>
        public bool Sprint;

        /// <summary>
        /// FishNet's tick for this input.
        /// </summary>
        private uint _tick;

        /// <inheritdoc/>
        public void Dispose() { }

        /// <inheritdoc/>
        public uint GetTick() => _tick;

        /// <inheritdoc/>
        public void SetTick(uint value) => _tick = value;
    }

    /// <summary>
    /// A player's state after a tick, sent by the server so the owner can correct its prediction
    /// and other clients can draw it. Everything is in the frame's space. Only the fields M3 uses;
    /// boots, carrying, interaction and respawn add theirs later.
    /// Created by PlayerSim.CreateReconcile; applied by its reconcile.
    /// Replaces the PoC's ShipPlayerState.
    /// </summary>
    public struct PlayerState : IReconcileData
    {
        /// <summary>
        /// The frame the body is in: -1 for the world, else a ship id.
        /// </summary>
        public int Frame;

        /// <summary>
        /// Body position in the frame.
        /// </summary>
        public Vector3 Position;

        /// <summary>
        /// Body rotation in the frame.
        /// </summary>
        public Quaternion Rotation;

        /// <summary>
        /// Body velocity in the frame.
        /// </summary>
        public Vector3 Velocity;

        /// <summary>
        /// FishNet's tick for this state.
        /// </summary>
        private uint _tick;

        /// <inheritdoc/>
        public void Dispose() { }

        /// <inheritdoc/>
        public uint GetTick() => _tick;

        /// <inheritdoc/>
        public void SetTick(uint value) => _tick = value;
    }

    /// <summary>
    /// How the player moved this tick. Worked out every tick from the situation, never stored.
    /// </summary>
    public enum MoveMode : byte
    {
        /// <summary>
        /// In a ship's gravity: walking with down set by the zone.
        /// </summary>
        Walk,

        /// <summary>
        /// No gravity and no boots hold: floating. Until M4 this only drifts.
        /// </summary>
        Float,
    }
}
