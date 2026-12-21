using System;
using System.Collections.Generic;
using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>
    /// Collects gameplay suspicion for one playthrough. The arrival snapshot is immutable
    /// until ResetRound, so late physics or interaction callbacks cannot change Mom's persona.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10000)]
    public sealed class GameplaySuspicionManager : MonoBehaviour
    {
        private static GameplaySuspicionManager instance;
        private static bool quitting;

        [SerializeField, Min(0)] private int currentSuspicion;
        [SerializeField, Min(0)] private int finalSuspicion;
        [SerializeField] private bool frozen;

        private readonly HashSet<string> recordedActions = new HashSet<string>();

        public static GameplaySuspicionManager Instance
        {
            get
            {
                if (!Application.isPlaying || quitting) return null;
                if (instance != null) return instance;
                instance = FindAnyObjectByType<GameplaySuspicionManager>(FindObjectsInactive.Include);
                if (instance == null)
                    instance = new GameObject("Gameplay Suspicion Manager").AddComponent<GameplaySuspicionManager>();
                return instance;
            }
        }

        public int CurrentSuspicion => Math.Max(0, currentSuspicion);
        public int FinalSuspicion => frozen ? Math.Max(0, finalSuspicion) : CurrentSuspicion;
        public bool IsFrozen => frozen;
        public string LastAction { get; private set; } = string.Empty;
        public event Action<int> SuspicionChanged;

        // Also runs with domain reload disabled. BeforeSceneLoad below handles a reused object.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            quitting = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void StartPlaythrough()
        {
            var manager = Instance;
            if (manager == null) return;
            // Delegates may belong to scene objects from the previous Play when scene reload is off.
            manager.SuspicionChanged = null;
            manager.ResetRound();
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                // A scene can explicitly contain a manager even though the runtime bootstrap made one.
                Destroy(this);
                return;
            }
            instance = this;
            currentSuspicion = Math.Max(0, currentSuspicion);
            finalSuspicion = Math.Max(0, finalSuspicion);
            if (transform.parent == null) DontDestroyOnLoad(gameObject);
        }

        /// <summary>Start a new attempt, including when replaying in the same Play session.</summary>
        [ContextMenu("Reset Round")]
        public void ResetRound()
        {
            currentSuspicion = 0;
            finalSuspicion = 0;
            frozen = false;
            LastAction = string.Empty;
            recordedActions.Clear();
            SuspicionChanged?.Invoke(0);
        }

        public void AddSuspicion(int amount, string reason = "")
        {
            if (amount > 0) ApplyChange(amount, reason);
        }

        public void ReduceSuspicion(int amount, string reason = "")
        {
            if (amount > 0) ApplyChange(-(long)amount, reason);
        }

        /// <summary>
        /// Record a signed change once per round. Use a stable actionId for one-time cleanup
        /// rewards so transferring or rechecking the same object cannot award them twice.
        /// </summary>
        public bool RecordAction(string actionId, int delta)
        {
            if (frozen || string.IsNullOrWhiteSpace(actionId) || !recordedActions.Add(actionId)) return false;
            ApplyChange(delta, actionId);
            return true;
        }

        private void ApplyChange(long delta, string reason)
        {
            if (frozen) return;
            // A wide intermediate protects the nonnegative guarantee from integer overflow too.
            int next = (int)Math.Min(int.MaxValue, Math.Max(0L, (long)CurrentSuspicion + delta));
            LastAction = reason ?? string.Empty;
            if (next == currentSuspicion) return;
            currentSuspicion = next;
            SuspicionChanged?.Invoke(currentSuspicion);
        }

        /// <summary>Call once when Mom arrives, then pass this value to MomSuspicion.SetInitialSuspicion.</summary>
        public int CaptureForConversation()
        {
            if (!frozen)
            {
                currentSuspicion = CurrentSuspicion;
                finalSuspicion = currentSuspicion;
                frozen = true;
            }
            return finalSuspicion;
        }

        private void OnValidate()
        {
            currentSuspicion = Math.Max(0, currentSuspicion);
            finalSuspicion = Math.Max(0, finalSuspicion);
        }

        private void OnApplicationQuit() => quitting = true;

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }
    }
}
