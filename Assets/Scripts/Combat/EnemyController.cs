using System;
using ArenaPulse.Core;
using UnityEngine;

namespace ArenaPulse.Combat
{
    [RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer), typeof(CircleCollider2D))]
    public class EnemyController : MonoBehaviour, IDamageable
    {
        // Flanking enemies switch to a direct chase inside this distance.
        private const float FlankCutoffDistance = 2.5f;

        private static int playerLayer = -1;

        [SerializeField] private float hitFlashDuration = 0.08f;
        [SerializeField] private float defaultKnockbackForce = 6.5f;
        [SerializeField] private float knockbackDecay = 18f;
        [SerializeField] private float spriteRotationSpeed = 720f;

        [Tooltip("Optional: lets a scene-placed enemy initialize itself for standalone testing.")]
        [SerializeField] private EnemyData defaultEnemyData;

        private Rigidbody2D body;
        private SpriteRenderer spriteRenderer;
        private CircleCollider2D circleCollider;
        private Transform target;
        private GameObjectPool pool;
        private Vector2 knockbackVelocity;
        private float flashTimer;

        public EnemyData Data { get; private set; }
        public float CurrentHealth { get; private set; }
        public bool IsDead { get; private set; }

        public event Action<EnemyController> OnDied;
        public static event Action<EnemyController> OnAnyEnemyDied;

        private void Awake()
        {
            body = GetComponent<Rigidbody2D>();
            spriteRenderer = GetComponent<SpriteRenderer>();
            circleCollider = GetComponent<CircleCollider2D>();
            body.sleepMode = RigidbodySleepMode2D.NeverSleep;   // keeps OnCollisionStay2D firing
            if (playerLayer < 0)
            {
                playerLayer = LayerMask.NameToLayer("Player");
            }
        }

        private void Start()
        {
            if (Data == null && defaultEnemyData != null)
            {
                GameObject player = GameObject.FindWithTag("Player");
                Initialize(defaultEnemyData, player != null ? player.transform : null, null);
            }
        }

        public void Initialize(EnemyData enemyData, Transform targetPlayer, GameObjectPool ownerPool)
        {
            Data = enemyData;
            target = targetPlayer;
            pool = ownerPool;
            CurrentHealth = enemyData.maxHealth;
            IsDead = false;
            knockbackVelocity = Vector2.zero;
            flashTimer = 0f;

            spriteRenderer.sprite = enemyData.sprite;
            spriteRenderer.color = enemyData.tintColor;
            circleCollider.radius = enemyData.colliderRadius;
            transform.localScale = Vector3.one * enemyData.visualScale;

            circleCollider.enabled = true;
            body.linearVelocity = Vector2.zero;
        }

        private void Update()
        {
            if (flashTimer <= 0f)
            {
                return;
            }

            flashTimer -= Time.deltaTime;
            if (flashTimer <= 0f && Data != null)
            {
                spriteRenderer.color = Data.tintColor;
            }
        }

        private void FixedUpdate()
        {
            if (IsDead || Data == null)
            {
                body.linearVelocity = Vector2.zero;
                return;
            }

            Vector2 moveDirection = Vector2.zero;
            if (target != null)
            {
                Vector2 toTarget = (Vector2)target.position - body.position;
                float distance = toTarget.magnitude;
                if (distance > 0.001f)
                {
                    moveDirection = toTarget / distance;
                    if (Mathf.Abs(Data.flankAngleDegrees) > 0.01f && distance > FlankCutoffDistance)
                    {
                        moveDirection = Rotate(moveDirection, Data.flankAngleDegrees);
                    }

                    float facing = Mathf.Atan2(moveDirection.y, moveDirection.x) * Mathf.Rad2Deg;
                    body.MoveRotation(Mathf.MoveTowardsAngle(body.rotation, facing,
                        spriteRotationSpeed * Time.fixedDeltaTime));
                }
            }

            body.linearVelocity = moveDirection * Data.moveSpeed + knockbackVelocity;
            knockbackVelocity = Vector2.MoveTowards(knockbackVelocity, Vector2.zero,
                knockbackDecay * Time.fixedDeltaTime);
        }

        public void TakeDamage(float amount)
        {
            if (IsDead || Data == null || amount <= 0f)
            {
                return;
            }

            CurrentHealth = Mathf.Max(CurrentHealth - amount, 0f);
            spriteRenderer.color = Color.white;
            flashTimer = hitFlashDuration;

            if (target != null)
            {
                Vector2 away = (body.position - (Vector2)target.position).normalized;
                ApplyKnockback(away * defaultKnockbackForce);
            }

            if (CurrentHealth <= 0f)
            {
                Die();
            }
        }

        /// <summary>Adds an impulse, scaled by the enemy's knockback resistance.</summary>
        public void ApplyKnockback(Vector2 impulse)
        {
            if (IsDead || Data == null)
            {
                return;
            }

            knockbackVelocity += impulse * (1f - Data.knockbackResistance);
        }

        private void OnCollisionStay2D(Collision2D collision)
        {
            if (IsDead || Data == null || collision.gameObject.layer != playerLayer)
            {
                return;
            }

            if (collision.gameObject.TryGetComponent<IDamageable>(out var damageable))
            {
                damageable.TakeDamage(Data.contactDamage);
            }
        }

        private void Die()
        {
            IsDead = true;
            circleCollider.enabled = false;
            knockbackVelocity = Vector2.zero;
            body.linearVelocity = Vector2.zero;
            flashTimer = 0f;
            spriteRenderer.color = Data.tintColor;

            OnDied?.Invoke(this);
            OnAnyEnemyDied?.Invoke(this);

            if (pool != null)
            {
                pool.Return(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private static Vector2 Rotate(Vector2 vector, float degrees)
        {
            float radians = degrees * Mathf.Deg2Rad;
            float cos = Mathf.Cos(radians);
            float sin = Mathf.Sin(radians);
            return new Vector2(vector.x * cos - vector.y * sin, vector.x * sin + vector.y * cos);
        }
    }
}
