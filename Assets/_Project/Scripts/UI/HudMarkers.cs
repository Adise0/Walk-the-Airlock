using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WTA.Core;
using WTA.Interaction;
using WTA.Loot;
using WTA.Player;
using WTA.Session;
using WTA.Ships;

namespace WTA.UI
{
    /// <summary>
    /// Shows the player the way: markers with a name and the distance, kept at the edge of the
    /// screen with an arrow when the place is out of view. In open space there is one on each ship,
    /// and a warning before the player is far enough out to be lost. While the crew needs tools,
    /// there is one on the locker of each missing kind; while it has to hack a door, there is one on
    /// every hack panel, and while it has to grab its first crate, one on every crate.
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
        /// Closer than this a locker, panel or crate needs no marker, in metres: its prompt is in reach.
        /// </summary>
        private const float LockerReached = 2f;

        /// <summary>
        /// Hack panels or crates whose texts would be closer than this share one, in panel pixels:
        /// that of the nearest.
        /// </summary>
        private const float TextWidth = 220f, TextHeight = 30f;

        /// <summary>
        /// One marker.
        /// </summary>
        private sealed class Marker
        {
            /// <summary>
            /// The whole marker.
            /// </summary>
            public readonly VisualElement Root = new() { pickingMode = PickingMode.Ignore };

            /// <summary>
            /// Points off the screen toward the place.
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
        /// The ships' markers made so far, by ship id.
        /// </summary>
        private readonly Dictionary<int, Marker> _ships = new();

        /// <summary>
        /// The lockers' markers made so far, by kind of tool.
        /// </summary>
        private readonly Dictionary<ToolKind, Marker> _lockers = new();

        /// <summary>
        /// The markers made so far for hack panels and crates, which never show together.
        /// </summary>
        private readonly List<Marker> _targets = new();

        /// <summary>
        /// Where the hack panels or crates are and how far away, nearest first. Reused each frame.
        /// </summary>
        private readonly List<(Vector3 Point, float Distance)> _sorted = new();

        /// <summary>
        /// Where their texts are this frame, from the middle of the screen.
        /// </summary>
        private readonly List<Vector2> _texts = new();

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
        /// Places the markers for this frame. What the crew has to do now decides what is
        /// marked.
        /// </summary>
        public void Show(PlayerSim player, HudObjectives objectives)
        {
            if (_camera == null)
                _camera = Camera.main;
            Hud.SetVisible(_warning, false);
            foreach (Marker marker in _ships.Values)
                Hud.SetVisible(marker.Root, false);
            foreach (Marker marker in _lockers.Values)
                Hud.SetVisible(marker.Root, false);
            foreach (Marker marker in _targets)
                Hud.SetVisible(marker.Root, false);
            if (_camera == null)
                return;
            if (objectives.IsHacking)
                ShowTargets<HackPanel>("HACK PANEL");
            else if (objectives.IsGrabbingFirst)
                ShowTargets<Crate>("CRATE");
            if (objectives.MissingTools != ToolKind.None)
                ShowLockers(objectives.MissingTools);
            if (player.Body.Frame != FrameMath.World)
                return;
            foreach (ShipRoot ship in ShipRegistry.All)
                ShowShip(ship);
            ShowWarning(player);
        }

        /// <summary>
        /// Marks the lockers that hold a missing tool. They hang side by side, so every other marker
        /// has its text above.
        /// </summary>
        private void ShowLockers(ToolKind missing)
        {
            foreach (IInteractable interactable in InteractableRegistry.All)
            {
                if (interactable is not ToolLocker locker || (missing & locker.Kind) == 0)
                    continue;
                if (!_lockers.TryGetValue(locker.Kind, out Marker marker))
                {
                    marker = new Marker(_area);
                    marker.Root.AddToClassList("marker--place");
                    marker.Root.EnableInClassList("marker--above", _lockers.Count % 2 == 1);
                    _lockers.Add(locker.Kind, marker);
                }
                Vector3 point = InteractionQuery.WorldPoint(locker, SimClock.RenderTick);
                float distance = Vector3.Distance(_camera.transform.position, point);
                Hud.SetVisible(marker.Root, distance > LockerReached);
                marker.Text.text = $"{locker.ToolName.ToUpperInvariant()}  {distance:F0} M";
                Place(marker, point, out _);
            }
        }

