using System;
using UnityEngine;

namespace ArenaPulse.Combat
{
    /// <summary>
    /// The final-minute boss: chases the player, charges along a lane it announces first, damages them on
    /// contact and raises static events for spawn, health and defeat. Reused between runs, so Initialize
    /// resets everything.
    /// </summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer), typeof(CircleCollider2D))]
    public class BossController : MonoBehaviour, IDamageable
    {
        private enum BossState { Chasing, Telegraphing, Charging, Recovering }

        private const float ArenaLimit = 18.8f;
        private const float TelegraphMinAlpha = 0.25f;
        private const float TelegraphMaxAlpha = 0.55f;
        private const float TelegraphPulsesPerSecond = 2.5f;

        [Header("Stats")]
        [SerializeField] private string bossDisplayName = "ARENA WARDEN";
        [SerializeField] private float maxHealth = 900f;
        [SerializeField] private float moveSpeed = 2.6f;
        [SerializeField] private float contactDamage = 25f;
        [SerializeField, Range(0f, 1f)] private float knockbackResistance = 0.90f;
        [SerializeField] private float knockbackForce = 6.5f;
        [SerializeField] private float knockbackDecay = 18f;

        [Header("Charge attack")]
        [SerializeField] private float initialAttackCooldown = 2.2f;
        [SerializeField] private float attackCooldown = 4.2f;
        [SerializeField] private float minAttackRange = 3.0f;
        [SerializeField] private float maxAttackRange = 11.5f;
        [SerializeField] private float telegraphDuration = 0.85f;
        [SerializeField] private float chargeSpeed = 13.5f;
        [SerializeField] private float chargeDuration = 0.55f;
        [SerializeField] private float recoverDuration = 0.75f;
        [SerializeField] private float chargeContactDamage = 35f;
        [SerializeField] private float telegraphLength = 8.5f;
        [Tooltip("World units. Matches the body, so standing clear of the lane is safe.")]
        [SerializeField] private float telegraphWidth = 1.8f;
        [SerializeField] private SpriteRenderer telegraphRenderer;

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
        private BossState state;
        private float stateTimer;   // time left in the state; while chasing, time until the next charge
        private float telegraphTime;
        private Vector2 lockedChargeDirection;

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

