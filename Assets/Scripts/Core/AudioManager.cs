using System;
using ArenaPulse.Combat;
using ArenaPulse.Player;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ArenaPulse.Core
{
    /// <summary>One sound: its clip and how it is played.</summary>
    [Serializable]
    public class SoundEffect
    {
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 1f;
        [Range(0.5f, 2f)] public float pitch = 1f;
        [Tooltip("Vary the pitch a little, for sounds heard over and over.")]
        public bool randomizePitch;
        [Tooltip("Minimum seconds between two plays, so bursts do not stack up and clip.")]
        [Min(0f)] public float cooldown;
        [Tooltip("May take over a busy source. Otherwise the sound is skipped when all are playing.")]
        public bool highPriority;

        [NonSerialized] public float nextAllowedTime;
    }

    /// <summary>
    /// Plays every game and UI sound from a fixed pool of sources, driven by gameplay events.
    /// The mute setting is remembered between sessions.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        private const string MutedPrefKey = "ArenaPulse_Muted";
        private const int PoolSize = 8;
        private const float PitchVariation = 0.05f;

        [SerializeField] private GameManager gameManager;
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private PlayerExperience playerExperience;

        [Header("Combat")]
        [SerializeField] private SoundEffect weaponFire = new SoundEffect();
        [SerializeField] private SoundEffect enemyDefeated = new SoundEffect();
        [SerializeField] private SoundEffect playerDamaged = new SoundEffect();

        [Header("Pickups and progression")]
        [SerializeField] private SoundEffect xpCollected = new SoundEffect();
        [SerializeField] private SoundEffect coinCollected = new SoundEffect();
        [SerializeField] private SoundEffect levelUp = new SoundEffect();

        [Header("Boss and run")]
        [SerializeField] private SoundEffect bossSpawned = new SoundEffect();
        [SerializeField] private SoundEffect bossDefeated = new SoundEffect();
        [SerializeField] private SoundEffect victory = new SoundEffect();
        [SerializeField] private SoundEffect defeat = new SoundEffect();

        [Header("UI")]
        [SerializeField] private SoundEffect uiClick = new SoundEffect();

        private readonly AudioSource[] sources = new AudioSource[PoolSize];
        private readonly SoundEffect[] playing = new SoundEffect[PoolSize];
        private readonly float[] startedAt = new float[PoolSize];
        private bool runWasOver;

        public static AudioManager Instance { get; private set; }
        public static event Action<bool> OnMuteChanged;

        public bool IsMuted { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }

            Instance = this;
            IsMuted = PlayerPrefs.GetInt(MutedPrefKey, 0) == 1;

            if (gameManager == null) gameManager = FindFirstObjectByType<GameManager>();
            if (playerHealth == null) playerHealth = FindFirstObjectByType<PlayerHealth>();
            if (playerExperience == null) playerExperience = FindFirstObjectByType<PlayerExperience>();

            for (int i = 0; i < PoolSize; i++)
            {
                var child = new GameObject("AudioSource " + (i + 1));
                child.transform.SetParent(transform, false);
                AudioSource source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                sources[i] = source;
            }
        }

        private void OnEnable()
        {
            WeaponController.OnAnyWeaponFired += HandleWeaponFired;
            EnemyController.OnAnyEnemyDied += HandleEnemyDied;
            PickupItem.OnAnyPickupCollected += HandlePickupCollected;
            BossController.OnBossSpawned += HandleBossSpawned;
            BossController.OnBossDefeated += HandleBossDefeated;

            if (playerHealth != null) playerHealth.OnDamaged += HandlePlayerDamaged;
            if (playerExperience != null) playerExperience.OnLevelUp += HandleLevelUp;
            if (gameManager != null) gameManager.OnRunStateChanged += HandleRunStateChanged;
        }

        private void OnDisable()
        {
            WeaponController.OnAnyWeaponFired -= HandleWeaponFired;
            EnemyController.OnAnyEnemyDied -= HandleEnemyDied;
            PickupItem.OnAnyPickupCollected -= HandlePickupCollected;
            BossController.OnBossSpawned -= HandleBossSpawned;
            BossController.OnBossDefeated -= HandleBossDefeated;

            if (playerHealth != null) playerHealth.OnDamaged -= HandlePlayerDamaged;
            if (playerExperience != null) playerExperience.OnLevelUp -= HandleLevelUp;
            if (gameManager != null) gameManager.OnRunStateChanged -= HandleRunStateChanged;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        public void PlayUiClick()
        {
            Play(uiClick);
        }

        public void ToggleMute()
        {
            SetMuted(!IsMuted);
        }

        public void SetMuted(bool muted)
        {
            if (muted == IsMuted)
            {
                return;
            }

            IsMuted = muted;
            PlayerPrefs.SetInt(MutedPrefKey, muted ? 1 : 0);
            PlayerPrefs.Save();

            if (muted)
            {
                for (int i = 0; i < PoolSize; i++)
                {
                    sources[i].Stop();
                }
            }

            OnMuteChanged?.Invoke(IsMuted);
        }

        private void Play(SoundEffect sound)
        {
            // Unscaled time: menus and the end screen play their sounds while the game is frozen.
            float now = Time.unscaledTime;
            if (IsMuted || sound.clip == null || now < sound.nextAllowedTime)
            {
                return;
            }

            int index = FindSource(sound.highPriority);
            if (index < 0)
            {
                return;
            }

            sound.nextAllowedTime = now + sound.cooldown;
            playing[index] = sound;
            startedAt[index] = now;

            AudioSource source = sources[index];
            source.clip = sound.clip;
            source.volume = sound.volume;
            source.pitch = sound.randomizePitch
                ? sound.pitch * Random.Range(1f - PitchVariation, 1f + PitchVariation)
                : sound.pitch;
            source.Play();
        }

        // A free source if there is one. A high-priority sound otherwise takes over the oldest ordinary
        // sound, or the oldest of all if every source holds a high-priority one.
        private int FindSource(bool highPriority)
        {
            for (int i = 0; i < PoolSize; i++)
            {
                if (!sources[i].isPlaying)
                {
                    return i;
                }
            }

            if (!highPriority)
            {
                return -1;
            }

            int best = -1;
            for (int i = 0; i < PoolSize; i++)
            {
                if (!playing[i].highPriority && (best < 0 || startedAt[i] < startedAt[best]))
                {
                    best = i;
                }
            }

            if (best >= 0)
            {
                return best;
            }

            best = 0;
            for (int i = 1; i < PoolSize; i++)
            {
                if (startedAt[i] < startedAt[best])
                {
                    best = i;
                }
            }

            return best;
        }

        private void Stop(SoundEffect sound)
        {
            for (int i = 0; i < PoolSize; i++)
            {
                if (playing[i] == sound)
                {
                    sources[i].Stop();
                }
            }
        }

        private void HandleWeaponFired()
        {
            Play(weaponFire);
        }

        private void HandleEnemyDied(EnemyController enemy)
        {
            Play(enemyDefeated);
        }

        private void HandlePickupCollected(PickupType pickupType, int amount)
        {
            Play(pickupType == PickupType.Coin ? coinCollected : xpCollected);
        }

        private void HandlePlayerDamaged()
        {
            Play(playerDamaged);
        }

        private void HandleLevelUp(int newLevel)
        {
            Play(levelUp);
        }

        private void HandleBossSpawned(BossController boss)
        {
            Play(bossSpawned);
        }

        private void HandleBossDefeated(BossController boss)
        {
            Play(bossDefeated);
        }

        private void HandleRunStateChanged(RunState state)
        {
            bool isOver = state == RunState.Victory || state == RunState.Defeat;
            if (isOver && !runWasOver)
            {
                // Loot banked as the run ends can raise a level, whose jingle would talk over this one.
                Stop(levelUp);
                Play(state == RunState.Victory ? victory : defeat);
            }
            else if (!isOver && runWasOver)
            {
                // A new run must not start under the last one's jingle.
                Stop(victory);
                Stop(defeat);
            }

            runWasOver = isOver;
        }
    }
}