        /// <summary>
        /// Marks everything of one kind that is in view. From afar they are almost in one spot, so one text does for
        /// those close together, and of those out of view only the nearest gets an arrow, if it is
        /// nearer than all others.
        /// </summary>
        private void ShowTargets<T>(string name) where T : IInteractable
        {
            _sorted.Clear();
            _texts.Clear();
            foreach (IInteractable interactable in InteractableRegistry.All)
            {
                if (interactable is not T)
                    continue;
                Vector3 point = InteractionQuery.WorldPoint(interactable, SimClock.RenderTick);
                _sorted.Add((point, Vector3.Distance(_camera.transform.position, point)));
            }
            _sorted.Sort((a, b) => a.Distance.CompareTo(b.Distance));
            for (int i = 0; i < _sorted.Count; i++)
            {
                (Vector3 point, float distance) = _sorted[i];
                if (i == _targets.Count)
                {
                    _targets.Add(new Marker(_area));
                    _targets[i].Root.AddToClassList("marker--place");
                }
                Marker marker = _targets[i];
                bool inView = Place(marker, point, out Vector2 place);
                if (distance < LockerReached || (!inView && i > 0))
                    continue;
                Hud.SetVisible(marker.Root, true);
                bool hasText = !_texts.Exists(other => Mathf.Abs(other.x - place.x) < TextWidth && Mathf.Abs(other.y - place.y) < TextHeight);
                Hud.SetVisible(marker.Text, hasText);
                if (!hasText)
                    continue;
                _texts.Add(place);
                marker.Text.text = $"{name}  {distance:F0} M";
            }
        }

        /// <summary>
        /// Marks a ship, with the distance to its hull.
        /// </summary>
        private void ShowShip(ShipRoot ship)
        {
            if (!_ships.TryGetValue(ship.ShipId, out Marker marker))
            {
                marker = new Marker(_area);
                _ships.Add(ship.ShipId, marker);
            }
            Vector3 eye = _camera.transform.position;
            Vector3 hull = ship.transform.TransformPoint(ship.HullBounds.ClosestPoint(ship.transform.InverseTransformPoint(eye)));
            Hud.SetVisible(marker.Root, true);
            marker.Text.text = $"{(ship.Role == ShipRole.Raider ? "OUR SHIP" : "HAULER")}  {Vector3.Distance(eye, hull):F0} M";
            Place(marker, ship.transform.TransformPoint(ship.HullBounds.center), out _);
        }

        /// <summary>
        /// Puts a marker on a point in the world, or on the edge of the screen toward it. A point
        /// behind the camera appears mirrored, so its position is flipped and pushed to the edge.
        /// Returns whether the point itself is in view, and the marker's place from the middle of the
        /// screen.
        /// </summary>
        private bool Place(Marker marker, Vector3 point, out Vector2 offset)
        {
            offset = Vector2.zero;
            Vector2 half = _area.layout.size * 0.5f;
            if (float.IsNaN(half.x) || half.x <= EdgeMargin || half.y <= EdgeMargin)
                return false;
            Vector3 view = _camera.WorldToViewportPoint(point);
            offset = new Vector2((view.x - 0.5f) * 2f * half.x, (0.5f - view.y) * 2f * half.y);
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
            marker.Root.EnableInClassList("marker--away", away);
            marker.Arrow.style.rotate = new Rotate(Angle.Degrees(Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg));
            return !away;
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
            _warning.text = urgent ? "TURN BACK" : $"DRIFTING AWAY: LOST IN {_lostDistance - distance:F0} M";
        }
    }
}
