using System;
using ArenaPulse.Combat;
using UnityEngine;

namespace ArenaPulse.Player
{
    /// <summary>
    /// Player hit points with brief invulnerability frames (i-frames) after damage, a sprite flash while
    /// invulnerable, and events for health changes and death.
    /// </summary>
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        private const float FlashAlpha = 0.25f;

        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float invulnerabilityDuration = 0.6f;
        [SerializeField] private float flashInterval = 0.08f;

        private SpriteRenderer[] spriteRenderers;
        private PlayerController playerController;
        private Rigidbody2D body;

        private float invulnerabilityTimer;
        private float flashTimer;
        private bool flashDimmed;
        private float baseMaxHealth;

        public float CurrentHealth { get; private set; }
        public float MaxHealth => maxHealth;
        public bool IsInvulnerable => invulnerabilityTimer > 0f;
        public bool IsDead { get; private set; }

        /// <summary>Blocks all damage, e.g. while a won run is still playing out.</summary>
        public bool IsDamageImmune { get; set; }

        /// <summary>Raised with (currentHealth, maxHealth) on every change, including the initial value.</summary>
        public event Action<float, float> OnHealthChanged;

        /// <summary>Raised only when damage actually lands, unlike OnHealthChanged.</summary>
        public event Action OnDamaged;

        /// <summary>Raised exactly once, when health reaches zero.</summary>
        public event Action OnDied;

        private void Awake()
        {
            spriteRenderers = GetComponentsInChildren<SpriteRenderer>(true);
            TryGetComponent(out playerController);
            TryGetComponent(out body);

            // Valid before Start so early damage or readers never see zero; the event itself fires in Start.
            CurrentHealth = maxHealth;
            baseMaxHealth = maxHealth;
        }

        private void Start()
        {
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        private void Update()
        {
            if (IsDead || invulnerabilityTimer <= 0f)
            {
                return;
            }

            invulnerabilityTimer -= Time.deltaTime;
            if (invulnerabilityTimer <= 0f)
            {
                invulnerabilityTimer = 0f;
                flashDimmed = false;
                SetAlpha(1f);
                return;
            }

            flashTimer -= Time.deltaTime;
            if (flashTimer <= 0f)
            {
                flashTimer += Mathf.Max(flashInterval, 0.01f);
                flashDimmed = !flashDimmed;
                SetAlpha(flashDimmed ? FlashAlpha : 1f);
            }
        }

        public void TakeDamage(float amount)
        {
            if (IsDead || IsDamageImmune || IsInvulnerable || amount <= 0f)
            {
                return;
            }

            CurrentHealth = Mathf.Clamp(CurrentHealth - amount, 0f, maxHealth);
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
            OnDamaged?.Invoke();

            if (CurrentHealth <= 0f)
            {
                Die();
                return;
            }

            invulnerabilityTimer = invulnerabilityDuration;
            flashDimmed = true;
            flashTimer = Mathf.Max(flashInterval, 0.01f);
            SetAlpha(FlashAlpha);
        }

        public void Heal(float amount)
        {
            if (IsDead || amount <= 0f)
            {
                return;
            }

            CurrentHealth = Mathf.Min(CurrentHealth + amount, maxHealth);
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        public void IncreaseMaxHealth(float bonusAmount, bool healBySameAmount = true)
        {
            if (IsDead || bonusAmount <= 0f)
            {
                return;
            }

            maxHealth += bonusAmount;
            if (healBySameAmount)
            {
                CurrentHealth = Mathf.Min(CurrentHealth + bonusAmount, maxHealth);
            }

            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        /// <summary>Removes every max health bonus (run restarts). Does not revive or heal.</summary>
        public void ResetMaxHealth()
        {
            maxHealth = baseMaxHealth;
            CurrentHealth = Mathf.Min(CurrentHealth, maxHealth);
            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        /// <summary>Full revive for a new run: base max health, full HP, not dead, movement restored.</summary>
        public void ResetHealth()
        {
            maxHealth = baseMaxHealth;
            CurrentHealth = maxHealth;
            IsDead = false;
            IsDamageImmune = false;
            invulnerabilityTimer = 0f;
            flashTimer = 0f;
            flashDimmed = false;
            SetAlpha(1f);

            if (playerController != null)
            {
                playerController.enabled = true;
            }

            OnHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        private void Die()
        {
            IsDead = true;
            invulnerabilityTimer = 0f;
            SetAlpha(1f);

            if (playerController != null)
            {
                playerController.enabled = false;
            }

            if (body != null)
            {
                body.linearVelocity = Vector2.zero;
            }

            OnDied?.Invoke();
        }

        private void SetAlpha(float alpha)
        {
            for (int i = 0; i < spriteRenderers.Length; i++)
            {
                Color color = spriteRenderers[i].color;
                color.a = alpha;
                spriteRenderers[i].color = color;
            }
        }
    }
}
