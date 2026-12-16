using WTA.Interaction;

namespace WTA.Player
{
    /// <summary>
    /// The tools a player has, at most one of each kind, by their interactable id. Part of the
    /// predicted <see cref="PlayerState"/>, so dropping and picking up show at once.
    /// Also knows which hotbar slot belongs to which tool.
    /// New in the slice.
    /// </summary>
    public struct ToolBelt
    {
        /// <summary>
        /// Every kind of tool, one by one.
        /// </summary>
        public static readonly ToolKind[] AllKinds = { ToolKind.Wrench, ToolKind.HackKit };

        /// <summary>
        /// Id of the wrench, or <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        public int Wrench;

        /// <summary>
        /// Id of the hack kit, or <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        public int HackKit;

        /// <summary>
        /// No tools.
        /// </summary>
        public static ToolBelt Empty => new() { Wrench = InteractionQuery.NoTarget, HackKit = InteractionQuery.NoTarget };

        /// <summary>
        /// The slot a tool goes in.
        /// </summary>
        public static HotbarSlot SlotOf(ToolKind kind)
        {
            return kind == ToolKind.Wrench ? HotbarSlot.Wrench : HotbarSlot.HackKit;
        }

        /// <summary>
        /// The tool that goes in a slot, or none.
        /// </summary>
        public static ToolKind KindOf(HotbarSlot slot)
        {
            return slot == HotbarSlot.Wrench ? ToolKind.Wrench : slot == HotbarSlot.HackKit ? ToolKind.HackKit : ToolKind.None;
        }

        /// <summary>
        /// Which kinds there are, combined.
        /// </summary>
        public readonly ToolKind GetKinds()
        {
            ToolKind kinds = ToolKind.None;
            if (Wrench != InteractionQuery.NoTarget)
                kinds |= ToolKind.Wrench;
            if (HackKit != InteractionQuery.NoTarget)
                kinds |= ToolKind.HackKit;
            return kinds;
        }

        /// <summary>
        /// Id of the tool of a kind, or <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        public readonly int Get(ToolKind kind)
        {
            return kind == ToolKind.Wrench ? Wrench : kind == ToolKind.HackKit ? HackKit : InteractionQuery.NoTarget;
        }

        /// <summary>
        /// Puts a tool of a kind in, or takes it out with <see cref="InteractionQuery.NoTarget"/>.
        /// </summary>
        public void Set(ToolKind kind, int id)
        {
            if (kind == ToolKind.Wrench)
                Wrench = id;
            else if (kind == ToolKind.HackKit)
                HackKit = id;
        }
    }
}
