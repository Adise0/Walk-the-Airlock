using UnityEngine;
using UnityEngine.UIElements;
using WTA.Core;

namespace WTA.UI
{
    /// <summary>
    /// What every full-screen menu shares: it finds its layout, starts hidden, and while shown it
    /// frees the cursor and holds back the player's input (<see cref="MenuGate"/>).
    /// Each screen is its own class next to a UIDocument, whose layout has an element named
    /// "screen" around everything.
    /// New in the slice.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public abstract class MenuScreen : MonoBehaviour
    {
        /// <summary>
        /// The whole screen.
        /// </summary>
        protected VisualElement Screen { get; private set; }

        /// <summary>
        /// True while the screen is up.
        /// </summary>
        public bool IsShown { get; private set; }

        /// <summary>
        /// Finds the layout, lets the screen hook up its parts, and hides it.
        /// </summary>
        protected virtual void OnEnable()
        {
            Screen = GetComponent<UIDocument>().rootVisualElement.Q("screen");
            Build();
            SetShown(false);
        }

        /// <summary>
        /// Gives the cursor back.
        /// </summary>
        protected virtual void OnDisable()
        {
            IsShown = false;
            MenuGate.Set(this, false);
        }

        /// <summary>
        /// Finds the screen's parts and hooks up its buttons. The layout is made anew each time the
        /// screen is enabled, so nothing has to be unhooked.
        /// </summary>
        protected abstract void Build();

        /// <summary>
        /// Shows or hides the screen.
        /// </summary>
        protected void SetShown(bool shown)
        {
            IsShown = shown;
            Screen.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            MenuGate.Set(this, shown);
        }
    }
}
