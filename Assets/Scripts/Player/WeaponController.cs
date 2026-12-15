using System;
using ArenaPulse.Bridge;
using ArenaPulse.Combat;
using ArenaPulse.Core;
using UnityEngine;

namespace ArenaPulse.Player
{
    public class WeaponController : MonoBehaviour
    {
        // Per-step fan angle used when a weapon has no spread but BonusProjectiles adds extra shots.
        private const float FallbackSpreadStep = 8f;

        [SerializeField] private WeaponData defaultWeapon;
        [SerializeField] private WeaponData[] availableWeapons;
        [SerializeField] private GameObject projectilePrefab;
        [SerializeField] private Transform muzzlePoint;
        [SerializeField] private SpriteRenderer weaponVisualRenderer;
        [SerializeField] private LayerMask enemyLayer;
        [SerializeField] private int initialPoolSize = 32;

        private readonly Collider2D[] targetBuffer = new Collider2D[32];
        private ContactFilter2D enemyFilter;
        private GameObjectPool projectilePool;
        private PlayerHealth playerHealth;
        private GameBridge subscribedBridge;
        private float fireTimer;

        /// <summary>Raised once per volley, however many projectiles it holds.</summary>
        public static event Action OnAnyWeaponFired;

        public WeaponData ActiveWeapon { get; private set; }
        public float DamageMultiplier { get; set; } = 1f;
        public float FireRateMultiplier { get; set; } = 1f;
        public int BonusProjectiles { get; set; } = 0;

        private void Awake()
        {
            enemyFilter = new ContactFilter2D
            {
                useLayerMask = true,
                layerMask = enemyLayer,
                useTriggers = true
            };

            TryGetComponent(out playerHealth);

            projectilePool = new GameObjectPool(projectilePrefab);
            projectilePool.Prewarm(initialPoolSize);
        }

        private void OnEnable()
        {
            TrySubscribe();
        }

        private void Start()
        {
            // GameBridge may have awoken after our OnEnable; subscribe now if we missed it.
            TrySubscribe();

            GameBridge bridge = GameBridge.Instance;
            InitPayload payload = bridge != null ? bridge.CurrentInitPayload : null;
            EquipWeaponByCode(payload != null ? payload.equippedWeaponCode : null);
        }

        private void OnDisable()
        {
            if (subscribedBridge != null)
            {
                subscribedBridge.OnRunInitialized -= HandleRunInitialized;
                subscribedBridge = null;
            }
        }

        private void TrySubscribe()
        {
            GameBridge bridge = GameBridge.Instance;
            if (bridge == null || subscribedBridge == bridge)
            {
                return;
            }

            bridge.OnRunInitialized += HandleRunInitialized;
            subscribedBridge = bridge;
        }

        private void HandleRunInitialized(InitPayload payload)
        {
            EquipWeaponByCode(payload != null ? payload.equippedWeaponCode : null);
        }

        public void EquipWeaponByCode(string weaponCode)
        {
            WeaponData selected = null;
            if (!string.IsNullOrEmpty(weaponCode) && availableWeapons != null)
            {
                for (int i = 0; i < availableWeapons.Length; i++)
                {
                    WeaponData candidate = availableWeapons[i];
                    if (candidate != null && candidate.weaponCode == weaponCode)
                    {
                        selected = candidate;
                        break;
                    }
                }
            }

            ActiveWeapon = selected != null ? selected : defaultWeapon;

            if (ActiveWeapon != null && weaponVisualRenderer != null)
            {
                weaponVisualRenderer.sprite = ActiveWeapon.weaponSprite;
            }
        }

        /// <summary>Clears shots still in flight and readies the weapon, for a run restart.</summary>
        public void ResetWeapon()
        {
            projectilePool.ReturnAll();
            fireTimer = 0f;
        }

        private void Update()
        {
            if (ActiveWeapon == null || (playerHealth != null && playerHealth.IsDead))
            {
                return;
            }

            if (fireTimer > 0f)
            {
                fireTimer -= Time.deltaTime;
            }

            if (fireTimer > 0f)
            {
                return;
            }

            Transform target = FindNearestEnemy();
            if (target == null)
            {
                return;   // stay ready: first enemy to enter range is shot immediately
            }

            Fire(target);
            fireTimer = 1f / Mathf.Max(ActiveWeapon.fireRate * FireRateMultiplier, 0.01f);
        }

        private Transform FindNearestEnemy()
        {
            Vector2 origin = transform.position;
            int count = Physics2D.OverlapCircle(origin, ActiveWeapon.targetingRange, enemyFilter, targetBuffer);

            Transform nearest = null;
            float bestSqrDistance = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                Collider2D candidate = targetBuffer[i];
                float sqrDistance = ((Vector2)candidate.transform.position - origin).sqrMagnitude;
                if (sqrDistance < bestSqrDistance)
                {
                    bestSqrDistance = sqrDistance;
                    nearest = candidate.transform;
                }
            }

            return nearest;
        }

        private void Fire(Transform target)
        {
            Vector3 muzzlePosition = muzzlePoint != null ? muzzlePoint.position : transform.position;
            Vector2 aim = ((Vector2)target.position - (Vector2)muzzlePosition).normalized;
            if (aim.sqrMagnitude < 0.0001f)
            {
                aim = Vector2.right;
            }

            int total = Mathf.Max(1, ActiveWeapon.projectilesPerShot + BonusProjectiles);
            float step = 0f;
            if (total > 1)
            {
                step = ActiveWeapon.spreadAngle > 0f
                    ? ActiveWeapon.spreadAngle / (total - 1)
                    : FallbackSpreadStep;
            }

            float startAngle = -0.5f * step * (total - 1);
            float damage = ActiveWeapon.damage * DamageMultiplier;
            float baseAngle = Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg;

            for (int i = 0; i < total; i++)
            {
                float angle = (baseAngle + startAngle + step * i) * Mathf.Deg2Rad;
                Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

                GameObject instance = projectilePool.Get(muzzlePosition, Quaternion.identity);
                if (instance.TryGetComponent(out Projectile projectile))
                {
                    projectile.Launch(projectilePool, damage, ActiveWeapon.projectileSpeed,
                        ActiveWeapon.projectileLifetime, direction,
                        ActiveWeapon.projectileSprite, ActiveWeapon.projectileColor);
                }
                else
                {
                    projectilePool.Return(instance);
                }
            }

            OnAnyWeaponFired?.Invoke();
        }
    }
}
