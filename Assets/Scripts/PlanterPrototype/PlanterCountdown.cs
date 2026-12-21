using System;
using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    [Serializable]
    public sealed class PlanterCountdown
    {
        public enum Phase { Waiting, Reaction, Message, Reveal, Docking, Playing }
        public const int Duration = 300;

        [Min(0.1f)] public float reactionSeconds = 2.25f;
        [Min(0.1f)] public float messageSeconds = 3.75f;
        [Min(0.1f)] public float revealSeconds = 1.2f;
        [Min(0.1f)] public float dockingSeconds = 0.9f;
        public string reaction = "큰일 났다… 이거 엄마가 제일 아끼는 화분인데!";
        [TextArea(2, 2)] public string message = "엄마 5분 뒤에\n집에 도착해~";

        public Phase Current { get; private set; }
        public bool InIntro => Current != Phase.Waiting && Current != Phase.Playing;
        public float Progress { get; private set; }
        public int Remaining { get; private set; } = Duration;

        private double startedAt;
        private bool expired;

        public bool IsExpired => expired || (Current == Phase.Playing && Remaining == 0);

        /// <summary>Ends the timer immediately, including before the opening message.</summary>
        public void FinishNow()
        {
            expired = true;
            Current = Phase.Playing;
            Progress = 1f;
            Remaining = 0;
        }

        // Use an absolute, unscaled clock so slow motion and missed frames do not accumulate drift.
        public void Tick(double now)
        {
            if (expired) return;
            if (Current == Phase.Waiting) startedAt = now;
            if (Current != Phase.Playing)
            {
                double elapsed = now - startedAt;
                if (Show(Phase.Reaction, elapsed, reactionSeconds)) return;
                elapsed -= reactionSeconds;
                if (Show(Phase.Message, elapsed, messageSeconds)) return;
                elapsed -= messageSeconds;
                if (Show(Phase.Reveal, elapsed, revealSeconds)) return;
                elapsed -= revealSeconds;
                if (Show(Phase.Docking, elapsed, dockingSeconds)) return;

                StartPlaying(now);
                return;
            }
            Remaining = Math.Max(0, Duration - (int)(now - startedAt));
            if (Remaining == 0) expired = true;
        }

#if UNITY_EDITOR || DEBUG
        public void SkipIntro(double now)
        {
            if (InIntro) StartPlaying(now);
        }
#endif

        private void StartPlaying(double now)
        {
            Current = Phase.Playing;
            Progress = 1f;
            Remaining = Duration;
            startedAt = now;
        }

        private bool Show(Phase phase, double elapsed, float length)
        {
            if (elapsed >= length) return false;
            Current = phase;
            Progress = (float)(elapsed / length);
            return true;
        }

        public void Reset()
        {
            expired = false;
            Current = Phase.Waiting;
            Progress = 0f;
            Remaining = Duration;
        }
    }
}
