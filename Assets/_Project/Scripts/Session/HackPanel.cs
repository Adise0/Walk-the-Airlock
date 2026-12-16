using UnityEngine;
using WTA.Core;
using WTA.Interaction;
using WTA.Ships;

namespace WTA.Session
{
    /// <summary>
    /// The panel on the hull next to a door to the outside. Until it is hacked, the door doesn't
    /// open for anyone out there. Two steps, each by holding F with the right tool in hand: take the
    /// cover off with the wrench, then hack it with the hack kit. After that an airlock door opens
    /// by itself for everyone, and a cargo door or hatch opens at once and can be worked from here
    /// like with a switch. It stays hacked until the next raid.
    /// It is the interactable and the moving cover only; the <see cref="HackStage"/> is kept and
    /// synced by the ship's <see cref="ShipDoors"/>, which also gives this its id and puts it in the
    /// registry, since a ship has no network object of its own.
    /// Sits on the panel in the ship prefab.
    /// Replaces the spec's breach panel, and the panel of the grey-box hauler.
    /// </summary>
    public class HackPanel : MonoBehaviour, IInteractable
    {
        /// <summary>
        /// Seconds the cover takes to swing open.
        /// </summary>
        private const float CoverSwingSeconds = 0.5f;

        /// <summary>
        /// The door it is for.
        /// </summary>
        [SerializeField]
        private ShipDoor _door;

        /// <summary>
        /// What it opens, for prompts and messages ("cargo door").
        /// </summary>
        [SerializeField]
        private string _doorName = "airlock";

        /// <summary>
        /// The point players aim at, ship-local. It must be outside the hull's colliders.
        /// </summary>
        [SerializeField]
        private Vector3 _usePoint;

        /// <summary>
        /// Furthest it can be used from, in metres.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _range = 2f;

        /// <summary>
        /// Seconds F must be held to take the cover off.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _coverSeconds = 2f;

        /// <summary>
        /// Seconds F must be held to hack it.
        /// </summary>
        [SerializeField, Min(0f)]
        private float _hackSeconds = 5f;

        /// <summary>
        /// The cover. It turns around its own pivot.
        /// </summary>
        [SerializeField]
        private Transform _cover;

        /// <summary>
        /// The axis the cover turns around, in its own axes.
        /// </summary>
        [SerializeField]
        private Vector3 _coverAxis = Vector3.forward;

        /// <summary>
        /// How far it turns, in degrees.
        /// </summary>
        [SerializeField]
        private float _coverAngle = 110f;

        /// <summary>
        /// The panel with the status light.
        /// </summary>
        [SerializeField]
        private Renderer _light;

        /// <summary>
        /// Which of its materials is the light.
        /// </summary>
        [SerializeField, Min(0)]
        private int _lightSlot;

        /// <summary>
        /// The light's material once hacked. Until then it keeps the one it has.
        /// </summary>
        [SerializeField]
        private Material _hackedMaterial;

        /// <summary>
        /// The doors of the ship it is on.
        /// </summary>
        private ShipDoors _doors;

        /// <summary>
        /// The light's material until hacked.
        /// </summary>
        private Material _lockedMaterial;

        /// <summary>
        /// How the cover is turned when on.
        /// </summary>
        private Quaternion _coverRest;

        /// <summary>
        /// How far the cover is drawn open, from 0 to 1.
        /// </summary>
        private float _coverShare;

        /// <inheritdoc cref="_door"/>
        public ShipDoor Door => _door;

        /// <inheritdoc cref="_doorName"/>
        public string DoorName => _doorName;

        /// <summary>
        /// How far it is, as far as this peer knows.
        /// </summary>
        public HackStage Stage { get; private set; }

        /// <inheritdoc/>
        public int InteractableId { get; private set; } = InteractionQuery.NoTarget;

        /// <inheritdoc/>
        public int Frame => _doors.Ship.ShipId;

