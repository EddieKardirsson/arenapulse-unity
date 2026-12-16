using UnityEngine;

namespace ArenaPulse.Combat
{
    /// <summary>
    /// An Armory perk, applied at the start of every run. Bonuses are fractions (0.15 = +15%) and add to
    /// the multipliers that level-up cards also use.
    /// </summary>
    [CreateAssetMenu(fileName = "NewPerkData", menuName = "ArenaPulse/Perk Data")]
    public class PerkData : ScriptableObject
    {
        [Tooltip("Catalog code, e.g. perk_overclock_coil. Must match DatabaseSeeder.cs.")]
        public string perkCode;
        public string displayName;
        [Min(0f)] public float fireRateBonus;
        [Min(0f)] public float pickupRadiusBonus;
    }
}
