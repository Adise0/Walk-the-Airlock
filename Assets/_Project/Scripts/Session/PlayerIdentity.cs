using UnityEngine;

namespace WTA.Session
{
    /// <summary>
    /// The name of the player at this computer, kept between sessions. Sent to the server when
    /// joining (<see cref="CrewAuthenticator"/>), where it identifies the player.
    /// ASSUMPTION: a name is enough for the slice; there are no accounts, so nobody checks that it
    /// is really them.
    /// New in the slice.
    /// </summary>
    public static class PlayerIdentity
    {
        /// <summary>
        /// Most characters in a name.
        /// </summary>
        public const int MaxLength = 16;

        /// <summary>
        /// Where the name is saved. In the editor each project folder has its own, because the
        /// Multiplayer Play Mode players would otherwise all share one name.
        /// </summary>
        private static string Key => Application.isEditor ? $"WTA.Name.{Application.dataPath}" : "WTA.Name";

        /// <summary>
        /// The name. The first time, a made-up one.
        /// </summary>
        public static string Name
        {
            get
            {
                if (!PlayerPrefs.HasKey(Key))
                    Name = $"Pirate{Random.Range(1000, 10000)}";
                return PlayerPrefs.GetString(Key);
            }
            set => PlayerPrefs.SetString(Key, value);
        }

        /// <summary>
        /// A name as it may be used: trimmed and not too long. Empty if nothing is left.
        /// </summary>
        public static string Clean(string name)
        {
            string trimmed = (name ?? "").Trim();
            return trimmed.Length > MaxLength ? trimmed.Substring(0, MaxLength).TrimEnd() : trimmed;
        }
    }
}
