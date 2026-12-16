using UnityEngine;
using UnityEngine.UIElements;
using WTA.Player;
using WTA.Ships;

namespace WTA.UI
{
    /// <summary>
    /// One deck of a ship drawn from above like a blueprint, nose to the right: grid, hull, rooms,
    /// doors, gravity zones and the crew aboard. Zones that are on are tinted; those that are off
    /// are hatched. Room names are labels on top of the drawing.
    /// Two of them make up the <see cref="MapScreen"/>, which redraws them every frame.
    /// New in the slice.
    /// </summary>
    public sealed class DeckPlan : VisualElement
    {
        /// <summary>
        /// Room around the ship, in metres.
        /// </summary>
        private const float Margin = 1.5f;

        /// <summary>
        /// Distance between grid lines, in metres.
        /// </summary>
        private const float GridStep = 2.5f;

        /// <summary>
        /// Distance between the hatching lines of a zone that is off, in metres.
        /// </summary>
        private const float HatchStep = 0.9f;

        /// <summary>
        /// Length of what stays visible at each side of an open door, as a share of its width.
        /// </summary>
        private const float OpenDoorShare = 0.2f;

        /// <summary>
        /// Colours of the drawing. Drawn lines can't use the theme's.
        /// </summary>
        private static readonly Color _ink = new Color32(190, 244, 240, 255), _accent = new Color32(64, 232, 224, 255), _warn = new Color32(255, 176, 64, 255);

        /// <summary>
        /// The plan.
        /// </summary>
        private readonly ShipMap _map;

        /// <summary>
        /// The deck: 0 or 1.
        /// </summary>
        private readonly int _deck;

        /// <summary>
        /// The ship drawn.
        /// </summary>
        private readonly ShipRoot _ship;

        /// <summary>
        /// Its doors.
        /// </summary>
        private readonly ShipDoor[] _doors;

        /// <summary>
        /// Its gravity zones.
        /// </summary>
        private readonly GravityZone[] _zones;

        /// <summary>
        /// The drawn area in metres: x is the ship's z, y the ship's x.
        /// </summary>
        private readonly Rect _area;

        /// <summary>
        /// Pixels per metre.
        /// </summary>
        private float _scale;

        /// <summary>
        /// Where the area's corner is, in pixels.
        /// </summary>
        private Vector2 _corner;

        /// <summary>
        /// The zone to point out, or null.
        /// </summary>
        public GravityZone Highlighted { get; set; }

        /// <summary>
        /// Builds the plan of one deck.
        /// </summary>
        public DeckPlan(ShipRoot ship, ShipMap map, int deck, GravityZone[] zones)
        {
            _ship = ship;
            _map = map;
            _deck = deck;
            _zones = zones;
            _doors = ship.GetComponentsInChildren<ShipDoor>(true);
            float width = 0f;
            foreach (Vector2 point in map.Outline)
                width = Mathf.Max(width, point.y);
            float stern = map.Outline[0].x;
            float nose = map.Outline[^1].x;
            _area = new Rect(stern - Margin, -width - Margin, nose - stern + Margin * 2f, (width + Margin) * 2f);
            AddToClassList("deck");
            foreach (ShipMap.Room room in map.Rooms)
            {
                if (room.Deck == deck && !string.IsNullOrEmpty(room.Name))
                    Add(BuildName(room));
            }
            generateVisualContent += Draw;
            RegisterCallback<GeometryChangedEvent>(_ => Fit());
        }

        /// <summary>
        /// A room's name, filling the room so it is centred in it.
        /// </summary>
        private static Label BuildName(in ShipMap.Room room)
        {
            Label label = new(room.Name.ToUpperInvariant()) { userData = room.Area, pickingMode = PickingMode.Ignore };
            label.AddToClassList("deck__room");
            return label;
        }

