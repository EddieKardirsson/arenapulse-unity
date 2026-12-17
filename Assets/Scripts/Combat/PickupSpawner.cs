using System;
using System.Collections.Generic;
using ArenaPulse.Core;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ArenaPulse.Combat
{
    public class PickupSpawner : MonoBehaviour
    {
        // Two rings, so the boss's gems and coins do not stack on each other.
        private const float BossGemRingRadius = 0.9f;
        private const float BossCoinRingRadius = 0.5f;

        [SerializeField] private GameObject xpGemPrefab;
        [SerializeField] private GameObject coinPrefab;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private int xpGemPrewarm = 100;
        [SerializeField] private int coinPrewarm = 60;
        [SerializeField] private float dropScatter = 0.25f;
        [Tooltip("Drops are clamped to +/- this on X and Y so they never land inside the walls.")]
        [SerializeField] private float dropBounds = 19.2f;

        private GameObjectPool xpGemPool;
        private GameObjectPool coinPool;
        private HashSet<PickupItem> xpGems;
        private HashSet<PickupItem> coins;
        private Func<float> radiusProvider;

        public float MagnetRadiusMultiplier { get; set; } = 1f;

        private void Awake()
        {
            radiusProvider = () => MagnetRadiusMultiplier;   // one delegate, reused for every drop
            xpGems = new HashSet<PickupItem>(xpGemPrewarm);
            coins = new HashSet<PickupItem>(coinPrewarm);

            xpGemPool = new GameObjectPool(xpGemPrefab);
            xpGemPool.Prewarm(xpGemPrewarm);
            coinPool = new GameObjectPool(coinPrefab);
            coinPool.Prewarm(coinPrewarm);
        }

        private void OnEnable()
        {
            EnemyController.OnAnyEnemyDied += HandleEnemyDied;
            BossController.OnBossDefeated += HandleBossDefeated;
        }

        private void OnDisable()
        {
            EnemyController.OnAnyEnemyDied -= HandleEnemyDied;
            BossController.OnBossDefeated -= HandleBossDefeated;
        }

        private void Start()
        {
            if (playerTransform == null)
            {
                GameObject player = GameObject.FindWithTag("Player");
                if (player != null)
                {
                    playerTransform = player.transform;
                }
            }
        }

        /// <summary>Pulls every pickup on the floor to the player.</summary>
        public void AttractAllActive()
        {
            Attract(xpGems);
            Attract(coins);
        }

        /// <summary>Banks every pickup still on the floor, so none is lost when a run is won.</summary>
        public void CollectAllActive()
        {
            CollectAll(xpGems);
            CollectAll(coins);
        }

        /// <summary>Returns every pickup to its pool (run restart).</summary>
        public void ResetPickups()
        {
            ReturnAll(xpGems);
            ReturnAll(coins);
        }

        private void HandleEnemyDied(EnemyController enemy)
        {
            EnemyData data = enemy.Data;
            if (data == null)
            {
                return;
            }

            Vector2 origin = enemy.transform.position;
            Drop(xpGemPool, xpGems, data.xpReward, origin);

            // Rolled for every kill, so the nth kill of a daily run always gets the same number.
            GameManager manager = GameManager.Instance;
            float coinRoll = manager != null ? manager.NextValue(RunStream.Loot) : Random.value;
            if (data.coinReward > 0 && coinRoll <= data.coinDropChance)
            {
                Drop(coinPool, coins, data.coinReward, origin);
            }
        }

        private void HandleBossDefeated(BossController boss)
        {
            Vector2 origin = boss.transform.position;
            DropRing(xpGemPool, xpGems, boss.BonusXpBurstCount, boss.BonusXpPerGem, origin, BossGemRingRadius);
            DropRing(coinPool, coins, boss.BonusCoinBurstCount, boss.BonusCoinsPerPickup, origin,
                BossCoinRingRadius);
        }

        private void DropRing(GameObjectPool pool, HashSet<PickupItem> items, int count, int reward,
            Vector2 origin, float radius)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = i * 2f * Mathf.PI / count;
                Vector2 offset = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
                Place(pool, items, reward, origin + offset);
            }
        }

        private void Drop(GameObjectPool pool, HashSet<PickupItem> items, int reward, Vector2 origin)
        {
            Vector2 scatter = new Vector2(Random.Range(-dropScatter, dropScatter),
                Random.Range(-dropScatter, dropScatter));
            Place(pool, items, reward, origin + scatter);
        }

        private void Place(GameObjectPool pool, HashSet<PickupItem> items, int reward, Vector2 position)
        {
            // Never instantiate mid-wave: with an empty pool, merge into a pickup already on the floor.
            if (pool.AvailableCount == 0)
            {
                foreach (PickupItem existing in items)
                {
                    if (existing.gameObject.activeSelf && !existing.IsCollected)
                    {
                        existing.AddValue(reward);
                        return;
                    }
                }
            }

            position.x = Mathf.Clamp(position.x, -dropBounds, dropBounds);
            position.y = Mathf.Clamp(position.y, -dropBounds, dropBounds);

            GameObject instance = pool.Get(position, Quaternion.identity);
            if (!instance.TryGetComponent(out PickupItem item))
            {
                pool.Return(instance);
                return;
            }

            item.Initialize(reward, playerTransform, pool, radiusProvider);
            items.Add(item);
        }

        private static void Attract(HashSet<PickupItem> items)
        {
            foreach (PickupItem item in items)
            {
                if (item.gameObject.activeSelf)
                {
                    item.Attract();
                }
            }
        }

        private static void CollectAll(HashSet<PickupItem> items)
        {
            foreach (PickupItem item in items)
            {
                if (item.gameObject.activeSelf)
                {
                    item.Collect();
                }
            }
        }

        private static void ReturnAll(HashSet<PickupItem> items)
        {
            foreach (PickupItem item in items)
            {
                if (item.gameObject.activeSelf)
                {
                    item.ReturnToPool();
                }
            }
        }
    }
}
