using ArenaPulse.Bridge;
using ArenaPulse.Combat;
using ArenaPulse.Core;
using ArenaPulse.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ArenaPulse.UI
{
    /// <summary>
    /// The in-run HUD: health, XP and level, countdown, kill and coin counters, pilot name, pause button
    /// the sound mute button (also the M key) and the boss health bar.
    /// Text is only rewritten when a displayed number changes, using TMP's allocation-free numeric SetText.
    /// </summary>
    public class HudController : MonoBehaviour
    {
        private const string FallbackPilotName = "PILOT";
        private const float LowHealthFraction = 0.3f;
        private const int FinalSecondsWarning = 15;

        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private PlayerExperience playerExperience;
        [SerializeField] private GameManager gameManager;

        [Header("Health")]
        [SerializeField] private Image hpFillImage;
        [SerializeField] private TMP_Text hpValueText;
        [SerializeField] private Color healthyColor = new Color32(0x34, 0xD3, 0x99, 0xFF);
        [SerializeField] private Color lowHealthColor = new Color32(0xFB, 0x71, 0x85, 0xFF);

        [Header("Experience")]
        [SerializeField] private Image xpFillImage;
        [SerializeField] private TMP_Text levelBadgeText;
        [SerializeField] private TMP_Text xpValueText;

        [Header("Timer")]
        [SerializeField] private TMP_Text timerText;
        [SerializeField] private Color timerColor = Color.white;
        [SerializeField] private Color timerWarningColor = new Color32(0xFB, 0xBF, 0x24, 0xFF);

        [Header("Counters and pause")]
        [SerializeField] private TMP_Text killsText;
        [SerializeField] private TMP_Text coinsText;
        [SerializeField] private TMP_Text pilotNameText;
        [SerializeField] private Button pauseButton;
        [SerializeField] private Image pauseIcon;
        [SerializeField] private Sprite pauseSprite;
        [SerializeField] private Sprite resumeSprite;

        [Header("Sound")]
        [SerializeField] private Button muteButton;
        [SerializeField] private Image muteIcon;
        [SerializeField] private Sprite audioOnSprite;
        [SerializeField] private Sprite audioOffSprite;

        [Header("Boss")]
        [SerializeField] private GameObject bossHealthRoot;
        [SerializeField] private Image bossHpFillImage;
        [SerializeField] private TMP_Text bossNameText;
        [SerializeField] private TMP_Text bossHpValueText;

        private GameBridge subscribedBridge;
        private BossController trackedBoss;
        private bool started;

        private int lastDisplayedSeconds;
        private int lastHpInt;
        private int lastMaxHpInt;
        private int lastXp;
        private int lastXpToNext;
        private int lastLevel;
        private int lastKills;
        private int lastCoins;
        private int lastBossHp;
        private int lastBossMaxHp;

        private void Awake()
        {
            if (playerHealth == null) playerHealth = FindFirstObjectByType<PlayerHealth>();
            if (playerExperience == null) playerExperience = FindFirstObjectByType<PlayerExperience>();
            if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();

            if (pauseButton != null)
            {
                pauseButton.onClick.AddListener(HandlePauseClicked);
            }

            if (muteButton != null)
            {
                muteButton.onClick.AddListener(HandleMuteClicked);
            }
        }

        // The HUD stays active under every menu, so M works there too.
        private void Update()
        {
            Keyboard keyboard = Keyboard.current;
            AudioManager audioManager = AudioManager.Instance;
            if (keyboard != null && audioManager != null && keyboard.mKey.wasPressedThisFrame)
            {
                audioManager.ToggleMute();
            }
        }

        private void OnEnable()
        {
            if (playerHealth != null) playerHealth.OnHealthChanged += HandleHealthChanged;
            if (playerExperience != null) playerExperience.OnXpChanged += HandleXpChanged;

            if (gameManager != null)
            {
                gameManager.OnTimerUpdated += HandleTimerUpdated;
                gameManager.OnKillsChanged += HandleKillsChanged;
                gameManager.OnCoinsChanged += HandleCoinsChanged;
                gameManager.OnRunStateChanged += HandleRunStateChanged;
            }

            AudioManager.OnMuteChanged += HandleMuteChanged;
            BossController.OnBossSpawned += HandleBossSpawned;
            BossController.OnBossHealthChanged += HandleBossHealthChanged;
            BossController.OnBossDefeated += HandleBossDefeated;

            TrySubscribeBridge();

            // Catches up on anything that changed while the HUD was disabled.
            if (started)
            {
                RefreshAll();
            }
        }

        private void OnDisable()
        {
            if (playerHealth != null) playerHealth.OnHealthChanged -= HandleHealthChanged;
            if (playerExperience != null) playerExperience.OnXpChanged -= HandleXpChanged;

            if (gameManager != null)
            {
                gameManager.OnTimerUpdated -= HandleTimerUpdated;
                gameManager.OnKillsChanged -= HandleKillsChanged;
                gameManager.OnCoinsChanged -= HandleCoinsChanged;
                gameManager.OnRunStateChanged -= HandleRunStateChanged;
            }

            AudioManager.OnMuteChanged -= HandleMuteChanged;
            BossController.OnBossSpawned -= HandleBossSpawned;
            BossController.OnBossHealthChanged -= HandleBossHealthChanged;
            BossController.OnBossDefeated -= HandleBossDefeated;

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
            started = true;
            RefreshAll();
        }

        private void RefreshAll()
        {
            lastDisplayedSeconds = lastHpInt = lastMaxHpInt = lastXp = -1;
            lastXpToNext = lastLevel = lastKills = lastCoins = -1;

            if (playerHealth != null)
            {
                HandleHealthChanged(playerHealth.CurrentHealth, playerHealth.MaxHealth);
            }

            if (playerExperience != null)
            {
                HandleXpChanged(playerExperience.CurrentXp, playerExperience.XpToNextLevel,
                    playerExperience.CurrentLevel);
            }

            if (gameManager != null)
            {
                HandleTimerUpdated(gameManager.RemainingTimeSeconds, gameManager.TargetDurationSeconds);
                HandleKillsChanged(gameManager.EnemiesDefeated);
                HandleCoinsChanged(gameManager.CoinsEarned);
                HandleRunStateChanged(gameManager.CurrentState);
            }

            GameBridge bridge = GameBridge.Instance;
            ShowPilotName(bridge != null ? bridge.CurrentInitPayload : null);
            HandleMuteChanged(AudioManager.Instance != null && AudioManager.Instance.IsMuted);
        }

        private void HandleHealthChanged(float current, float max)
        {
            float fraction = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            hpFillImage.fillAmount = fraction;
            hpFillImage.color = fraction <= LowHealthFraction ? lowHealthColor : healthyColor;

            // Rounded up, so a sliver of health never reads as 0.
            int hp = Mathf.CeilToInt(current);
            int maxHp = Mathf.CeilToInt(max);
            if (hp != lastHpInt || maxHp != lastMaxHpInt)
            {
                lastHpInt = hp;
                lastMaxHpInt = maxHp;
                hpValueText.SetText("{0} / {1}", hp, maxHp);
            }
        }

        private void HandleXpChanged(int xp, int xpToNext, int level)
        {
            xpFillImage.fillAmount = xpToNext > 0 ? Mathf.Clamp01((float)xp / xpToNext) : 0f;

            if (xp != lastXp || xpToNext != lastXpToNext)
            {
                lastXp = xp;
                lastXpToNext = xpToNext;
                xpValueText.SetText("{0} / {1}", xp, xpToNext);
            }

            if (level != lastLevel)
            {
                lastLevel = level;
                levelBadgeText.SetText("LVL {0}", level);
            }
        }

        private void HandleTimerUpdated(float remaining, float target)
        {
            // Rounded up, so 00:00 only shows when the time is really gone.
            int seconds = Mathf.CeilToInt(remaining);
            if (seconds == lastDisplayedSeconds)
            {
                return;
            }

            lastDisplayedSeconds = seconds;
            timerText.SetText("{0:00}:{1:00}", seconds / 60, seconds % 60);
            timerText.color = seconds <= FinalSecondsWarning ? timerWarningColor : timerColor;
        }

        private void HandleKillsChanged(int kills)
        {
            if (kills != lastKills)
            {
                lastKills = kills;
                killsText.SetText("{0}", kills);
            }
        }

        private void HandleCoinsChanged(int coins)
        {
            if (coins != lastCoins)
            {
                lastCoins = coins;
                coinsText.SetText("{0}", coins);
            }
        }

        private void HandleRunStateChanged(RunState state)
        {
            if (pauseIcon != null)
            {
                pauseIcon.sprite = state == RunState.Paused ? resumeSprite : pauseSprite;
            }

            if (pauseButton != null)
            {
                pauseButton.interactable = state == RunState.Playing || state == RunState.Paused;
            }

            // Playing is also what resuming from pause raises, so only hide if the boss really is gone.
            // A restart has already returned it to its pool by the time this runs.
            if (state == RunState.Playing && (trackedBoss == null || !trackedBoss.isActiveAndEnabled))
            {
                HideBossHealth();
            }
        }

        private void HandleBossSpawned(BossController boss)
        {
            trackedBoss = boss;
            lastBossHp = lastBossMaxHp = -1;

            if (bossNameText != null)
            {
                bossNameText.text = boss.BossDisplayName;
            }

            HandleBossHealthChanged(boss.CurrentHealth, boss.MaxHealth);

            if (bossHealthRoot != null)
            {
                bossHealthRoot.SetActive(true);
            }
        }

        private void HandleBossHealthChanged(float current, float max)
        {
            if (bossHpFillImage != null)
            {
                bossHpFillImage.fillAmount = max > 0f ? Mathf.Clamp01(current / max) : 0f;
            }

            int hp = Mathf.CeilToInt(current);
            int maxHp = Mathf.CeilToInt(max);
            if (bossHpValueText != null && (hp != lastBossHp || maxHp != lastBossMaxHp))
            {
                lastBossHp = hp;
                lastBossMaxHp = maxHp;
                bossHpValueText.SetText("{0} / {1}", hp, maxHp);
            }
        }

        private void HandleBossDefeated(BossController boss)
        {
            HideBossHealth();
        }

        private void HideBossHealth()
        {
            trackedBoss = null;
            if (bossHealthRoot != null)
            {
                bossHealthRoot.SetActive(false);
            }
        }

        private void HandlePauseClicked()
        {
            if (gameManager != null)
            {
                gameManager.TogglePause();
            }

            PlayClick();
            ClearSelection();
        }

        private void HandleMuteClicked()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.ToggleMute();
            }

            PlayClick();   // silent when the click was the one that muted
            ClearSelection();
        }

        private void HandleMuteChanged(bool muted)
        {
            if (muteIcon != null)
            {
                muteIcon.sprite = muted ? audioOffSprite : audioOnSprite;
            }
        }

        private static void PlayClick()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayUiClick();
            }
        }

        // A clicked button stays selected, which would let Enter or gamepad A press it again.
        private static void ClearSelection()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem != null)
            {
                eventSystem.SetSelectedGameObject(null);
            }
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

        private void HandleRunInitialized(InitPayload payload)
        {
            ShowPilotName(payload);
        }

        private void ShowPilotName(InitPayload payload)
        {
            if (pilotNameText == null)
            {
                return;
            }

            string displayName = payload != null ? payload.displayName : null;
            pilotNameText.text = string.IsNullOrWhiteSpace(displayName) ? FallbackPilotName : displayName;
        }
    }
}
