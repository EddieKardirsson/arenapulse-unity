using System;
using System.Collections.Generic;
using ArenaPulse.Bridge;
using ArenaPulse.Combat;
using ArenaPulse.Player;
using ArenaPulse.UI;
using UnityEngine;

namespace ArenaPulse.Core
{
    public enum RunState
    {
        Playing,
        Paused,
        Victory,
        Defeat
    }

    /// <summary>
    /// The independent random streams of a run. Separate, so that how often one system draws (which can
    /// depend on how the player moves) never changes what another one gets.
    /// </summary>
    public enum RunStream
    {
        Enemies,
        SpawnPoints,
        BossSpawn,
        Cards,
        Loot
    }

    /// <summary>
    /// Owns the run: state, timer, kill and coin counters, score, pause, victory/defeat and restart.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        private const int PointsPerKill = 10;
        private const int PointsPerCoin = 25;
        private const float PointsPerSecond = 5f;
        private const int VictoryBonus = 1000;

        private const string FallbackWeaponCode = "weapon_pulse_blaster";

        // One per RunStream, in order. Changing them changes what every daily seed plays like.
        private static readonly uint[] StreamSalts =
        {
            0x1B873593u, 0x7E95761Eu, 0x4CF5AD43u, 0xD6E8FEB8u, 0xA2AA033Bu
        };

        [SerializeField] private float defaultRunDuration = 180f;
        [Tooltip("Time between the boss dying and the victory screen.")]
        [SerializeField] private float bossDefeatVictoryDelay = 1.25f;
        [Tooltip("How long the boss's loot lies still before it is pulled in.")]
        [SerializeField] private float bossLootAttractDelay = 0.35f;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private PlayerExperience playerExperience;
        [SerializeField] private PlayerController playerController;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private EnemySpawner enemySpawner;
        [SerializeField] private PickupSpawner pickupSpawner;
        [SerializeField] private LevelUpPanel levelUpPanel;
        [Tooltip("Every perk the Armory can equip. Matched against InitPayload.equippedPerkCodes.")]
        [SerializeField] private PerkData[] perkCatalog;

        private PlayerHealth subscribedHealth;
        private GameBridge subscribedBridge;
        private Rigidbody2D playerBody;
        private InitPayload activePayload;
        // Results of runs that ended before the web app had sent their session ID.
        private readonly Queue<RunResultPayload> heldResults = new Queue<RunResultPayload>();
        private bool awaitingSessionId;   // the current run was restarted and has no new ID yet
        private string lastSentSessionId;
        private readonly System.Random[] runStreams = new System.Random[StreamSalts.Length];
        private float appliedFireRateBonus;
        private float appliedPickupRadiusBonus;
        private bool bossVictoryPending;
        private bool bossLootAttracted;
        private float bossCelebrationTime;

        public static GameManager Instance { get; private set; }

        public RunState CurrentState { get; private set; } = RunState.Playing;
        public float TargetDurationSeconds { get; private set; }
        public float ElapsedTimeSeconds { get; private set; }
        public float RemainingTimeSeconds => Mathf.Max(0f, TargetDurationSeconds - ElapsedTimeSeconds);
        public int EnemiesDefeated { get; private set; }
        public int CoinsEarned { get; private set; }
        public int CurrentScore { get; private set; }
        public bool IsRunOver => CurrentState == RunState.Victory || CurrentState == RunState.Defeat;
        public RunResultPayload LastRunResult { get; private set; }
        public bool HasRunResult { get; private set; }

        /// <summary>Mode of the run being played (not necessarily of the newest InitPayload).</summary>
        public string RunMode { get; private set; } = GameBridge.StandardMode;

        /// <summary>Daily seed the run being played was built from; 0 if it is not seeded.</summary>
        public int RunSeed { get; private set; }

        public event Action<RunState> OnRunStateChanged;

        /// <summary>Raised with (remainingSeconds, targetDurationSeconds).</summary>
        public event Action<float, float> OnTimerUpdated;

