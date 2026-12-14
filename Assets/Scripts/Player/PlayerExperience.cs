using System;
using ArenaPulse.Combat;
using UnityEngine;

namespace ArenaPulse.Player
{
    /// <summary>
    /// In-run XP and level. Collects XP from gem pickups and raises events for level-ups and XP changes.
    /// </summary>
    public class PlayerExperience : MonoBehaviour
    {
        // Keeps the exponential curve inside int range at absurdly high levels.
        private const float MaxXpThreshold = 1000000000f;

        [SerializeField] private int startingLevel = 1;
        [SerializeField] private int baseXpToLevel = 25;
        [SerializeField] private float linearXpGrowth = 15f;
        [SerializeField] private float exponentialXpFactor = 1.12f;

        private PlayerHealth playerHealth;

        public int CurrentLevel { get; private set; }
        public int CurrentXp { get; private set; }
        public int XpToNextLevel { get; private set; }

        public float NormalizedProgress =>
            XpToNextLevel > 0 ? Mathf.Clamp01((float)CurrentXp / XpToNextLevel) : 0f;

        /// <summary>Raised with (currentXp, xpToNextLevel, currentLevel), including the initial state.</summary>
        public event Action<int, int, int> OnXpChanged;

        /// <summary>Raised once per level gained, with the new level.</summary>
        public event Action<int> OnLevelUp;

        private void Awake()
        {
            TryGetComponent(out playerHealth);
            SetStartingState();
        }

        private void OnEnable()
        {
            PickupItem.OnAnyPickupCollected += HandlePickupCollected;
        }

        private void OnDisable()
        {
            PickupItem.OnAnyPickupCollected -= HandlePickupCollected;
        }

        private void Start()
        {
            NotifyXpChanged();
        }

        public void AddXp(int amount)
        {
            if (amount <= 0 || (playerHealth != null && playerHealth.IsDead))
            {
                return;
            }

            CurrentXp += amount;

            // A large burst can cover several levels; overflow carries into the next one.
            while (CurrentXp >= XpToNextLevel)
            {
                CurrentXp -= XpToNextLevel;
                CurrentLevel++;
                XpToNextLevel = CalculateXpForLevel(CurrentLevel);
                OnLevelUp?.Invoke(CurrentLevel);
            }

            NotifyXpChanged();
        }

        public void ResetExperience()
        {
            SetStartingState();
            NotifyXpChanged();
        }

        private void SetStartingState()
        {
            CurrentLevel = startingLevel;
            CurrentXp = 0;
            XpToNextLevel = CalculateXpForLevel(CurrentLevel);
        }

        /// <summary>(base + linear * n) * factor^n, where n is the number of levels above the starting one.</summary>
        private int CalculateXpForLevel(int level)
        {
            int n = Mathf.Max(0, level - startingLevel);
            float threshold = (baseXpToLevel + linearXpGrowth * n) * Mathf.Pow(exponentialXpFactor, n);

            // At least 1, so the level-up loop always terminates.
            return Mathf.Max(1, Mathf.RoundToInt(Mathf.Min(threshold, MaxXpThreshold)));
        }

        private void NotifyXpChanged()
        {
            OnXpChanged?.Invoke(CurrentXp, XpToNextLevel, CurrentLevel);
        }

        private void HandlePickupCollected(PickupType pickupType, int amount)
        {
            if (pickupType == PickupType.XpGem)
            {
                AddXp(amount);
            }
        }
    }
}
