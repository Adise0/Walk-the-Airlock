using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WTA.Core;
using WTA.Interaction;
using WTA.Player;

namespace WTA.UI
{
    /// <summary>
    /// The small dots on consoles near the player, showing where to aim for the prompt. One shows
    /// while its <see cref="INoticeable"/> is near enough and in front of the camera, through walls
    /// too, and goes once the player aims at it, since the crosshair then shows the same.
    /// Part of the <see cref="Hud"/>; plain C#.
    /// New in the slice.
    /// </summary>
    public sealed class HudDots
    {
        /// <summary>
        /// Holds the dots and fills the screen.
        /// </summary>
        private readonly VisualElement _area;

        /// <summary>
        /// The dots made so far. Those not needed are hidden.
        /// </summary>
        private readonly List<VisualElement> _dots = new();

        /// <summary>
        /// The camera the player looks through.
        /// </summary>
        private Camera _camera;

        /// <summary>
        /// Finds the area.
        /// </summary>
        public HudDots(VisualElement root)
        {
            _area = root.Q("dots");
        }

        /// <summary>
        /// Places the dots for this frame. <paramref name="target"/> is what the player aims at, or
        /// null.
        /// </summary>
        public void Show(PlayerSim player, IInteractable target)
        {
            if (_camera == null)
                _camera = Camera.main;
            if (_camera == null)
                return;
            int used = 0;
            foreach (IInteractable interactable in InteractableRegistry.All)
            {
                if (interactable is INoticeable noticeable && interactable != target && TryGetPlace(player, noticeable, out Vector2 place))
                    Place(used++, place);
            }
            for (int i = used; i < _dots.Count; i++)
                Hud.SetVisible(_dots[i], false);
        }

        /// <summary>
        /// Where on the screen it is, as shares of the area from the top left. False if it shouldn't
        /// show.
        /// </summary>
        private bool TryGetPlace(PlayerSim player, INoticeable noticeable, out Vector2 place)
        {
            place = Vector2.zero;
            if (player.Body.Frame != noticeable.Frame)
                return false;
            Vector3 point = InteractionQuery.WorldPoint(noticeable, SimClock.RenderTick);
            if (Vector3.Distance(_camera.transform.position, point) > noticeable.NoticeRange)
                return false;
            Vector3 view = _camera.WorldToViewportPoint(point);
            place = new Vector2(view.x, 1f - view.y);
            return view.z > 0f;
        }

        /// <summary>
        /// Shows a dot at a place, making it first if needed.
        /// </summary>
        private void Place(int index, Vector2 place)
        {
            if (index == _dots.Count)
            {
                VisualElement dot = new() { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("dot");
                _area.Add(dot);
                _dots.Add(dot);
            }
            _dots[index].style.left = Length.Percent(place.x * 100f);
            _dots[index].style.top = Length.Percent(place.y * 100f);
            Hud.SetVisible(_dots[index], true);
        }
    }
}
