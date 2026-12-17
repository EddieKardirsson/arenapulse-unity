using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace ArenaPulse.Bridge
{
    [Serializable]
    public class InitPayload
    {
        public string runSessionId;
        public string playerId;
        public string displayName;
        public string equippedWeaponCode;
        public string[] equippedPerkCodes;
        public string[] unlockedItemCodes;
        public int targetDurationSeconds;
        public string mode;          // "standard" or "daily"; normalized on arrival
        public int seed;             // daily challenge seed; 0 means none
        public string dailySeedId;
    }

    [Serializable]
    public class RunResultPayload
    {
        public string runSessionId;
        public bool survived;
        public int durationSeconds;
        public int enemiesDefeated;
        public int coinsEarned;
        public int score;
        public int finalLevel;
        public string weaponUsedCode;
        public string completedAtUtc;
    }

    public class GameBridge : MonoBehaviour
    {
        public const string StandardMode = "standard";
        public const string DailyMode = "daily";

        public static GameBridge Instance { get; private set; }

        public InitPayload CurrentInitPayload { get; private set; }
        public event Action<InitPayload> OnRunInitialized;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void NotifyUnityReady();

        [DllImport("__Internal")]
        private static extern void NotifyRunCompleted(string jsonPtr);

        [DllImport("__Internal")]
        private static extern void NotifyRunRestarted();
#endif

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            gameObject.name = "GameBridge";
            DontDestroyOnLoad(gameObject);
        }

        private void Start()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            NotifyUnityReady();
#else
            Debug.Log("[GameBridge] Editor mode: NotifyUnityReady() simulated.");
#endif
        }

        /// <summary>
        /// Invoked from Next.js via sendMessage("GameBridge", "InitializeRun", jsonPayload).
        /// </summary>
        public void InitializeRun(string jsonPayload)
        {
            if (string.IsNullOrWhiteSpace(jsonPayload))
            {
                Debug.LogWarning("[GameBridge] Received empty InitPayload JSON.");
                return;
            }

            CurrentInitPayload = JsonUtility.FromJson<InitPayload>(jsonPayload);
            if (CurrentInitPayload != null)
            {
                // Missing, empty or unknown modes all play as standard.
                bool daily = string.Equals(CurrentInitPayload.mode, DailyMode, StringComparison.OrdinalIgnoreCase);
                CurrentInitPayload.mode = daily ? DailyMode : StandardMode;
            }

            Debug.Log($"[GameBridge] Run initialized: session={CurrentInitPayload?.runSessionId}, weapon={CurrentInitPayload?.equippedWeaponCode}, mode={CurrentInitPayload?.mode}, seed={CurrentInitPayload?.seed}");
            OnRunInitialized?.Invoke(CurrentInitPayload);
        }

        /// <summary>
        /// Sends the serialized RunResultPayload back to Next.js via ArenaPulseBridge.jslib.
        /// </summary>
        public void SendRunCompleted(RunResultPayload result)
        {
            if (result == null)
            {
                Debug.LogWarning("[GameBridge] Attempted to send null RunResultPayload.");
                return;
            }

            string json = JsonUtility.ToJson(result);

#if UNITY_WEBGL && !UNITY_EDITOR
            NotifyRunCompleted(json);
#else
            Debug.Log($"[GameBridge] Editor mode: NotifyRunCompleted -> {json}");
#endif
        }

        /// <summary>
        /// Tells Next.js the player started another run after a finished one, so it can mint a new
        /// runSessionId and call InitializeRun again.
        /// </summary>
        public void SendRunRestarted()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            NotifyRunRestarted();
#else
            Debug.Log("[GameBridge] Editor mode: NotifyRunRestarted()");
#endif
        }
    }
}