        public event Action<int> OnKillsChanged;
        public event Action<int> OnCoinsChanged;
        public event Action<int> OnScoreChanged;
        public event Action<RunResultPayload> OnRunResultGenerated;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            ResolveReferences();
            TargetDurationSeconds = defaultRunDuration;
        }

        private void OnEnable()
        {
            EnemyController.OnAnyEnemyDied += HandleEnemyDied;
            PickupItem.OnAnyPickupCollected += HandlePickupCollected;
            BossController.OnBossDefeated += HandleBossDefeated;

            if (playerHealth != null)
            {
                playerHealth.OnDied += HandlePlayerDied;
                subscribedHealth = playerHealth;
            }

            TrySubscribeBridge();
        }

        private void OnDisable()
        {
            EnemyController.OnAnyEnemyDied -= HandleEnemyDied;
            PickupItem.OnAnyPickupCollected -= HandlePickupCollected;
            BossController.OnBossDefeated -= HandleBossDefeated;

            if (subscribedHealth != null)
            {
                subscribedHealth.OnDied -= HandlePlayerDied;
                subscribedHealth = null;
            }

            if (subscribedBridge != null)
            {
                subscribedBridge.OnRunInitialized -= HandleRunInitialized;
                subscribedBridge = null;
            }
        }

        private void Start()
        {
            // GameBridge may have awoken after our OnEnable; subscribe now if we missed it.
            TrySubscribeBridge();

            // A payload that arrived before the scene booted is used as it is. One that arrives later
            // (the web app fetches the loadout first) comes through HandleRunInitialized.
            GameBridge bridge = GameBridge.Instance;
            UseInitPayload(bridge != null ? bridge.CurrentInitPayload : null);
            SeedRunStreams();
            ApplyLoadout();

            CurrentState = RunState.Playing;
            Time.timeScale = 1f;
            BroadcastAll();
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
                Time.timeScale = 1f;
            }
        }

        private void Update()
        {
            if (CurrentState != RunState.Playing)
            {
                return;
            }

            ElapsedTimeSeconds = Mathf.Min(ElapsedTimeSeconds + Time.deltaTime, TargetDurationSeconds);
            OnTimerUpdated?.Invoke(RemainingTimeSeconds, TargetDurationSeconds);

            if (ElapsedTimeSeconds >= TargetDurationSeconds)
            {
                TriggerVictory();
                return;
            }

            if (bossVictoryPending)
            {
                UpdateBossCelebration();
                if (IsRunOver)
                {
                    return;
                }
            }

            RecalculateScore();   // the survival part of the score grows with the clock
        }

        /// <summary>Ends the run as won: the clock ran out or the boss is dead.</summary>
        public void TriggerVictory()
        {
            EndRun(true);
        }

        public void SetPaused(bool paused)
        {
            if (IsRunOver || (levelUpPanel != null && levelUpPanel.IsOpen))
            {
                return;
            }

            RunState next = paused ? RunState.Paused : RunState.Playing;
            if (next == CurrentState)
            {
                return;
            }

            CurrentState = next;
            Time.timeScale = paused ? 0f : 1f;
            OnRunStateChanged?.Invoke(CurrentState);
        }

        [ContextMenu("Toggle Pause")]
        public void TogglePause()
        {
            SetPaused(CurrentState == RunState.Playing);
        }

        /// <summary>Gameplay randomness in [minInclusive, maxExclusive). Cosmetics use UnityEngine.Random.</summary>
        public int NextRange(RunStream stream, int minInclusive, int maxExclusive) =>
            Stream(stream).Next(minInclusive, maxExclusive);

        /// <summary>Gameplay randomness between 0 and 1.</summary>
        public float NextValue(RunStream stream) => (float)Stream(stream).NextDouble();

        public float NextFloat(RunStream stream, float min, float max) => Mathf.Lerp(min, max, NextValue(stream));

        private System.Random Stream(RunStream stream)
        {
            if (runStreams[(int)stream] == null)
            {
                SeedRunStreams();   // drawn from before Start, or lost in an Editor script reload
            }

            return runStreams[(int)stream];
        }

        // A daily run with a seed replays the same sequences every time; any other run gets new ones.
        private void SeedRunStreams()
        {
            bool daily = activePayload != null && activePayload.mode == GameBridge.DailyMode;
            RunMode = daily ? GameBridge.DailyMode : GameBridge.StandardMode;
            RunSeed = daily ? activePayload.seed : 0;

            int baseSeed = RunSeed != 0 ? RunSeed : Guid.NewGuid().GetHashCode();
            for (int i = 0; i < runStreams.Length; i++)
            {
                runStreams[i] = new System.Random(MixSeed((uint)baseSeed ^ StreamSalts[i]));
            }

            Debug.Log($"[GameManager] Run RNG: mode={RunMode}, seed={RunSeed}");
        }

        // MurmurHash3 finalizer: neighbouring inputs (consecutive days) give unrelated seeds.
        private static int MixSeed(uint value)
        {
            unchecked
            {
                value ^= value >> 16;
                value *= 0x85EBCA6Bu;
                value ^= value >> 13;
                value *= 0xC2B2AE35u;
                value ^= value >> 16;
                return (int)(value & 0x7FFFFFFFu);
            }
        }

        /// <summary>
        /// Starts over at the player's request. After a finished run the web app is also asked for a new
        /// session ID, which arrives later through InitializeRun.
        /// </summary>
        [ContextMenu("Restart Run")]
        public void RestartRun()
        {
            bool afterFinishedRun = IsRunOver;
            ResetRun();

            if (!afterFinishedRun || GameBridge.Instance == null)
            {
                return;
            }

            // Without a session there is nothing to wait for (standalone Editor play).
            if (activePayload != null && !string.IsNullOrEmpty(activePayload.runSessionId))
            {
                awaitingSessionId = true;
            }

            // Last, because the web app may answer from inside this call.
            GameBridge.Instance.SendRunRestarted();
        }

        private void ResetRun()
        {
            SeedRunStreams();   // before anything can draw, so a daily run replays from the start
            ElapsedTimeSeconds = 0f;
            EnemiesDefeated = 0;
            CoinsEarned = 0;
            CurrentScore = 0;
            LastRunResult = null;
            HasRunResult = false;
            bossVictoryPending = false;
            if (playerHealth != null) playerHealth.IsDamageImmune = false;
            if (levelUpPanel != null) levelUpPanel.IsSuppressed = false;

            ResetPlayerPose();

            // Health first: the panel and experience resets both look at whether the player is dead.
            if (playerHealth != null) playerHealth.ResetHealth();
            if (playerExperience != null) playerExperience.ResetExperience();
            if (levelUpPanel != null) levelUpPanel.ResetUpgrades();

            // The reset above also removed the perk bonuses, so they are applied from scratch.
            appliedFireRateBonus = 0f;
            appliedPickupRadiusBonus = 0f;
            ApplyLoadout();

            if (weaponController != null) weaponController.ResetWeapon();
            if (enemySpawner != null) enemySpawner.ResetSpawner();
            if (pickupSpawner != null) pickupSpawner.ResetPickups();
            if (enemySpawner != null) enemySpawner.SetSpawningEnabled(true);

            CurrentState = RunState.Playing;
            Time.timeScale = 1f;
            BroadcastAll();
        }

        private void EndRun(bool survived)
        {
            if (IsRunOver)
            {
                return;
            }

            // Before the state changes, so the boss loot still in flight counts towards the run.
            if (survived && bossVictoryPending && pickupSpawner != null) pickupSpawner.CollectAllActive();
            bossVictoryPending = false;

            CurrentState = survived ? RunState.Victory : RunState.Defeat;

            if (enemySpawner != null) enemySpawner.SetSpawningEnabled(false);

            // Closing the card modal sets timeScale back to 1, so it has to happen before the freeze.
            if (levelUpPanel != null) levelUpPanel.Dismiss();

            RecalculateScore();
            Time.timeScale = 0f;
            GenerateRunResult(survived);   // ready before the state change opens the summary screen
            OnRunStateChanged?.Invoke(CurrentState);
            DeliverRunResult(LastRunResult);   // last, because the web app may answer from inside this call
        }

        private void GenerateRunResult(bool survived)
        {
            InitPayload init = activePayload;
            WeaponData weapon = weaponController != null ? weaponController.ActiveWeapon : null;

            LastRunResult = new RunResultPayload
            {
                runSessionId = init != null && !string.IsNullOrEmpty(init.runSessionId)
                    ? init.runSessionId
                    : Guid.NewGuid().ToString(),
                survived = survived,
                durationSeconds = Mathf.Max(1, Mathf.FloorToInt(ElapsedTimeSeconds)),
                enemiesDefeated = EnemiesDefeated,
                coinsEarned = CoinsEarned,
                score = CurrentScore,
                finalLevel = playerExperience != null ? playerExperience.CurrentLevel : 1,
                weaponUsedCode = WeaponCodeUsed(weapon, init),
                completedAtUtc = DateTime.UtcNow.ToString("O")
            };

            HasRunResult = true;
            OnRunResultGenerated?.Invoke(LastRunResult);
        }

        // A run still waiting for its session ID would be rejected as a duplicate of the previous one.
        private void DeliverRunResult(RunResultPayload result)
        {
            if (!awaitingSessionId)
            {
                SendRunResult(result);
                return;
            }

            awaitingSessionId = false;   // the held result now carries this wait
            result.runSessionId = string.Empty;
            heldResults.Enqueue(result);
        }

        private void SendRunResult(RunResultPayload result)
        {
            lastSentSessionId = result.runSessionId;
            if (GameBridge.Instance != null)
            {
                GameBridge.Instance.SendRunCompleted(result);
            }
        }

        private void HandleBossDefeated(BossController boss)
        {
            if (IsRunOver || bossVictoryPending)
            {
                return;
            }

            EnemiesDefeated++;
            OnKillsChanged?.Invoke(EnemiesDefeated);
            RecalculateScore();

            bossVictoryPending = true;
            bossLootAttracted = false;
            bossCelebrationTime = 0f;

            // The fight is won: nothing may now kill the player or interrupt with upgrade cards.
            if (enemySpawner != null) enemySpawner.SetSpawningEnabled(false);
            if (playerHealth != null) playerHealth.IsDamageImmune = true;
            if (levelUpPanel != null) levelUpPanel.IsSuppressed = true;
        }

        // Attraction waits for Update, by which time the loot exists whichever handler ran first.
        private void UpdateBossCelebration()
        {
            bossCelebrationTime += Time.deltaTime;

            if (!bossLootAttracted && bossCelebrationTime >= bossLootAttractDelay)
            {
                bossLootAttracted = true;
                if (pickupSpawner != null) pickupSpawner.AttractAllActive();
            }

            if (bossCelebrationTime >= bossDefeatVictoryDelay)
            {
                TriggerVictory();
            }
        }

        private void RecalculateScore()
        {
            int score = EnemiesDefeated * PointsPerKill
                        + CoinsEarned * PointsPerCoin
                        + Mathf.FloorToInt(ElapsedTimeSeconds * PointsPerSecond)
                        + (CurrentState == RunState.Victory ? VictoryBonus : 0);

            if (score != CurrentScore)
            {
                CurrentScore = score;
                OnScoreChanged?.Invoke(CurrentScore);
            }
        }

        private void BroadcastAll()
        {
            OnTimerUpdated?.Invoke(RemainingTimeSeconds, TargetDurationSeconds);
            OnKillsChanged?.Invoke(EnemiesDefeated);
            OnCoinsChanged?.Invoke(CoinsEarned);
            OnScoreChanged?.Invoke(CurrentScore);
            OnRunStateChanged?.Invoke(CurrentState);
        }

        private void ResolveReferences()
        {
            if (playerHealth == null) playerHealth = FindFirstObjectByType<PlayerHealth>();
            if (playerExperience == null) playerExperience = FindFirstObjectByType<PlayerExperience>();
            if (playerController == null) playerController = FindFirstObjectByType<PlayerController>();
            if (weaponController == null) weaponController = FindFirstObjectByType<WeaponController>();
            if (enemySpawner == null) enemySpawner = FindFirstObjectByType<EnemySpawner>();
            if (pickupSpawner == null) pickupSpawner = FindFirstObjectByType<PickupSpawner>();
            if (levelUpPanel == null) levelUpPanel = FindFirstObjectByType<LevelUpPanel>();

            if (playerController != null)
            {
                playerController.TryGetComponent(out playerBody);
            }
        }

        private void ResetPlayerPose()
        {
            if (playerController == null)
            {
                return;
            }

            if (playerBody != null)
            {
                playerBody.linearVelocity = Vector2.zero;
                playerBody.angularVelocity = 0f;
                playerBody.position = Vector2.zero;
                playerBody.rotation = 0f;
            }

            // The transform too: physics does not run while time is frozen after a finished run.
            playerController.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        private void TrySubscribeBridge()
        {
            GameBridge bridge = GameBridge.Instance;
            if (bridge == null || subscribedBridge == bridge)
            {
                return;
            }

            bridge.OnRunInitialized += HandleRunInitialized;
            subscribedBridge = bridge;
        }

        private void ApplyDuration(InitPayload payload)
        {
            TargetDurationSeconds = payload != null && payload.targetDurationSeconds > 0
                ? payload.targetDurationSeconds
                : defaultRunDuration;
        }

        private void UseInitPayload(InitPayload payload)
        {
            activePayload = payload;
            ApplyDuration(payload);
            ReportUnknownPerks(payload);
        }

        /// <summary>
        /// Equips the payload's weapon and brings the perk bonuses up to date. Safe to call any number of
        /// times: it only adds the difference to what an earlier call applied.
        /// </summary>
        private void ApplyLoadout()
        {
            if (weaponController != null)
            {
                weaponController.EquipWeaponByCode(activePayload != null ? activePayload.equippedWeaponCode : null);
            }

            float fireRateBonus = 0f;
            float pickupRadiusBonus = 0f;
            if (perkCatalog != null)
            {
                for (int i = 0; i < perkCatalog.Length; i++)
                {
                    PerkData perk = perkCatalog[i];
                    if (perk != null && IsPerkEquipped(activePayload, perk.perkCode))
                    {
                        fireRateBonus += perk.fireRateBonus;
                        pickupRadiusBonus += perk.pickupRadiusBonus;
                    }
                }
            }

            if (weaponController != null)
            {
                weaponController.FireRateMultiplier += fireRateBonus - appliedFireRateBonus;
            }

            if (pickupSpawner != null)
            {
                pickupSpawner.MagnetRadiusMultiplier += pickupRadiusBonus - appliedPickupRadiusBonus;
            }

            appliedFireRateBonus = fireRateBonus;
            appliedPickupRadiusBonus = pickupRadiusBonus;
        }

        private static bool IsPerkEquipped(InitPayload payload, string perkCode)
        {
            string[] codes = payload != null ? payload.equippedPerkCodes : null;
            if (codes == null || string.IsNullOrEmpty(perkCode))
            {
                return false;
            }

            for (int i = 0; i < codes.Length; i++)
            {
                if (codes[i] == perkCode)
                {
                    return true;
                }
            }

            return false;
        }

        // Tells the developer when the web app equips a perk this build has no data for.
        private void ReportUnknownPerks(InitPayload payload)
        {
            string[] codes = payload != null ? payload.equippedPerkCodes : null;
            if (codes == null)
            {
                return;
            }

            for (int i = 0; i < codes.Length; i++)
            {
                bool known = false;
                for (int j = 0; perkCatalog != null && j < perkCatalog.Length && !known; j++)
                {
                    known = perkCatalog[j] != null && perkCatalog[j].perkCode == codes[i];
                }

                if (!known)
                {
                    Debug.LogWarning($"[GameManager] No PerkData for equipped perk '{codes[i]}'; it has no effect.");
                }
            }
        }

        private static string WeaponCodeUsed(WeaponData weapon, InitPayload payload)
        {
            if (weapon != null && !string.IsNullOrEmpty(weapon.weaponCode))
            {
                return weapon.weaponCode;   // what was really equipped, even if the payload code was unknown
            }

            return payload != null && !string.IsNullOrEmpty(payload.equippedWeaponCode)
                ? payload.equippedWeaponCode
                : FallbackWeaponCode;
        }

        private void HandleRunInitialized(InitPayload payload)
        {
            if (awaitingSessionId || heldResults.Count > 0)
            {
                AcceptSessionId(payload);
                return;
            }

            UseInitPayload(payload);
            ResetRun();   // a new loadout means a new run; the reset applies it
        }

        // The answer to NotifyRunRestarted. The player is already playing, so nothing is reset.
        private void AcceptSessionId(InitPayload payload)
        {
            UseInitPayload(payload);
            ApplyLoadout();
            OnTimerUpdated?.Invoke(RemainingTimeSeconds, TargetDurationSeconds);

            string sessionId = payload != null ? payload.runSessionId : null;
            if (string.IsNullOrEmpty(sessionId) || sessionId == lastSentSessionId)
            {
                return;   // not a new ID, so keep waiting
            }

            // Each ID is used once: the oldest unsent result first, otherwise the run being played.
            if (heldResults.Count > 0)
            {
                RunResultPayload held = heldResults.Dequeue();
                held.runSessionId = sessionId;
                SendRunResult(held);
            }
            else
            {
                awaitingSessionId = false;
            }
        }

        private void HandleEnemyDied(EnemyController enemy)
        {
            if (IsRunOver)
            {
                return;
            }

            EnemiesDefeated++;
            OnKillsChanged?.Invoke(EnemiesDefeated);
            RecalculateScore();
        }

        private void HandlePickupCollected(PickupType pickupType, int amount)
        {
            if (IsRunOver || pickupType != PickupType.Coin)
            {
                return;
            }

            CoinsEarned += amount;
            OnCoinsChanged?.Invoke(CoinsEarned);
            RecalculateScore();
        }

        private void HandlePlayerDied()
        {
            EndRun(false);
        }
    }
}
