using ArenaPulse.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ArenaPulse.UI
{
    /// <summary>
    /// Pause overlay, toggled with Esc, P or gamepad Start. Lives on an always-active object;
    /// only <c>pauseRoot</c> is shown and hidden, following the GameManager's run state.
    /// </summary>
    public class PauseMenu : MonoBehaviour
    {
        [SerializeField] private GameManager gameManager;
        [SerializeField] private GameObject pauseRoot;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button restartButton;
        [SerializeField] private TMP_Text pauseHeaderText;

        private void Awake()
        {
            if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();

            resumeButton.onClick.AddListener(Resume);
            restartButton.onClick.AddListener(Restart);
            LinkNavigation();

            if (pauseHeaderText != null)
            {
                pauseHeaderText.text = "PAUSED";
            }

            pauseRoot.SetActive(false);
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
            Keyboard keyboard = Keyboard.current;
            Gamepad gamepad = Gamepad.current;

            bool pressed = (keyboard != null && (keyboard.escapeKey.wasPressedThisFrame || keyboard.pKey.wasPressedThisFrame))
                           || (gamepad != null && gamepad.startButton.wasPressedThisFrame);

            // GameManager ignores the request while the level-up cards are open or the run is over.
            if (pressed && gameManager != null)
            {
                gameManager.TogglePause();
            }
        }

        private static void PlayClick()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayUiClick();
            }
        }

        private void Resume()
        {
            PlayClick();
            if (gameManager != null)
            {
                gameManager.SetPaused(false);
            }
        }

        private void Restart()
        {
            PlayClick();
            if (gameManager != null)
            {
                gameManager.RestartRun();
            }
        }

        private void HandleRunStateChanged(RunState state)
        {
            EventSystem eventSystem = EventSystem.current;

            if (state == RunState.Paused)
            {
                pauseRoot.SetActive(true);
                if (eventSystem != null)
                {
                    eventSystem.SetSelectedGameObject(null);
                    eventSystem.SetSelectedGameObject(resumeButton.gameObject);
                }

                return;
            }

            if (eventSystem != null)
            {
                GameObject selected = eventSystem.currentSelectedGameObject;
                if (selected == resumeButton.gameObject || selected == restartButton.gameObject)
                {
                    eventSystem.SetSelectedGameObject(null);
                }
            }

            pauseRoot.SetActive(false);
        }

        private void LinkNavigation()
        {
            resumeButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnDown = restartButton
            };
            restartButton.navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = resumeButton
            };
        }
    }
}
