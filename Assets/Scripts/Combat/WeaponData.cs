using UnityEngine;

namespace ArenaPulse.Combat
{
    [CreateAssetMenu(fileName = "NewWeaponData", menuName = "ArenaPulse/Weapon Data")]
    public class WeaponData : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("Catalog code; must match DatabaseSeeder.cs (e.g. weapon_pulse_blaster).")]
        public string weaponCode;
        public string displayName;

        [Header("Combat")]
        [Min(0f)] public float damage = 10f;
        [Min(0.01f)] [Tooltip("Shots per second.")] public float fireRate = 1f;
        [Min(0f)] public float projectileSpeed = 12f;
        [Min(0.05f)] public float projectileLifetime = 1.5f;
        [Min(1)] public int projectilesPerShot = 1;
        [Min(0f)] [Tooltip("Total degrees spread across a multi-projectile burst.")] public float spreadAngle;
        [Min(0f)] public float targetingRange = 10f;

        [Header("Visuals")]
        public Sprite weaponSprite;
        public Sprite projectileSprite;
        public Color projectileColor = Color.white;
    }
}
