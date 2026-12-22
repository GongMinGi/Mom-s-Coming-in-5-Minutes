using UnityEngine;

namespace MomsComing
{
    /// <summary>One continuous sound per moving actor. Refresh only while the action is active.</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class SoundLoop : MonoBehaviour
    {
        private AudioSource source;
        private int lastFrame;
        private float level;
        private float target;

        public static void Refresh(ref SoundLoop loop, Component owner, Cue cue,
            float volume = 1f, float pitch = 1f, bool spatial = false)
        {
            if (!Application.isPlaying || Time.timeScale == 0f) return;
            var manager = SoundManager.Instance;
            if (!manager || !manager.TryGet(cue, out var entry)) return;
            if (!loop)
            {
                var child = new GameObject(cue.ToString());
                child.transform.SetParent(owner.transform, false);
                loop = child.AddComponent<SoundLoop>();
                loop.source = child.AddComponent<AudioSource>();
                loop.source.loop = true;
                loop.source.playOnAwake = false;
                loop.source.spatialBlend = spatial ? 1f : 0f;
                loop.source.minDistance = 1.7f;
                loop.source.dopplerLevel = 0f;
            }
            loop.lastFrame = Time.frameCount;
            loop.target = volume * entry.volume;
            loop.source.pitch = pitch;
            if (loop.source.clip != entry.clip || !loop.source.isPlaying)
            {
                loop.source.clip = entry.clip;
                loop.source.volume = 0f;
                loop.source.Play();
            }
        }

        private void LateUpdate()
        {
            if (!source || !source.clip || AudioListener.pause) return;
            var manager = SoundManager.Instance;
            if (!manager) return;
            level = Mathf.MoveTowards(level, lastFrame == Time.frameCount ? target : 0f,
                10f * Time.unscaledDeltaTime);
            source.volume = level * manager.EffectsLevel;
            if (level <= 0f && lastFrame != Time.frameCount) Stop();
        }

        public void Stop()
        {
            level = 0f;
            if (!source) return;
            source.Stop();
            source.clip = null;
        }

        private void OnDisable() => Stop();
    }
}
