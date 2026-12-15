using UnityEngine;
using WTA.Bodies;
using WTA.Core;
using WTA.Interaction;

namespace WTA.Player
{
    /// <summary>
    /// Keeps track of what the owner is aiming at. Each time the body is drawn, it asks
    /// <see cref="InteractionQuery"/> from the eyes along the view. PlayerSim sends the target's id
    /// with the next input, and the prompt shows it.
    /// Sits on the player prefab, enabled for the owner only.
    /// </summary>
    public class PlayerTargeting : MonoBehaviour
    {
        /// <summary>
        /// Eye height.
        /// </summary>
        [SerializeField]
        private PlayerTuning _tuning;

        /// <summary>
        /// The drawn body, for the eyes.
        /// </summary>
        [SerializeField]
        private FrameBodyView _view;

        /// <summary>
        /// The owner's view direction.
        /// </summary>
        [SerializeField]
        private PlayerLook _look;

        /// <summary>
        /// The player's simulation, for whether the hands are full.
        /// </summary>
        [SerializeField]
        private PlayerSim _sim;

        /// <summary>
        /// What the player aims at, or null.
        /// </summary>
        public IInteractable Target { get; private set; }

        /// <summary>
        /// The target's id, or <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        public int TargetId => Target == null ? InteractionQuery.NoTarget : Target.InteractableId;

        /// <summary>
        /// Starts following the drawn body.
        /// </summary>
        private void OnEnable()
        {
            _view.Drawn += View_Drawn;
        }

        /// <summary>
        /// Stops following and forgets the target.
        /// </summary>
        private void OnDisable()
        {
            _view.Drawn -= View_Drawn;
            Target = null;
        }

        /// <summary>
        /// Looks for a target from the just-drawn eyes.
        /// </summary>
        private void View_Drawn()
        {
            Transform body = _view.transform;
            Vector3 eye = body.position + body.up * _tuning.EyeHeight;
            Target = InteractionQuery.FindTarget(eye, _look.WorldLook * Vector3.forward, _view.DrawnFrame, _sim.IsCarrying, SimClock.RenderTick);
        }
    }
}
