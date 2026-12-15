using ArenaPulse.Core;
using ArenaPulse.Player;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ArenaPulse.UI
{
    /// <summary>
    /// Post-run Victory / Defeat screen. Lives on an always-active object; only <c>summaryRoot</c> is shown.
    /// Play Again stays locked briefly so a press made at the moment of death cannot skip the results.
    /// </summary>
    public class RunSummaryPanel : MonoBehaviour
    {
        private const float InputDelaySeconds = 0.5f;

        [SerializeField] private GameManager gameManager;
        [SerializeField] private PlayerExperience playerExperience;
        [SerializeField] private GameObject summaryRoot;
        [SerializeField] private TMP_Text outcomeTitleText;
        [SerializeField] private TMP_Text outcomeSubtitleText;
        [SerializeField] private TMP_Text survivalTimeText;
        [SerializeField] private TMP_Text killsText;
        [SerializeField] private TMP_Text coinsEarnedText;
        [SerializeField] private TMP_Text finalLevelText;
        [SerializeField] private TMP_Text finalScoreText;
        [SerializeField] private Button playAgainButton;
        [SerializeField] private Color victoryColor = new Color32(0x22, 0xD3, 0xEE, 0xFF);
        [SerializeField] private Color defeatColor = new Color32(0xFB, 0x71, 0x85, 0xFF);

        private float unlockTime;

        private void Awake()
        {
            if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
            if (playerExperience == null) playerExperience = FindFirstObjectByType<PlayerExperience>();

            playAgainButton.onClick.AddListener(PlayAgain);
            playAgainButton.navigation = new Navigation { mode = Navigation.Mode.None };
            summaryRoot.SetActive(false);
        }

        private void OnEnable()
        {
            if (gameManager != null)
            {
                gameManager.OnRunStateChanged += HandleRunStateChanged;
            }
        }

        private void OnDisable()
        {
            if (gameManager != null)
            {
                gameManager.OnRunStateChanged -= HandleRunStateChanged;
            }
        }

        private void Start()
        {
            if (gameManager != null)
            {
                HandleRunStateChanged(gameManager.CurrentState);
            }
        }

        private void Update()
        {
            // Unscaled: time is frozen while this screen is up.
            if (summaryRoot.activeSelf && !playAgainButton.interactable && Time.unscaledTime >= unlockTime)
            {
                playAgainButton.interactable = true;
            }
        }

        private void PlayAgain()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayUiClick();
            }

            if (gameManager != null)
            {
                gameManager.RestartRun();
            }
        }

        private void HandleRunStateChanged(RunState state)
        {
            if (state == RunState.Victory || state == RunState.Defeat)
            {
                Show(state == RunState.Victory);
            }
            else
            {
                Hide();
            }
        }

        private void Show(bool victory)
        {
            outcomeTitleText.text = victory ? "VICTORY!" : "DEFEAT";
            outcomeTitleText.color = victory ? victoryColor : defeatColor;
            outcomeSubtitleText.text = victory ? "ARENA SURVIVED" : "SYSTEMS OFFLINE";

            int seconds = Mathf.FloorToInt(gameManager.ElapsedTimeSeconds);
            survivalTimeText.SetText("{0:00}:{1:00}", seconds / 60, seconds % 60);
            killsText.SetText("{0}", gameManager.EnemiesDefeated);
            coinsEarnedText.SetText("{0}", gameManager.CoinsEarned);
            finalLevelText.SetText("{0}", playerExperience != null ? playerExperience.CurrentLevel : 1);
            finalScoreText.SetText("{0}", gameManager.CurrentScore);

            // Locked, but already focused: Enter, A and clicks start working when it unlocks.
            playAgainButton.interactable = false;
            unlockTime = Time.unscaledTime + InputDelaySeconds;
            summaryRoot.SetActive(true);

            EventSystem eventSystem = EventSystem.current;
            if (eventSystem != null)
            {
                eventSystem.SetSelectedGameObject(null);
                eventSystem.SetSelectedGameObject(playAgainButton.gameObject);
            }
        }

        private void Hide()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem != null && eventSystem.currentSelectedGameObject == playAgainButton.gameObject)
            {
                eventSystem.SetSelectedGameObject(null);
            }

            summaryRoot.SetActive(false);
        }
    }
}