        /// <inheritdoc/>
        public Vector3 FramePoint => _usePoint;

        /// <inheritdoc/>
        public float Range => _range;

        /// <inheritdoc/>
        public float HoldSeconds => Stage == HackStage.Covered ? _coverSeconds : Stage == HackStage.Uncovered ? _hackSeconds : 0f;

        /// <inheritdoc/>
        public string Prompt => Stage switch
        {
            HackStage.Covered => "Take the cover off",
            HackStage.Uncovered => $"Hack the {_doorName}",
            _ => $"{(_door.IsOpen && !_door.IsAutomatic ? "Close" : "Open")} the {_doorName}",
        };

        /// <summary>
        /// Notes how the cover and the light are before anything happens.
        /// </summary>
        private void Awake()
        {
            _coverRest = _cover.localRotation;
            _lockedMaterial = _light.sharedMaterials[_lightSlot];
        }

        /// <summary>
        /// Ties it to the ship's doors under an id that is the same on every peer.
        /// </summary>
        public void Bind(ShipDoors doors, int id)
        {
            _doors = doors;
            InteractableId = id;
        }

        /// <summary>
        /// Sets the stage, on every peer, and turns the light.
        /// </summary>
        public void SetStage(HackStage stage)
        {
            Stage = stage;
            Material[] materials = _light.sharedMaterials;
            materials[_lightSlot] = stage == HackStage.Hacked ? _hackedMaterial : _lockedMaterial;
            _light.sharedMaterials = materials;
        }

        /// <summary>
        /// Usable during the raid, with the tool for this stage in hand. Once hacked, an airlock
        /// needs no more using; the others work like a switch.
        /// </summary>
        public bool CanUse(in InteractContext context, out string blockedReason)
        {
            if (_doors.IsLocked(_door))
                blockedReason = "Locked until the raid starts";
            else if (Stage == HackStage.Covered)
                blockedReason = AskFor(ToolKind.Wrench, "wrench", context);
            else if (Stage == HackStage.Uncovered)
                blockedReason = AskFor(ToolKind.HackKit, "hack kit", context);
            else if (_door.IsAutomatic)
                blockedReason = "Hacked, it opens by itself";
            else
                blockedReason = _door.IsOpen && !_door.CanClose(SimClock.SimTick - 1) ? "Something is in the way" : null;
            return blockedReason == null;
        }

        /// <summary>
        /// Moves on to the next stage, or works the door.
        /// </summary>
        public void OnUseServer(IInteractor user)
        {
            _doors.UsePanelServer(this, user.InteractorId);
        }

        /// <summary>
        /// Null if the user has a tool in hand, and else what to do about it.
        /// </summary>
        private static string AskFor(ToolKind kind, string toolName, in InteractContext context)
        {
            if (context.Tool == kind)
                return null;
            if (context.HeldId != InteractionQuery.NoTarget)
                return "Your hands are full";
            return (context.Tools & kind) != 0 ? $"Take out your {toolName}" : $"Needs a {toolName}";
        }

        /// <summary>
        /// Swings the cover open or shut.
        /// </summary>
        private void LateUpdate()
        {
            float share = Mathf.MoveTowards(_coverShare, Stage == HackStage.Covered ? 0f : 1f, Time.deltaTime / CoverSwingSeconds);
            if (share == _coverShare)
                return;
            _coverShare = share;
            _cover.localRotation = _coverRest * Quaternion.AngleAxis(_coverAngle * Mathf.SmoothStep(0f, 1f, share), _coverAxis);
        }

        /// <summary>
        /// Draws the use point and a line to the door, when selected.
        /// </summary>
        private void OnDrawGizmosSelected()
        {
            ShipRoot ship = GetComponentInParent<ShipRoot>();
            if (ship == null)
                return;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(ship.transform.TransformPoint(_usePoint), 0.1f);
            if (_door != null)
                Gizmos.DrawLine(transform.position, _door.transform.position);
        }
    }
}
