using UnityEngine;
using UnityEngine.UIElements;

namespace WTA.UI
{
    /// <summary>
    /// A ring that fills clockwise while F is held. Its colour is its USS "color".
    /// Created by <see cref="HudPrompt"/> around the crosshair.
    /// New in the slice.
    /// </summary>
    public class HoldRing : VisualElement
    {
        /// <summary>
        /// Thickness of the ring, in panel pixels.
        /// </summary>
        private const float Thickness = 5f;

        /// <summary>
        /// How full it is, from 0 to 1.
        /// </summary>
        private float _progress;

        /// <summary>
        /// An empty ring.
        /// </summary>
        public HoldRing()
        {
            AddToClassList("hold-ring");
            pickingMode = PickingMode.Ignore;
            generateVisualContent += Draw;
        }

        /// <summary>
        /// Sets how full it is, from 0 to 1. At 0 nothing is drawn.
        /// </summary>
        public void SetProgress(float progress)
        {
            if (progress == _progress)
                return;
            _progress = progress;
            MarkDirtyRepaint();
        }

        /// <summary>
        /// Draws a faint full circle and the filled part over it.
        /// </summary>
        private void Draw(MeshGenerationContext context)
        {
            if (_progress <= 0f)
                return;
            Color color = resolvedStyle.color;
            DrawArc(context.painter2D, 360f, new Color(color.r, color.g, color.b, color.a * 0.2f));
            DrawArc(context.painter2D, 360f * _progress, color);
        }

        /// <summary>
        /// Draws part of the circle, starting at the top.
        /// </summary>
        private void DrawArc(Painter2D painter, float degrees, Color color)
        {
            painter.lineWidth = Thickness;
            painter.strokeColor = color;
            painter.BeginPath();
            painter.Arc(contentRect.center, contentRect.width * 0.5f - Thickness, Angle.Degrees(-90f), Angle.Degrees(degrees - 90f));
            painter.Stroke();
        }
    }
}
