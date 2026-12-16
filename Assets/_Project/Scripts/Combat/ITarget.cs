using WTA.Bodies;

namespace WTA.Combat
{
    /// <summary>
    /// Someone the guards hunt: the players. Implementations add themselves to
    /// <see cref="TargetRegistry"/>. It lets guards find players without knowing the Player layer.
    /// New in the slice.
    /// </summary>
    public interface ITarget
    {
        /// <summary>
        /// Network object id, the same one as in <see cref="Shot.ShooterId"/>.
        /// </summary>
        int TargetId { get; }

        /// <summary>
        /// False while dead or lost.
        /// </summary>
        bool CanBeTargeted { get; }

        /// <summary>
        /// The physics body, for where they are.
        /// </summary>
        FrameBody Body { get; }
    }
}
