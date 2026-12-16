using FishNet.Object.Prediction;
using UnityEngine;
using WTA.Combat;

namespace WTA.Player
{
    /// <summary>
    /// One tick of a player's input, sent from the owner to the server and replayed on
    /// corrections. Movement, look, magboots, interaction, carrying and the hotbar.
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
        /// Space was pressed since the last tick: jump on foot, push off on magboots.
        /// </summary>
        public bool JumpPressed;

        /// <summary>
        /// Space is held: thrust up while floating.
        /// </summary>
        public bool Up;

        /// <summary>
        /// Left Ctrl is held: thrust down while floating.
        /// </summary>
        public bool Down;

        /// <summary>
        /// Shift is held: sprint on foot or on magboots. Does nothing while floating.
        /// </summary>
        public bool Sprint;

        /// <summary>
        /// B was pressed since the last tick: magboots on or off.
        /// </summary>
        public bool BootsToggle;

        /// <summary>
        /// F was pressed since the last tick.
        /// </summary>
        public bool InteractPressed;

        /// <summary>
        /// F is held.
        /// </summary>
        public bool InteractHeld;

        /// <summary>
        /// Id of the interactable the owner aims at, or -1.
        /// </summary>
        public int InteractTarget;

        /// <summary>
        /// G was pressed since the last tick: let go of the crate, or of the tool in hand.
        /// </summary>
        public bool DropPressed;

        /// <summary>
        /// The right mouse button is held: ready the crate or tool in hand for a throw.
        /// </summary>
        public bool ThrowHeld;

        /// <summary>
        /// The right mouse button was released since the last tick: throw what is in hand if it was
        /// held long enough.
        /// </summary>
        public bool ThrowReleased;

        /// <summary>
        /// The left mouse button is held, or was pressed since the last tick: fire the rifle.
        /// </summary>
        public bool Fire;

        /// <summary>
        /// When firing: the server tick the owner saw guards at, so the server can check the shot
        /// against the same moment. Otherwise 0.
        /// </summary>
        public double SeenTick;

        /// <summary>
        /// Number of the hotbar key pressed since the last tick, from 1, or 0 for none.
        /// </summary>
        public byte SlotKey;

        /// <summary>
        /// Mouse wheel steps since the last tick: 1 for the next slot, -1 for the previous.
        /// </summary>
        public sbyte SlotStep;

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
    /// and other clients can draw it. Body values are in the frame's space.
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
        /// Magboots are switched on.
        /// </summary>
        public bool BootsOn;

        /// <summary>
        /// What the magboots hold on to.
        /// </summary>
        public BootsGrip Grip;

        /// <summary>
        /// Health left, and the wait until it refills.
        /// </summary>
        public Health Health;

        /// <summary>
        /// Tick at which a dead or lost player respawns; 0 while in play.
        /// </summary>
        public long RespawnAtTick;

        /// <summary>
        /// Crew-ship spawn point leased for the pending respawn, or -1. Chosen when the player
        /// dies or is lost, so the server's choice reaches the owner well before the respawn.
        /// </summary>
        public int RespawnIndex;

        /// <summary>
        /// Id of the interactable F is being held on, or -1.
        /// </summary>
        public int HoldTarget;

        /// <summary>
        /// Ticks F has been held on it.
        /// </summary>
        public int HoldTicks;

        /// <summary>
        /// Id of what the player carries, or -1.
        /// </summary>
        public int HeldId;

        /// <summary>
        /// The tools the player has.
        /// </summary>
        public ToolBelt Tools;

        /// <summary>
        /// Ticks the throw of the crate or tool in hand has been readied.
        /// </summary>
        public int ChargeTicks;

        /// <summary>
        /// The hotbar slot in use.
        /// </summary>
        public HotbarSlot Slot;

        /// <summary>
        /// Ticks until the rifle can fire again.
        /// </summary>
        public int RifleCooldown;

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
    /// What the player can have in hand, in hotbar order. Everyone has the rifle; a tool's slot is
    /// empty until they get one (<see cref="ToolBelt"/>).
    /// </summary>
    public enum HotbarSlot : byte
    {
        /// <summary>
        /// Nothing.
        /// </summary>
        Hands,

        /// <summary>
        /// The rifle.
        /// </summary>
        Rifle,

        /// <summary>
        /// The wrench.
        /// </summary>
        Wrench,

        /// <summary>
        /// The hack kit.
        /// </summary>
        HackKit,

        /// <summary>
        /// Number of slots.
        /// </summary>
        Count,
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
        /// Magboots holding onto a hull surface: walking with down into the surface.
        /// </summary>
        Boots,

        /// <summary>
        /// No gravity and no boots hold: floating on thrusters.
        /// </summary>
        Float,
    }
}
