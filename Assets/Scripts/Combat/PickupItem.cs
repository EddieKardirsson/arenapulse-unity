using System;
using ArenaPulse.Core;
using ArenaPulse.Player;
using UnityEngine;

namespace ArenaPulse.Combat
{
    public enum PickupType
    {
        XpGem,
        Coin
    }

    [RequireComponent(typeof(CircleCollider2D), typeof(SpriteRenderer), typeof(Rigidbody2D))]
    public class PickupItem : MonoBehaviour
    {
        private static int playerLayer = -1;

        [SerializeField] private PickupType pickupType = PickupType.XpGem;
        [SerializeField] private float baseMagnetRadius = 2.6f;
        [SerializeField] private float pullAcceleration = 28f;
        [SerializeField] private float maxPullSpeed = 13f;
        [SerializeField] private float maxLifetime = 35f;

        private CircleCollider2D circleCollider;
        private SpriteRenderer spriteRenderer;
        private Transform playerTransform;
        private PlayerHealth playerHealth;
        private GameObjectPool pool;
        private Func<float> radiusMultiplier;
        private float currentSpeed;
        private float lifetimeTimer;
        private bool isMagnetized;
        private bool collected;

        public static event Action<PickupType, int> OnAnyPickupCollected;

        public PickupType Type => pickupType;
        public int Value { get; private set; }
        public bool IsCollected => collected;

        private void Awake()
        {
            circleCollider = GetComponent<CircleCollider2D>();
            spriteRenderer = GetComponent<SpriteRenderer>();
            if (playerLayer < 0)
            {
                playerLayer = LayerMask.NameToLayer("Player");
            }
        }

        public void Initialize(int rewardValue, Transform player, GameObjectPool ownerPool,
            Func<float> radiusMultiplierProvider)
        {
            Value = rewardValue;
            playerTransform = player;
            playerHealth = null;
            if (player != null)
            {
                player.TryGetComponent(out playerHealth);
            }

            pool = ownerPool;
            radiusMultiplier = radiusMultiplierProvider;
            currentSpeed = 0f;
            isMagnetized = false;
            lifetimeTimer = maxLifetime;
            collected = false;
            circleCollider.enabled = true;
            spriteRenderer.enabled = true;
        }

        /// <summary>Folds another reward into this pickup (used when its pool is empty).</summary>
        public void AddValue(int amount)
        {
            Value += amount;
            lifetimeTimer = maxLifetime;
        }

        /// <summary>Pulls toward the player regardless of distance.</summary>
        public void Attract()
        {
            isMagnetized = true;
        }

        /// <summary>Banks the reward immediately, wherever the pickup is.</summary>
        public void Collect()
        {
            if (collected)
            {
                return;
            }

            int collectedValue = Value;
            ReturnToPool();
            OnAnyPickupCollected?.Invoke(pickupType, collectedValue);
        }

        public void ReturnToPool()
        {
            collected = true;
            if (pool != null)
            {
                pool.Return(gameObject);
            }
            else
            {
                gameObject.SetActive(false);
            }
        }

        private void Update()
        {
            if (collected)
            {
                return;
            }

            bool canPull = playerTransform != null && (playerHealth == null || !playerHealth.IsDead);
            if (!canPull)
            {
                isMagnetized = false;
                currentSpeed = 0f;
            }
            else if (!isMagnetized)
            {
                float radius = baseMagnetRadius * (radiusMultiplier != null ? radiusMultiplier() : 1f);
                Vector2 offset = playerTransform.position - transform.position;
                isMagnetized = offset.sqrMagnitude <= radius * radius;
            }

            if (isMagnetized)
            {
                currentSpeed = Mathf.MoveTowards(currentSpeed, maxPullSpeed, pullAcceleration * Time.deltaTime);
                transform.position = Vector2.MoveTowards(transform.position, playerTransform.position,
                    currentSpeed * Time.deltaTime);
                return;   // a pickup on its way to the player does not expire
            }

            lifetimeTimer -= Time.deltaTime;
            if (lifetimeTimer <= 0f)
            {
                ReturnToPool();
            }
        }

        private void OnTriggerEnter2D(Collider2D other)
        {
            if (collected || other.gameObject.layer != playerLayer || (playerHealth != null && playerHealth.IsDead))
            {
                return;
            }

            Collect();
        }
    }
}
