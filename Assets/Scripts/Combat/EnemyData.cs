using UnityEngine;

namespace ArenaPulse.Combat
{
    [CreateAssetMenu(fileName = "NewEnemyData", menuName = "ArenaPulse/Enemy Data")]
    public class EnemyData : ScriptableObject
    {
        [Header("Identity")]
        [Tooltip("e.g. enemy_swarmer, enemy_bruiser, enemy_stalker")]
        public string enemyCode;
        public string displayName;

        [Header("Combat")]
        [Min(1f)] public float maxHealth = 25f;
        [Min(0.1f)] public float moveSpeed = 3.5f;
        [Min(0f)] public float contactDamage = 10f;
        [Range(0f, 1f)] [Tooltip("0 = full knockback, 1 = immune.")] public float knockbackResistance = 0f;
        [Range(-45f, 45f)] [Tooltip("0 = direct chase; non-zero flanks diagonally until close.")]
        public float flankAngleDegrees = 0f;

        [Header("Rewards")]
        [Min(1)] public int xpReward = 5;
        [Min(0)] public int coinReward = 1;
        [Range(0f, 1f)] public float coinDropChance = 0.35f;

        [Header("Visuals")]
        public Sprite sprite;
        public Color tintColor = Color.white;
        [Min(0.1f)] public float colliderRadius = 0.38f;
        [Min(0.2f)] public float visualScale = 1f;
    }
}
