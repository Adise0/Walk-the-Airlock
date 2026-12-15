using UnityEngine;

namespace WTA.Player
{
    /// <summary>
    /// TEMPORARY until there is a character model with animations: tips the visible body over
    /// when the player dies and stands it up again at the respawn. Only drawing; the physics body
    /// stays upright. In gravity it also sinks, so it lies on the floor.
    /// Sits on the player prefab, on every peer. The owner doesn't see their own body.
    /// New in the slice.
    /// </summary>
    public class PlayerDeathPose : MonoBehaviour
    {
        /// <summary>
        /// Seconds the fall takes.
        /// </summary>
        private const float FallSeconds = 0.4f;

        /// <summary>
        /// The player.
        /// </summary>
        [SerializeField]
        private PlayerSim _sim;

        /// <summary>
        /// For the size of the body.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

        /// <summary>
        /// The visible parts of the body, directly under the player.
        /// </summary>
        [SerializeField]
        private Transform[] _parts;

        /// <summary>
        /// Each part's pose when standing.
        /// </summary>
        private Pose[] _standing;

        /// <summary>
        /// How far over the body is, from 0 (standing) to 1 (lying).
        /// </summary>
        private float _fallen;

        /// <summary>
        /// Remembers how the parts stand.
        /// </summary>
        private void Awake()
        {
            _standing = new Pose[_parts.Length];
            for (int i = 0; i < _parts.Length; i++)
                _standing[i] = new Pose(_parts[i].localPosition, _parts[i].localRotation);
        }

        /// <summary>
        /// Turns the parts over together, around the middle of the body.
        /// </summary>
        private void Update()
        {
            _fallen = _sim.IsDead ? Mathf.MoveTowards(_fallen, 1f, Time.deltaTime / FallSeconds) : 0f;
            Quaternion tilt = Quaternion.Euler(-90f * _fallen, 0f, 0f);
            float sink = _sim.Mode == MoveMode.Walk ? _tuning.CapsuleHeight * 0.5f - _tuning.CapsuleRadius : 0f;
            for (int i = 0; i < _parts.Length; i++)
            {
                Vector3 position = tilt * _standing[i].position + Vector3.down * (sink * _fallen);
                _parts[i].SetLocalPositionAndRotation(position, tilt * _standing[i].rotation);
            }
        }
    }
}
