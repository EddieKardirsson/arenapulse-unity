namespace ArenaPulse.Combat
{
    /// <summary>
    /// Shared damage contract for anything that can be hurt: the player, enemies and hazards.
    /// </summary>
    public interface IDamageable
    {
        void TakeDamage(float amount);
    }
}