        /// <summary>
        /// Works out the scale for the size it got, and puts the names in their rooms.
        /// </summary>
        private void Fit()
        {
            Rect own = contentRect;
            _scale = Mathf.Min(own.width / _area.width, own.height / _area.height);
            _corner = (own.size - _area.size * _scale) * 0.5f;
            foreach (VisualElement child in Children())
            {
                Rect room = ToPixels((Rect)child.userData);
                child.style.left = room.x;
                child.style.top = room.y;
                child.style.width = room.width;
                child.style.height = room.height;
            }
            MarkDirtyRepaint();
        }

        /// <summary>
        /// Where a point of the plan is in this element, in pixels.
        /// </summary>
        private Vector2 ToPixels(float forward, float starboard)
        {
            return _corner + (new Vector2(forward, starboard) - _area.position) * _scale;
        }

        /// <summary>
        /// Where a rectangle of the plan is in this element, in pixels.
        /// </summary>
        private Rect ToPixels(Rect plan)
        {
            return new Rect(ToPixels(plan.x, plan.y), plan.size * _scale);
        }

        /// <summary>
        /// Draws everything, from the bottom up.
        /// </summary>
        private void Draw(MeshGenerationContext context)
        {
            if (_scale <= 0f)
                return;
            Painter2D painter = context.painter2D;
            DrawGrid(painter);
            DrawHull(painter);
            foreach (GravityZone zone in _zones)
            {
                if (_map.IsOnDeck(zone.ShipBounds, _deck))
                    DrawZone(painter, zone);
            }
            foreach (ShipMap.Room room in _map.Rooms)
            {
                if (room.Deck == _deck)
                    DrawBox(painter, ToPixels(room.Area), Color.clear, Fade(_accent, 0.75f), 1.5f);
            }
            foreach (ShipDoor door in _doors)
            {
                if (_map.DeckAt(door.Doorway.min.y) == _deck)
                    DrawDoor(painter, door);
            }
            foreach (PlayerSim player in PlayerSim.All)
            {
                if (player.Body != null && !player.IsOut && player.Body.Frame == _ship.ShipId && _map.DeckAt(player.Body.Position.y - 0.9f) == _deck)
                    DrawPlayer(painter, player);
            }
        }

        /// <summary>
        /// Draws the paper's grid.
        /// </summary>
        private void DrawGrid(Painter2D painter)
        {
            painter.strokeColor = Fade(_accent, 0.07f);
            painter.lineWidth = 1f;
            painter.BeginPath();
            for (float forward = Mathf.Ceil(_area.xMin / GridStep) * GridStep; forward <= _area.xMax; forward += GridStep)
            {
                painter.MoveTo(ToPixels(forward, _area.yMin));
                painter.LineTo(ToPixels(forward, _area.yMax));
            }
            for (float starboard = Mathf.Ceil(_area.yMin / GridStep) * GridStep; starboard <= _area.yMax; starboard += GridStep)
            {
                painter.MoveTo(ToPixels(_area.xMin, starboard));
                painter.LineTo(ToPixels(_area.xMax, starboard));
            }
            painter.Stroke();
        }

        /// <summary>
        /// Draws the hull's edge: out along starboard, back along port.
        /// </summary>
        private void DrawHull(Painter2D painter)
        {
            Vector2[] outline = _map.Outline;
            painter.BeginPath();
            painter.MoveTo(ToPixels(outline[0].x, outline[0].y));
            for (int i = 1; i < outline.Length; i++)
                painter.LineTo(ToPixels(outline[i].x, outline[i].y));
            for (int i = outline.Length - 1; i >= 0; i--)
                painter.LineTo(ToPixels(outline[i].x, -outline[i].y));
            painter.ClosePath();
            painter.fillColor = Fade(_accent, 0.04f);
            painter.Fill();
            painter.strokeColor = Fade(_accent, 0.45f);
            painter.lineWidth = 2f;
            painter.Stroke();
        }

