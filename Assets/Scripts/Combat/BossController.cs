using System;
using UnityEngine;

namespace ArenaPulse.Combat
{
    /// <summary>
    /// The final-minute boss: chases the player, damages them on contact and announces its spawn,
    /// health and defeat through static events. Reused between runs, so Initialize resets everything.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer), typeof(CircleCollider2D))]
    public class BossController : MonoBehaviour, IDamageable
    {
        [Header("Stats")]
        [SerializeField] private string bossDisplayName = "ARENA WARDEN";
        [SerializeField] private float maxHealth = 900f;
        [SerializeField] private float moveSpeed = 2.6f;
        [SerializeField] private float contactDamage = 25f;
        [SerializeField, Range(0f, 1f)] private float knockbackResistance = 0.90f;
        [SerializeField] private float knockbackForce = 6.5f;
        [SerializeField] private float knockbackDecay = 18f;

        [Header("Feedback")]
        [SerializeField] private float spriteRotationSpeed = 360f;
        [SerializeField] private Color baseTint = new Color(0.957f, 0.247f, 0.369f, 1f);   // #F43F5E
        [SerializeField] private float hitFlashDuration = 0.08f;

        [Header("Defeat reward")]
        [SerializeField] private int bonusXpBurstCount = 8;
        [SerializeField] private int bonusXpPerGem = 15;
        [SerializeField] private int bonusCoinBurstCount = 6;
        [SerializeField] private int bonusCoinsPerPickup = 5;

        private Rigidbody2D body;
        private CircleCollider2D circleCollider;
        private SpriteRenderer spriteRenderer;
        private Transform playerTransform;
        private Vector2 knockbackVelocity;
        private float flashTimer;
        private int playerLayer;
        private bool initialized;

        public string BossDisplayName => bossDisplayName;
        public float CurrentHealth { get; private set; }
        public float MaxHealth => maxHealth;
        public bool IsAlive => CurrentHealth > 0f;
        public int BonusXpBurstCount => bonusXpBurstCount;
        public int BonusXpPerGem => bonusXpPerGem;
        public int BonusCoinBurstCount => bonusCoinBurstCount;
        public int BonusCoinsPerPickup => bonusCoinsPerPickup;

        public static event Action<BossController> OnBossSpawned;

        /// <summary>Raised with (currentHealth, maxHealth).</summary>
        public static event Action<float, float> OnBossHealthChanged;

        public static event Action<BossController> OnBossDefeated;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            circleCollider = GetComponent<CircleCollider2D>();
            spriteRenderer = GetComponent<SpriteRenderer>();
            playerLayer = LayerMask.NameToLayer("Player");
            body.sleepMode = RigidbodySleepMode2D.NeverSleep;   // keeps OnCollisionStay2D firing
        }

        // Lets a boss placed by hand in a scene run without a spawner.
        private void Start()
        {
            if (!initialized)
            {
                GameObject player = GameObject.FindWithTag("Player");
                Initialize(player != null ? player.transform : null);
            }
        }

        public void Initialize(Transform targetPlayer)
        {
            initialized = true;
            playerTransform = targetPlayer;
            CurrentHealth = maxHealth;
            knockbackVelocity = Vector2.zero;
            flashTimer = 0f;

            spriteRenderer.color = baseTint;
            circleCollider.enabled = true;
            body.linearVelocity = Vector2.zero;

            OnBossSpawned?.Invoke(this);
            OnBossHealthChanged?.Invoke(CurrentHealth, maxHealth);
        }

        private void Update()
        {
            if (flashTimer <= 0f)
            {
                return;
            }

            flashTimer -= Time.deltaTime;
            if (flashTimer <= 0f)
            {
                spriteRenderer.color = baseTint;
            }
        }

        private void FixedUpdate()
        {
            if (!IsAlive)
            {
                body.linearVelocity = Vector2.zero;
                return;
            }

            Vector2 moveDirection = Vector2.zero;
            if (playerTransform != null)
            {
                Vector2 toPlayer = (Vector2)playerTransform.position - body.position;
                float distance = toPlayer.magnitude;
                if (distance > 0.001f)
                {
                    moveDirection = toPlayer / distance;
                    float facing = Mathf.Atan2(moveDirection.y, moveDirection.x) * Mathf.Rad2Deg;
                    body.MoveRotation(Mathf.MoveTowardsAngle(body.rotation, facing,
                        spriteRotationSpeed * Time.fixedDeltaTime));
                }
            }

            body.linearVelocity = moveDirection * moveSpeed + knockbackVelocity;
            knockbackVelocity = Vector2.MoveTowards(knockbackVelocity, Vector2.zero,
                knockbackDecay * Time.fixedDeltaTime);
        }

        public void TakeDamage(float amount)
        {
            if (!IsAlive || amount <= 0f)
            {
                return;
            }

            CurrentHealth = Mathf.Max(CurrentHealth - amount, 0f);
            spriteRenderer.color = Color.white;
            flashTimer = hitFlashDuration;

            if (playerTransform != null)
            {
                Vector2 away = (body.position - (Vector2)playerTransform.position).normalized;
                knockbackVelocity += away * (knockbackForce * (1f - knockbackResistance));
            }

            OnBossHealthChanged?.Invoke(CurrentHealth, maxHealth);

            if (CurrentHealth <= 0f)
            {
                Die();
            }
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            if (!IsAlive || collision.gameObject.layer != playerLayer)
            {
                return;
            }

            // The player's own i-frames limit how often this lands.
            if (collision.gameObject.TryGetComponent<IDamageable>(out var damageable))
            {
                damageable.TakeDamage(contactDamage);
            }
        }

        private void Die()
        {
            circleCollider.enabled = false;
            knockbackVelocity = Vector2.zero;
            body.linearVelocity = Vector2.zero;
            flashTimer = 0f;
            spriteRenderer.color = baseTint;

            OnBossDefeated?.Invoke(this);
            gameObject.SetActive(false);   // the owning pool takes it back on reset
        }
    }
}
