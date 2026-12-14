using System;
using System.Collections.Generic;
using ArenaPulse.Core;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ArenaPulse.Combat
{
    public class PickupSpawner : MonoBehaviour
    {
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
        }

        private void OnDisable()
        {
            EnemyController.OnAnyEnemyDied -= HandleEnemyDied;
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

            if (data.coinReward > 0 && Random.value <= data.coinDropChance)
            {
                Drop(coinPool, coins, data.coinReward, origin);
            }
        }

        private void Drop(GameObjectPool pool, HashSet<PickupItem> items, int reward, Vector2 origin)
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

            Vector2 position = origin;
            position.x = Mathf.Clamp(position.x + Random.Range(-dropScatter, dropScatter), -dropBounds, dropBounds);
            position.y = Mathf.Clamp(position.y + Random.Range(-dropScatter, dropScatter), -dropBounds, dropBounds);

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