        // A boss returned to its pool mid-attack must not keep its lane or momentum.
        private void OnDisable()
        {
            ResetAttack();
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
            ResetAttack();
            stateTimer = initialAttackCooldown;

            spriteRenderer.color = baseTint;
            circleCollider.enabled = true;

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

        private void LateUpdate()
        {
            if (state != BossState.Telegraphing || telegraphRenderer == null)
            {
                return;
            }

            // After interpolation has moved the boss, so the lane never swings with its rotation.
            PlaceTelegraph();

            telegraphTime += Time.deltaTime;
            float pulse = 0.5f - 0.5f * Mathf.Cos(telegraphTime * TelegraphPulsesPerSecond * 2f * Mathf.PI);
            SetTelegraphAlpha(Mathf.Lerp(TelegraphMinAlpha, TelegraphMaxAlpha, pulse));
        }

        private void FixedUpdate()
        {
            if (!IsAlive)
            {
                body.linearVelocity = Vector2.zero;
                return;
            }

            stateTimer -= Time.fixedDeltaTime;
            switch (state)
            {
                case BossState.Chasing:
                    Chase();
                    if (stateTimer <= 0f)
                    {
                        TryBeginTelegraph();
                    }

                    break;

                case BossState.Telegraphing:
                    body.linearVelocity = Vector2.zero;
                    Face(lockedChargeDirection);
                    if (stateTimer <= 0f)
                    {
                        BeginCharge();
                    }

                    break;

                case BossState.Charging:
                    if (stateTimer <= 0f)
                    {
                        state = BossState.Recovering;
                        stateTimer = recoverDuration;
                        body.linearVelocity = Vector2.zero;
                    }
                    else
                    {
                        Charge();
                    }

                    break;

                case BossState.Recovering:
                    body.linearVelocity = Vector2.zero;
                    if (stateTimer <= 0f)
                    {
                        state = BossState.Chasing;
                        stateTimer = attackCooldown;
                        knockbackVelocity = Vector2.zero;   // hits taken while standing still do not stack up
                    }

                    break;
            }
        }

        private void Chase()
        {
            Vector2 moveDirection = Vector2.zero;
            if (playerTransform != null)
            {
                Vector2 toPlayer = (Vector2)playerTransform.position - body.position;
                float distance = toPlayer.magnitude;
                if (distance > 0.001f)
                {
                    moveDirection = toPlayer / distance;
                    Face(moveDirection);
                }
            }

            body.linearVelocity = moveDirection * moveSpeed + knockbackVelocity;
            knockbackVelocity = Vector2.MoveTowards(knockbackVelocity, Vector2.zero,
                knockbackDecay * Time.fixedDeltaTime);
        }

        private void Face(Vector2 direction)
        {
            float facing = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
            body.MoveRotation(Mathf.MoveTowardsAngle(body.rotation, facing,
                spriteRotationSpeed * Time.fixedDeltaTime));
        }

        private void TryBeginTelegraph()
        {
            if (playerTransform == null)
            {
                return;
            }

            Vector2 toPlayer = (Vector2)playerTransform.position - (Vector2)transform.position;
            float distance = toPlayer.magnitude;
            if (distance < minAttackRange || distance > maxAttackRange)
            {
                return;   // stays ready and charges as soon as the player is in range
            }

            lockedChargeDirection = distance > 0.001f ? toPlayer / distance : (Vector2)transform.right;
            state = BossState.Telegraphing;
            stateTimer = telegraphDuration;
            telegraphTime = 0f;
            knockbackVelocity = Vector2.zero;
            body.linearVelocity = Vector2.zero;
            ShowTelegraph();
        }

        private void BeginCharge()
        {
            HideTelegraph();
            state = BossState.Charging;
            stateTimer = chargeDuration;
            Charge();
        }

        // Stops at the arena edge instead of pushing into the walls.
        private void Charge()
        {
            Vector2 position = body.position;
            Vector2 next = position + lockedChargeDirection * (chargeSpeed * Time.fixedDeltaTime);
            next.x = Mathf.Clamp(next.x, -ArenaLimit, ArenaLimit);
            next.y = Mathf.Clamp(next.y, -ArenaLimit, ArenaLimit);

            body.linearVelocity = (next - position) / Time.fixedDeltaTime;
            Face(lockedChargeDirection);
        }

        private void ShowTelegraph()
        {
            if (telegraphRenderer == null || telegraphRenderer.sprite == null)
            {
                return;
            }

            // The child inherits the boss's scale, so divide it out to get true world units.
            Vector2 spriteSize = telegraphRenderer.sprite.bounds.size;
            Vector3 parentScale = transform.lossyScale;
            telegraphRenderer.transform.localScale = new Vector3(
                telegraphLength / (spriteSize.x * parentScale.x),
                telegraphWidth / (spriteSize.y * parentScale.y),
                1f);

            PlaceTelegraph();
            SetTelegraphAlpha(TelegraphMinAlpha);
            telegraphRenderer.enabled = true;
        }

        // Starts at the boss's centre and runs telegraphLength units along the charge.
        private void PlaceTelegraph()
        {
            float angle = Mathf.Atan2(lockedChargeDirection.y, lockedChargeDirection.x) * Mathf.Rad2Deg;
            Vector3 position = transform.position;
            position += (Vector3)(lockedChargeDirection * (telegraphLength * 0.5f));
            telegraphRenderer.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, angle));
        }

        private void SetTelegraphAlpha(float alpha)
        {
            Color color = baseTint;
            color.a = alpha;
            telegraphRenderer.color = color;
        }

        private void HideTelegraph()
        {
            if (telegraphRenderer != null)
            {
                telegraphRenderer.enabled = false;
            }
        }

        private void ResetAttack()
        {
            HideTelegraph();
            state = BossState.Chasing;
            stateTimer = attackCooldown;
            if (body != null)
            {
                body.linearVelocity = Vector2.zero;
            }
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

        // Both callbacks: a charge can graze the player for less than the step it takes Stay to arrive.
        private void OnCollisionEnter2D(Collision2D collision)
        {
            DealContactDamage(collision);
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            DealContactDamage(collision);
        }

        private void DealContactDamage(Collision2D collision)
        {
            if (!IsAlive || collision.gameObject.layer != playerLayer)
            {
                return;
            }

            // The player's own i-frames limit how often this lands.
            if (collision.gameObject.TryGetComponent<IDamageable>(out var damageable))
            {
                damageable.TakeDamage(state == BossState.Charging ? chargeContactDamage : contactDamage);
            }
        }

        private void Die()
        {
            circleCollider.enabled = false;
            knockbackVelocity = Vector2.zero;
            ResetAttack();
            flashTimer = 0f;
            spriteRenderer.color = baseTint;

            OnBossDefeated?.Invoke(this);
            gameObject.SetActive(false);   // the owning pool takes it back on reset
        }
    }
}