        /// <summary>
        /// Draws a gravity zone: tinted while on, hatched while off.
        /// </summary>
        private void DrawZone(Painter2D painter, GravityZone zone)
        {
            Bounds bounds = zone.ShipBounds;
            Rect plan = new(bounds.min.z, bounds.min.x, bounds.size.z, bounds.size.x);
            bool highlighted = zone == Highlighted;
            Color line = zone.IsOn ? _accent : _warn;
            if (!zone.IsOn)
            {
                painter.strokeColor = Fade(_warn, highlighted ? 0.5f : 0.28f);
                painter.lineWidth = 1f;
                painter.BeginPath();
                for (float along = HatchStep; along < plan.width + plan.height; along += HatchStep)
                {
                    float left = Mathf.Max(0f, along - plan.height);
                    float right = Mathf.Min(plan.width, along);
                    painter.MoveTo(ToPixels(plan.x + left, plan.y + along - left));
                    painter.LineTo(ToPixels(plan.x + right, plan.y + along - right));
                }
                painter.Stroke();
            }
            Color fill = zone.IsOn ? Fade(_accent, highlighted ? 0.28f : 0.13f) : Color.clear;
            DrawBox(painter, ToPixels(plan), fill, Fade(line, highlighted ? 1f : 0.35f), highlighted ? 3f : 1f);
        }

        /// <summary>
        /// Draws a door across its doorway: whole while closed, its two ends while open.
        /// </summary>
        private void DrawDoor(Painter2D painter, ShipDoor door)
        {
            Bounds doorway = door.Doorway;
            bool alongShip = doorway.size.z > doorway.size.x;
            Vector2 middle = new(doorway.center.z, doorway.center.x);
            Vector2 half = alongShip ? new Vector2(doorway.extents.z, 0f) : new Vector2(0f, doorway.extents.x);
            Vector2 from = middle - half;
            Vector2 to = middle + half;
            painter.strokeColor = door.IsOpen ? _warn : _ink;
            painter.lineWidth = 4f;
            painter.BeginPath();
            painter.MoveTo(ToPixels(from.x, from.y));
            if (door.IsOpen)
            {
                Vector2 end = Vector2.Lerp(from, to, OpenDoorShare);
                painter.LineTo(ToPixels(end.x, end.y));
                end = Vector2.Lerp(to, from, OpenDoorShare);
                painter.MoveTo(ToPixels(end.x, end.y));
            }
            painter.LineTo(ToPixels(to.x, to.y));
            painter.Stroke();
        }

        /// <summary>
        /// Draws a crew member: a dot, with a ring around the player at this computer.
        /// </summary>
        private void DrawPlayer(Painter2D painter, PlayerSim player)
        {
            Vector2 place = ToPixels(player.Body.Position.z, player.Body.Position.x);
            painter.fillColor = _ink;
            painter.BeginPath();
            painter.Arc(place, 5f, 0f, 360f);
            painter.Fill();
            if (player != PlayerSim.Local)
                return;
            painter.strokeColor = _ink;
            painter.lineWidth = 2f;
            painter.BeginPath();
            painter.Arc(place, 10f, 0f, 360f);
            painter.Stroke();
        }

        /// <summary>
        /// Draws a filled box with an edge.
        /// </summary>
        private static void DrawBox(Painter2D painter, Rect box, Color fill, Color line, float width)
        {
            painter.BeginPath();
            painter.MoveTo(box.min);
            painter.LineTo(new Vector2(box.xMax, box.yMin));
            painter.LineTo(box.max);
            painter.LineTo(new Vector2(box.xMin, box.yMax));
            painter.ClosePath();
            if (fill.a > 0f)
            {
                painter.fillColor = fill;
                painter.Fill();
            }
            painter.strokeColor = line;
            painter.lineWidth = width;
            painter.Stroke();
        }

        /// <summary>
        /// A colour made see-through.
        /// </summary>
        private static Color Fade(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }
    }
}
