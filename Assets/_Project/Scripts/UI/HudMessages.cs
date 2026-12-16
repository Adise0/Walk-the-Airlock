using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WTA.UI
{
    /// <summary>
    /// The crew messages, in the comms block at the top left. Each stays a few seconds; when there
    /// are too many, the oldest goes first.
    /// Part of the <see cref="Hud"/>; plain C#. The messages come from the Session layer's RaidFeed.
    /// New in the slice.
    /// </summary>
    public sealed class HudMessages
    {
        /// <summary>
        /// Most messages at once.
        /// </summary>
        private const int MaxMessages = 4;

        /// <summary>
        /// Seconds a message stays.
        /// </summary>
        private const float StaySeconds = 4f;

        /// <summary>
        /// Seconds of that during which it fades.
        /// </summary>
        private const float FadeSeconds = 0.5f;

        /// <summary>
        /// Holds the messages, oldest first.
        /// </summary>
        private readonly VisualElement _list;

        /// <summary>
        /// Seconds left for each message, in the same order.
        /// </summary>
        private readonly List<float> _timeLeft = new();

        /// <summary>
        /// Messages go into this element.
        /// </summary>
        public HudMessages(VisualElement list)
        {
            _list = list;
        }

        /// <summary>
        /// Shows a message, in capitals. Nothing in it is read as formatting, since it can hold a
        /// player's name.
        /// </summary>
        public void Add(string text)
        {
            if (_timeLeft.Count == MaxMessages)
                RemoveOldest();
            Label label = new(text.ToUpperInvariant()) { enableRichText = false, pickingMode = PickingMode.Ignore };
            label.AddToClassList("message");
            _list.Add(label);
            _timeLeft.Add(StaySeconds);
        }

        /// <summary>
        /// Lets time pass: fades the messages and removes those that are done.
        /// </summary>
        public void Step(float delta)
        {
            for (int i = 0; i < _timeLeft.Count; i++)
            {
                _timeLeft[i] -= delta;
                _list[i].style.opacity = Mathf.Clamp01(_timeLeft[i] / FadeSeconds);
            }
            while (_timeLeft.Count > 0 && _timeLeft[0] <= 0f)
                RemoveOldest();
        }

        /// <summary>
        /// Removes the oldest message.
        /// </summary>
        private void RemoveOldest()
        {
            _timeLeft.RemoveAt(0);
            _list.RemoveAt(0);
        }
    }
}
