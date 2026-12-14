using UnityEngine;

namespace ArenaPulse.Combat
{
    public enum UpgradeType
    {
        WeaponDamage,
        WeaponFireRate,
        BonusProjectile,
        MoveSpeed,
        MaxHealthAndHeal,
        PickupRadius
    }

    /// <summary>One level-up card. Percentage upgrades store a fraction (0.2 = +20%) and stack additively.</summary>
    [CreateAssetMenu(fileName = "NewUpgradeData", menuName = "ArenaPulse/Upgrade Data")]
    public class UpgradeData : ScriptableObject
    {
        public string upgradeCode;
        public string displayName;
        [TextArea] public string description;
        public UpgradeType upgradeType;
        public float value;
        [Min(0)] [Tooltip("0 = unlimited.")] public int maxStacks;
        public Sprite icon;
        public Color accentColor = Color.white;
    }
}
