using System;
using System.Collections.Generic;
using ArenaPulse.Core;
using ArenaPulse.Player;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ArenaPulse.Combat
{
    [Serializable]
    public class EnemySpawnEntry
    {
        public EnemyData enemyData;
        public GameObject enemyPrefab;
        [Min(1)] public int prewarmCount = 20;
        [Min(0f)] [Tooltip("Weight from 0 to 45s.")] public float earlyWeight;
        [Min(0f)] [Tooltip("Weight from 45 to 110s.")] public float midWeight;
        [Min(0f)] [Tooltip("Weight from 110s onward.")] public float lateWeight;
    }

    public class EnemySpawner : MonoBehaviour
    {
        private const float EarlyPhaseEnd = 45f;
        private const float MidPhaseEnd = 110f;
        private const int SpawnPointAttempts = 16;
        private const float RetryStep = 0.618034f;   // golden ratio: retries spread along the edges

        [SerializeField] private EnemySpawnEntry[] spawnEntries;
        [SerializeField] private Transform playerTransform;
        [SerializeField] private Camera mainCamera;
        [SerializeField] private Vector2 arenaSpawnMin = new Vector2(-18.8f, -18.8f);
        [SerializeField] private Vector2 arenaSpawnMax = new Vector2(18.8f, 18.8f);
        [SerializeField] private float offscreenMargin = 1.5f;
        [SerializeField] private float minDistanceFromPlayer = 7.5f;
        [SerializeField] private float initialSpawnInterval = 1.35f;
        [SerializeField] private float minimumSpawnInterval = 0.38f;
        [SerializeField] private float runDurationSeconds = 180f;
        [SerializeField] private int maxActiveEnemies = 80;

        [Header("Boss")]
        [SerializeField] private GameObject bossPrefab;
        [SerializeField, Range(0.1f, 0.95f)] private float bossSpawnTimeFraction = 0.6667f;
        [SerializeField] private float bossActiveSpawnIntervalMultiplier = 1.6f;

        // Scratch buffers: sized once so spawning never allocates.
        private readonly int[] validSides = new int[4];
        private GameObjectPool[] pools;
        private Dictionary<EnemyController, GameObjectPool> activeEnemies;
        private List<EnemyController> staleEnemies;
        private PlayerHealth playerHealth;
        private float spawnTimer;
        private bool spawningEnabled = true;
        private GameObjectPool bossPool;
        private BossController activeBoss;
        private bool bossSpawnedThisRun;

        public int ActiveEnemyCount => activeEnemies != null ? activeEnemies.Count : 0;
        public float ElapsedTime { get; private set; }

        public float CurrentSpawnInterval => Mathf.Lerp(initialSpawnInterval, minimumSpawnInterval,
            runDurationSeconds > 0f ? ElapsedTime / runDurationSeconds : 1f);

        private void Awake()
        {
            activeEnemies = new Dictionary<EnemyController, GameObjectPool>(maxActiveEnemies);
            staleEnemies = new List<EnemyController>(maxActiveEnemies);

            int count = spawnEntries != null ? spawnEntries.Length : 0;
            pools = new GameObjectPool[count];
            for (int i = 0; i < count; i++)
            {
                if (spawnEntries[i].enemyPrefab == null)
                {
                    continue;
                }

                pools[i] = new GameObjectPool(spawnEntries[i].enemyPrefab);
                pools[i].Prewarm(spawnEntries[i].prewarmCount);
            }

            if (bossPrefab != null)
            {
                // Created up front so the boss is never instantiated mid-wave.
                bossPool = new GameObjectPool(bossPrefab);
                bossPool.Prewarm(1);
            }

            spawnTimer = initialSpawnInterval;
        }

        private void OnEnable()
        {
            // Both are lost, and Awake is not rerun, if scripts reload during Play Mode in the Editor.
            activeEnemies ??= new Dictionary<EnemyController, GameObjectPool>(maxActiveEnemies);
            staleEnemies ??= new List<EnemyController>(maxActiveEnemies);

            EnemyController.OnAnyEnemyDied += HandleEnemyDied;
            PruneStaleEnemies();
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

            if (mainCamera == null)
            {
                mainCamera = Camera.main;
            }

            if (playerTransform != null)
            {
                playerTransform.TryGetComponent(out playerHealth);
            }
        }

        private void Update()
        {
            if (playerTransform == null || mainCamera == null || (playerHealth != null && playerHealth.IsDead))
            {
                return;
            }

            // The run clock keeps going while spawning is disabled (e.g. boss waves).
            ElapsedTime = Mathf.Min(ElapsedTime + Time.deltaTime, runDurationSeconds);

            if (!spawningEnabled)
            {
                return;
            }

            TrySpawnBoss();

            if (spawnTimer > 0f)
            {
                spawnTimer -= Time.deltaTime;
            }

            if (spawnTimer <= 0f && TrySpawn())
            {
                bool bossAlive = activeBoss != null && activeBoss.IsAlive;
                spawnTimer = CurrentSpawnInterval * (bossAlive ? bossActiveSpawnIntervalMultiplier : 1f);
            }
        }

        public void SetSpawningEnabled(bool enabled)
        {
            spawningEnabled = enabled;
        }

        /// <summary>Returns every enemy this spawner owns to its pool and restarts the wave clock.</summary>
        public void ResetSpawner()
        {
            foreach (KeyValuePair<EnemyController, GameObjectPool> pair in activeEnemies)
            {
                if (pair.Key != null)
                {
                    pair.Value.Return(pair.Key.gameObject);
                }
            }

            activeEnemies.Clear();
            bossPool?.ReturnAll();
            activeBoss = null;
            bossSpawnedThisRun = false;
            ElapsedTime = 0f;
            spawnTimer = initialSpawnInterval;
        }

        private void TrySpawnBoss()
        {
            if (bossSpawnedThisRun || bossPool == null)
            {
                return;
            }

            // The run clock belongs to GameManager. This spawner's own clock stops at runDurationSeconds,
            // so it could not reach the threshold of a longer run.
            GameManager manager = GameManager.Instance;
            float elapsed = manager != null ? manager.ElapsedTimeSeconds : ElapsedTime;
            float duration = manager != null ? manager.TargetDurationSeconds : runDurationSeconds;
            if (elapsed < duration * bossSpawnTimeFraction)
            {
                return;
            }

            GameObject instance = bossPool.Get(PickSpawnPoint(RunStream.BossSpawn), Quaternion.identity);
            if (!instance.TryGetComponent(out activeBoss))
            {
                bossPool.Return(instance);
                return;
            }

            bossSpawnedThisRun = true;
            activeBoss.Initialize(playerTransform);
        }

        private bool TrySpawn()
        {
            if (activeEnemies.Count >= maxActiveEnemies)
            {
                return false;
            }

            int index = SelectEntry();
            if (index < 0)
            {
                return false;
            }

            GameObject instance = pools[index].Get(PickSpawnPoint(RunStream.SpawnPoints), Quaternion.identity);
            if (!instance.TryGetComponent(out EnemyController enemy))
            {
                pools[index].Return(instance);
                return false;
            }

            enemy.Initialize(spawnEntries[index].enemyData, playerTransform, pools[index]);
            activeEnemies[enemy] = pools[index];
            return true;
        }

        /// <summary>Weighted pick among entries that still have a pooled instance; -1 if none.</summary>
        private int SelectEntry()
        {
            float total = 0f;
            for (int i = 0; i < pools.Length; i++)
            {
                total += SelectableWeight(i);
            }

            if (total <= 0f)
            {
                return -1;
            }

            float roll = NextValue(RunStream.Enemies) * total;
            int last = -1;
            for (int i = 0; i < pools.Length; i++)
            {
                float weight = SelectableWeight(i);
                if (weight <= 0f)
                {
                    continue;
                }

                last = i;
                roll -= weight;
                if (roll < 0f)
                {
                    return i;
                }
            }

            return last;   // the roll can be exactly 1
        }

        private float SelectableWeight(int index)
        {
            // Exhausted pools are skipped so nothing is instantiated mid-wave.
            EnemySpawnEntry entry = spawnEntries[index];
            if (pools[index] == null || pools[index].AvailableCount == 0 || entry.enemyData == null)
            {
                return 0f;
            }

            if (ElapsedTime < EarlyPhaseEnd)
            {
                return entry.earlyWeight;
            }

            return ElapsedTime < MidPhaseEnd ? entry.midWeight : entry.lateWeight;
        }

        /// <summary>
        /// A point just outside the camera view, inside the arena, and away from the player.
        /// Only view edges whose off-screen line lies inside the arena are used.
        /// Always takes exactly two numbers from the stream, however many attempts are needed.
        /// </summary>
        private Vector2 PickSpawnPoint(RunStream stream)
        {
            float sideRoll = NextValue(stream);
            float alongRoll = NextValue(stream);

            Vector2 view = mainCamera.transform.position;
            float halfHeight = mainCamera.orthographicSize;
            float offsetX = halfHeight * mainCamera.aspect + offscreenMargin;
            float offsetY = halfHeight + offscreenMargin;

            int sideCount = 0;
            if (view.x - offsetX >= arenaSpawnMin.x) validSides[sideCount++] = 0;
            if (view.x + offsetX <= arenaSpawnMax.x) validSides[sideCount++] = 1;
            if (view.y - offsetY >= arenaSpawnMin.y) validSides[sideCount++] = 2;
            if (view.y + offsetY <= arenaSpawnMax.y) validSides[sideCount++] = 3;

            Vector2 player = playerTransform.position;
            float minSqrDistance = minDistanceFromPlayer * minDistanceFromPlayer;

            int firstSide = Mathf.Min((int)(sideRoll * sideCount), sideCount - 1);
            for (int attempt = 0; attempt < SpawnPointAttempts && sideCount > 0; attempt++)
            {
                int side = validSides[(firstSide + attempt) % sideCount];
                float along = Mathf.Repeat(alongRoll + attempt * RetryStep, 1f);
                Vector2 point;
                if (side < 2)
                {
                    point.x = side == 0 ? view.x - offsetX : view.x + offsetX;
                    point.y = Mathf.Clamp(Mathf.Lerp(view.y - offsetY, view.y + offsetY, along),
                        arenaSpawnMin.y, arenaSpawnMax.y);
                }
                else
                {
                    point.x = Mathf.Clamp(Mathf.Lerp(view.x - offsetX, view.x + offsetX, along),
                        arenaSpawnMin.x, arenaSpawnMax.x);
                    point.y = side == 2 ? view.y - offsetY : view.y + offsetY;
                }

                if ((point - player).sqrMagnitude >= minSqrDistance)
                {
                    return point;
                }
            }

            return FarthestPerimeterPoint(player);
        }

        private static float NextValue(RunStream stream)
        {
            GameManager manager = GameManager.Instance;
            return manager != null ? manager.NextValue(stream) : Random.value;
        }

        // Fallback for extreme aspect ratios: the arena corner opposite the player.
        private Vector2 FarthestPerimeterPoint(Vector2 player)
        {
            Vector2 middle = (arenaSpawnMin + arenaSpawnMax) * 0.5f;
            return new Vector2(
                player.x < middle.x ? arenaSpawnMax.x : arenaSpawnMin.x,
                player.y < middle.y ? arenaSpawnMax.y : arenaSpawnMin.y);
        }

        private void HandleEnemyDied(EnemyController enemy)
        {
            // Ignores enemies this spawner did not create (hand-placed test enemies etc.).
            activeEnemies.Remove(enemy);
        }

        // Catches deaths that happened while this component was disabled.
        private void PruneStaleEnemies()
        {
            staleEnemies.Clear();
            foreach (KeyValuePair<EnemyController, GameObjectPool> pair in activeEnemies)
            {
                if (pair.Key == null || pair.Key.IsDead)
                {
                    staleEnemies.Add(pair.Key);
                }
            }

            for (int i = 0; i < staleEnemies.Count; i++)
            {
                activeEnemies.Remove(staleEnemies[i]);
            }
        }
    }
}
