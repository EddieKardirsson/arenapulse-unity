using System;
using System.Collections.Generic;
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
    [Serializable]
    public class UpgradeCard
    {
        public Button button;
        public Image icon;
        public TMP_Text nameText;
        public TMP_Text descriptionText;
        public TMP_Text rankText;
    }

    /// <summary>
    /// Pauses the run on level-up and offers a choice of up to three upgrades. Levels gained together are
    /// queued and presented one at a time. Cards work with mouse, keys 1-3, and arrow/gamepad navigation.
    /// Lives on an always-active object; only <c>modalRoot</c> is shown and hidden.
    /// </summary>
    public class LevelUpPanel : MonoBehaviour
    {
        [SerializeField] private PlayerExperience playerExperience;
        [SerializeField] private WeaponController weaponController;
        [SerializeField] private PlayerController playerController;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private PickupSpawner pickupSpawner;
        [SerializeField] private UpgradeData[] upgrades;
        [SerializeField] private GameObject modalRoot;
        [SerializeField] private TMP_Text subtitleText;
        [SerializeField] private UpgradeCard[] cards;

        private readonly Queue<int> pendingLevels = new Queue<int>();
        private readonly Dictionary<UpgradeData, int> stacks = new Dictionary<UpgradeData, int>();
        private readonly List<UpgradeData> eligible = new List<UpgradeData>();
        private readonly List<UpgradeData> options = new List<UpgradeData>();
        private int lastSelectionFrame = -1;
        private bool isSuppressed;

        public bool IsOpen { get; private set; }

        /// <summary>While set, levels are still gained but no cards are offered.</summary>
        public bool IsSuppressed
        {
            get => isSuppressed;
            set
            {
                isSuppressed = value;

                // Only when open: closing the modal also sets timeScale back to 1.
                if (value && IsOpen)
                {
                    Dismiss();
                }
            }
        }

        public int PendingLevelCount => pendingLevels.Count;
        public int OptionCount => options.Count;

        public UpgradeData GetOption(int index) => index >= 0 && index < options.Count ? options[index] : null;

        public int GetStacks(UpgradeData upgrade) =>
            upgrade != null && stacks.TryGetValue(upgrade, out int count) ? count : 0;

        private void Awake()
        {
            for (int i = 0; i < cards.Length; i++)
            {
                int index = i;
                cards[i].button.onClick.AddListener(() => SelectOption(index));
            }

            modalRoot.SetActive(false);
        }

        private void OnEnable()
        {
            if (playerExperience != null)
            {
                playerExperience.OnLevelUp += HandleLevelUp;
            }
        }

        private void OnDisable()
        {
            if (playerExperience != null)
            {
                playerExperience.OnLevelUp -= HandleLevelUp;
            }

            pendingLevels.Clear();
            CloseModal();
        }

        private void OnDestroy()
        {
            Time.timeScale = 1f;
        }

        private void Update()
        {
            if (!IsOpen)
            {
                return;
            }

            Keyboard keyboard = Keyboard.current;
            if (keyboard == null)
            {
                return;
            }

            if (keyboard.digit1Key.wasPressedThisFrame) SelectOption(0);
            else if (keyboard.digit2Key.wasPressedThisFrame) SelectOption(1);
            else if (keyboard.digit3Key.wasPressedThisFrame) SelectOption(2);
        }

        public void SelectOption(int index)
        {
            // One pick per frame, so a key and a submit arriving together cannot consume two levels.
            if (!IsOpen || index < 0 || index >= options.Count || lastSelectionFrame == Time.frameCount)
            {
                return;
            }

            lastSelectionFrame = Time.frameCount;
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.PlayUiClick();   // here, so keys 1-3 click too
            }

            UpgradeData chosen = options[index];
            stacks[chosen] = GetStacks(chosen) + 1;
            Apply(chosen);

            if (pendingLevels.Count > 0)
            {
                PresentNext();
            }
            else
            {
                CloseModal();
            }
        }

        /// <summary>Drops any queued level-ups and closes the modal, keeping the upgrades already picked.</summary>
        public void Dismiss()
        {
            pendingLevels.Clear();
            CloseModal();
        }

        /// <summary>Forgets every picked upgrade and restores the base stats, for a run restart.</summary>
        public void ResetUpgrades()
        {
            isSuppressed = false;
            pendingLevels.Clear();
            stacks.Clear();
            CloseModal();

            if (weaponController != null)
            {
                weaponController.DamageMultiplier = 1f;
                weaponController.FireRateMultiplier = 1f;
                weaponController.BonusProjectiles = 0;
            }

            if (playerController != null)
            {
                playerController.MoveSpeedMultiplier = 1f;
            }

            if (playerHealth != null)
            {
                playerHealth.ResetMaxHealth();
            }

            if (pickupSpawner != null)
            {
                pickupSpawner.MagnetRadiusMultiplier = 1f;
            }
        }

        private void HandleLevelUp(int newLevel)
        {
            if (isSuppressed)
            {
                return;
            }

            pendingLevels.Enqueue(newLevel);
            if (!IsOpen)
            {
                PresentNext();
            }
        }

        private void PresentNext()
        {
            bool runOver = GameManager.Instance != null && GameManager.Instance.IsRunOver;
            if (runOver)
            {
                // No CloseModal here: it would unfreeze the finished run.
                pendingLevels.Clear();
                return;
            }

            if (pendingLevels.Count == 0 || (playerHealth != null && playerHealth.IsDead))
            {
                pendingLevels.Clear();
                CloseModal();
                return;
            }

            int level = pendingLevels.Dequeue();
            PickOptions();
            if (options.Count == 0)
            {
                // Everything is maxed out: nothing to choose.
                pendingLevels.Clear();
                CloseModal();
                return;
            }

            IsOpen = true;
            Time.timeScale = 0f;
            subtitleText.text = $"LEVEL {level} - CHOOSE AN UPGRADE";
            modalRoot.SetActive(true);

            for (int i = 0; i < cards.Length; i++)
            {
                bool used = i < options.Count;
                cards[i].button.gameObject.SetActive(used);
                if (used)
                {
                    Show(cards[i], options[i]);
                }
            }

            LinkNavigation();
            SelectFirstCard();
        }

        private void PickOptions()
        {
            eligible.Clear();
            for (int i = 0; i < upgrades.Length; i++)
            {
                UpgradeData upgrade = upgrades[i];
                if (upgrade != null && !eligible.Contains(upgrade)
                    && (upgrade.maxStacks <= 0 || GetStacks(upgrade) < upgrade.maxStacks))
                {
                    eligible.Add(upgrade);
                }
            }

            options.Clear();
            GameManager manager = GameManager.Instance;
            while (options.Count < cards.Length && eligible.Count > 0)
            {
                int pick = manager != null
                    ? manager.NextRange(RunStream.Cards, 0, eligible.Count)
                    : UnityEngine.Random.Range(0, eligible.Count);
                options.Add(eligible[pick]);
                eligible.RemoveAt(pick);
            }
        }

        private void Show(UpgradeCard card, UpgradeData upgrade)
        {
            card.icon.sprite = upgrade.icon;
            card.icon.color = upgrade.accentColor;
            card.nameText.text = upgrade.displayName;
            card.descriptionText.text = upgrade.description;

            int owned = GetStacks(upgrade);
            card.rankText.text = owned == 0 ? "NEW" : $"RANK {owned + 1}";
            card.rankText.color = upgrade.accentColor;

            // The button tints the card's border: accent when selected, half-way there when hovered.
            ColorBlock colors = card.button.colors;
            colors.selectedColor = upgrade.accentColor;
            colors.highlightedColor = Color.Lerp(colors.normalColor, upgrade.accentColor, 0.55f);
            card.button.colors = colors;
        }

        private void LinkNavigation()
        {
            for (int i = 0; i < options.Count; i++)
            {
                Navigation navigation = new Navigation { mode = Navigation.Mode.Explicit };
                navigation.selectOnLeft = i > 0 ? cards[i - 1].button : null;
                navigation.selectOnRight = i < options.Count - 1 ? cards[i + 1].button : null;
                cards[i].button.navigation = navigation;
            }
        }

        private void SelectFirstCard()
        {
            EventSystem eventSystem = EventSystem.current;
            if (eventSystem == null)
            {
                return;
            }

            // Cleared first so that re-selecting the same card for a queued level still refreshes it.
            eventSystem.SetSelectedGameObject(null);
            eventSystem.SetSelectedGameObject(cards[0].button.gameObject);
        }

        private void CloseModal()
        {
            bool wasOpen = IsOpen;
            IsOpen = false;
            options.Clear();
            Time.timeScale = 1f;

            // Objects may already be destroyed while the scene unloads.
            if (wasOpen && EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(null);
            }

            if (modalRoot != null)
            {
                modalRoot.SetActive(false);
            }
        }

        private void Apply(UpgradeData upgrade)
        {
            switch (upgrade.upgradeType)
            {
                case UpgradeType.WeaponDamage:
                    weaponController.DamageMultiplier += upgrade.value;
                    break;
                case UpgradeType.WeaponFireRate:
                    weaponController.FireRateMultiplier += upgrade.value;
                    break;
                case UpgradeType.BonusProjectile:
                    weaponController.BonusProjectiles += Mathf.RoundToInt(upgrade.value);
                    break;
                case UpgradeType.MoveSpeed:
                    playerController.MoveSpeedMultiplier += upgrade.value;
                    break;
                case UpgradeType.MaxHealthAndHeal:
                    playerHealth.IncreaseMaxHealth(upgrade.value);
                    break;
                case UpgradeType.PickupRadius:
                    pickupSpawner.MagnetRadiusMultiplier += upgrade.value;
                    break;
            }
        }
    }
}
