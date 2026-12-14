using System;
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
    /// Owns the run: state, timer, kill and coin counters, score, pause, victory/defeat and restart.
    /// </summary>
    public class GameManager : MonoBehaviour
    {
        private const int PointsPerKill = 10;
        private const int PointsPerCoin = 25;
        private const float PointsPerSecond = 5f;
        private const int VictoryBonus = 1000;

        [SerializeField] private float defaultRunDuration = 180f;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private PlayerExperience playerExperience;
        [SerializeField] private PlayerController playerController;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private EnemySpawner enemySpawner;
        [SerializeField] private PickupSpawner pickupSpawner;
        [SerializeField] private LevelUpPanel levelUpPanel;

        private PlayerHealth subscribedHealth;
        private GameBridge subscribedBridge;
        private Rigidbody2D playerBody;

        public static GameManager Instance { get; private set; }

        public RunState CurrentState { get; private set; } = RunState.Playing;
        public float TargetDurationSeconds { get; private set; }
        public float ElapsedTimeSeconds { get; private set; }
        public float RemainingTimeSeconds => Mathf.Max(0f, TargetDurationSeconds - ElapsedTimeSeconds);
        public int EnemiesDefeated { get; private set; }
        public int CoinsEarned { get; private set; }
        public int CurrentScore { get; private set; }
        public bool IsRunOver => CurrentState == RunState.Victory || CurrentState == RunState.Defeat;

        public event Action<RunState> OnRunStateChanged;

        /// <summary>Raised with (remainingSeconds, targetDurationSeconds).</summary>
        public event Action<float, float> OnTimerUpdated;

        public event Action<int> OnKillsChanged;
        public event Action<int> OnCoinsChanged;
        public event Action<int> OnScoreChanged;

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

            GameBridge bridge = GameBridge.Instance;
            ApplyDuration(bridge != null ? bridge.CurrentInitPayload : null);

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
                EndRun(true);
                return;
            }

            RecalculateScore();   // the survival part of the score grows with the clock
        }

        /// <summary>Ends the run as won. Public so a later boss encounter can decide when that happens.</summary>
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

        [ContextMenu("Restart Run")]
        public void RestartRun()
        {
            ElapsedTimeSeconds = 0f;
            EnemiesDefeated = 0;
            CoinsEarned = 0;
            CurrentScore = 0;

            ResetPlayerPose();

            // Health first: the panel and experience resets both look at whether the player is dead.
            if (playerHealth != null) playerHealth.ResetHealth();
            if (playerExperience != null) playerExperience.ResetExperience();
            if (levelUpPanel != null) levelUpPanel.ResetUpgrades();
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

            CurrentState = survived ? RunState.Victory : RunState.Defeat;

            if (enemySpawner != null) enemySpawner.SetSpawningEnabled(false);

            // Closing the card modal sets timeScale back to 1, so it has to happen before the freeze.
            if (levelUpPanel != null) levelUpPanel.Dismiss();

            RecalculateScore();
            Time.timeScale = 0f;
            OnRunStateChanged?.Invoke(CurrentState);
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

        private void HandleRunInitialized(InitPayload payload)
        {
            ApplyDuration(payload);
            RestartRun();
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
