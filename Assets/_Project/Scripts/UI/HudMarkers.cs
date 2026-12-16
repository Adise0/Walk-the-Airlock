using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WTA.Core;
using WTA.Player;
using WTA.Ships;

namespace WTA.UI
{
    /// <summary>
    /// Helps a player find their way back in open space: a marker on each ship with the distance
    /// to its hull, kept at the edge of the screen with an arrow when the ship is out of view, and
    /// a warning before they are far enough out to be lost. Nothing shows while the player moves
    /// with a ship, aboard or on its hull.
    /// Part of the <see cref="Hud"/>; plain C#.
    /// New in the slice.
    /// </summary>
    public sealed class HudMarkers
    {
        /// <summary>
        /// Least distance of a marker from the edge of the screen, in panel pixels.
        /// </summary>
        private const float EdgeMargin = 110f;

        /// <summary>
        /// Share of the lost distance from which the warning shows.
        /// </summary>
        private const float WarnShare = 0.67f;

        /// <summary>
        /// Share of the lost distance from which it tells the player to turn back.
        /// </summary>
        private const float UrgentShare = 0.87f;

        /// <summary>
        /// Blinks of the urgent warning per second.
        /// </summary>
        private const float BlinksPerSecond = 2f;

        /// <summary>
        /// Share of each blink during which the warning shows.
        /// </summary>
        private const float BlinkShare = 0.6f;

        /// <summary>
        /// One ship's marker.
        /// </summary>
        private sealed class Marker
        {
            /// <summary>
            /// The whole marker.
            /// </summary>
            public readonly VisualElement Root = new() { pickingMode = PickingMode.Ignore };

            /// <summary>
            /// Points off the screen toward the ship.
            /// </summary>
            public readonly VisualElement Arrow = new() { pickingMode = PickingMode.Ignore };

            /// <summary>
            /// Name and distance.
            /// </summary>
            public readonly Label Text = new() { pickingMode = PickingMode.Ignore };

            /// <summary>
            /// Builds a marker inside a parent.
            /// </summary>
            public Marker(VisualElement parent)
            {
                Root.AddToClassList("marker");
                Arrow.AddToClassList("marker__arrow");
                Text.AddToClassList("marker__text");
                Root.Add(Arrow);
                Root.Add(Text);
                parent.Add(Root);
            }
        }

        /// <summary>
        /// Holds the markers and fills the screen.
        /// </summary>
        private readonly VisualElement _area;

        /// <summary>
        /// The warning.
        /// </summary>
        private readonly Label _warning;

        /// <summary>
        /// Distance from every ship at which a player is lost, in metres.
        /// </summary>
        private readonly float _lostDistance;

        /// <summary>
        /// The markers made so far, by ship id.
        /// </summary>
        private readonly Dictionary<int, Marker> _markers = new();

        /// <summary>
        /// The camera the player looks through.
        /// </summary>
        private Camera _camera;

        /// <summary>
        /// Finds the parts.
        /// </summary>
        public HudMarkers(VisualElement root, float lostDistance)
        {
            _area = root.Q("markers");
            _warning = root.Q<Label>("warning");
            _lostDistance = lostDistance;
        }

        /// <summary>
        /// Places the markers for this frame, or hides them if the player isn't in open space.
        /// </summary>
        public void Show(PlayerSim player)
        {
            if (_camera == null)
                _camera = Camera.main;
            bool inSpace = player.Body.Frame == FrameMath.World && _camera != null;
            Hud.SetVisible(_area, inSpace);
            Hud.SetVisible(_warning, false);
            if (!inSpace)
                return;
            foreach (ShipRoot ship in ShipRegistry.All)
            {
                if (!_markers.TryGetValue(ship.ShipId, out Marker marker))
                {
                    marker = new Marker(_area);
                    _markers.Add(ship.ShipId, marker);
                }
                Place(marker, ship);
            }
            ShowWarning(player);
        }

        /// <summary>
        /// Puts a marker on its ship, or on the edge of the screen toward it. A ship behind the
        /// camera appears mirrored, so its position is flipped and pushed to the edge.
        /// </summary>
        private void Place(Marker marker, ShipRoot ship)
        {
            Vector3 eye = _camera.transform.position;
            Vector3 hull = ship.transform.TransformPoint(ship.HullBounds.ClosestPoint(ship.transform.InverseTransformPoint(eye)));
            marker.Text.text = $"{(ship.Role == ShipRole.Raider ? "Our ship" : "Hauler")}  {Vector3.Distance(eye, hull):F0} m";

            Vector2 half = _area.layout.size * 0.5f;
            if (float.IsNaN(half.x) || half.x <= EdgeMargin || half.y <= EdgeMargin)
                return;
            Vector3 view = _camera.WorldToViewportPoint(ship.transform.TransformPoint(ship.HullBounds.center));
            Vector2 offset = new((view.x - 0.5f) * 2f * half.x, (0.5f - view.y) * 2f * half.y);
            if (view.z < 0f)
                offset = -offset;
            if (offset.sqrMagnitude < 1f)
                offset = Vector2.up;
            float reach = Mathf.Min((half.x - EdgeMargin) / Mathf.Max(0.01f, Mathf.Abs(offset.x)), (half.y - EdgeMargin) / Mathf.Max(0.01f, Mathf.Abs(offset.y)));
            bool away = view.z < 0f || reach < 1f;
            if (away)
                offset *= reach;
            marker.Root.style.left = half.x + offset.x;
            marker.Root.style.top = half.y + offset.y;
            marker.Arrow.style.visibility = away ? Visibility.Visible : Visibility.Hidden;
            marker.Arrow.style.rotate = new Rotate(Angle.Degrees(Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg));
        }

        /// <summary>
        /// Warns a player who is drifting away. It measures with the same method as the rule that
        /// makes them lost.
        /// </summary>
        private void ShowWarning(PlayerSim player)
        {
            if (!ShipRegistry.TryGetNearest(player.Body.Position, SimClock.SimTick, out _, out float distance) || distance < _lostDistance * WarnShare)
                return;
            bool urgent = distance >= _lostDistance * UrgentShare;
            Hud.SetVisible(_warning, !urgent || Mathf.Repeat(Time.time * BlinksPerSecond, 1f) < BlinkShare);
            _warning.EnableInClassList("warning--urgent", urgent);
            _warning.text = urgent ? "TURN BACK" : $"You are drifting away: lost in {_lostDistance - distance:F0} m";
        }
    }
}
