namespace WTA.Combat
{
    /// <summary>
    /// What a shot does to whatever it hits, whoever fired it.
    /// </summary>
    public readonly struct Shot
    {
        /// <summary>
        /// Network object id of whoever fired it.
        /// </summary>
        public readonly int ShooterId;

        /// <summary>
        /// Health it takes away.
        /// </summary>
        public readonly float Damage;

        /// <summary>
        /// Push it gives a loose body, in newton-seconds: the speed gained is this over the mass.
        /// </summary>
        public readonly float Impulse;

        /// <summary>
        /// Fills every field.
        /// </summary>
        public Shot(int shooterId, float damage, float impulse)
        {
            ShooterId = shooterId;
            Damage = damage;
            Impulse = impulse;
        }
    }
}
