using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace MomsComing
{
    /// <summary>첫 호출 때 생성되어 씬 전환 후에도 유지되는 배경음과 효과음 관리자.</summary>
    [DisallowMultipleComponent, AutoStaticsCleanup]
    public sealed partial class SoundManager : MonoBehaviour
    {
        private const int MaxSpatialSources = 16;
        private static SoundManager instance;
        private static bool isQuitting;

        private AudioSource bgm;
        private AudioSource sfx;
        private AudioSource ui;
        private readonly Dictionary<Cue, SoundBank.Entry> effects = new();
        private readonly List<AudioClip> prepared = new();
        internal float EffectsLevel => sfx.volume;
        private readonly List<AudioSource> spatialSources = new List<AudioSource>();
        private int nextSource;
        private bool bgmPaused;

        public static SoundManager Instance
        {
            get
            {
                if (instance == null && Application.isPlaying && !isQuitting)
                {
                    new GameObject(nameof(SoundManager)).AddComponent<SoundManager>();
                }
                return instance;
            }
        }

        public float MasterVolume { get; private set; } = 1f;
        public float BGMVolume { get; private set; } = 1f;
        public float SFXVolume { get; private set; } = 1f;
        public bool IsMuted { get; private set; }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(this);
                return;
            }

            instance = this;
            transform.SetParent(null);
            DontDestroyOnLoad(gameObject);
            bgm = CreateSource("BGM", false);
            sfx = CreateSource("SFX", false);
            ui = CreateSource("UI", false);
            ui.ignoreListenerPause = bgm.ignoreListenerPause = true;
            ApplyVolumes();
            var bank = Resources.Load<SoundBank>("GameSounds");
            if (!bank)
            {
                Debug.LogError("Missing GameSounds bank.", this);
                return;
            }
            foreach (var original in bank.effects)
            {
                var entry = original;
                entry.clip = entry.Prepare();
                if (entry.clip != original.clip) prepared.Add(entry.clip);
                effects.Add(entry.cue, entry);
            }
        }

        private void OnApplicationQuit() => isQuitting = true;

        private void OnDestroy()
        {
            if (instance == this)
                instance = null;
            foreach (var clip in prepared) Destroy(clip);
        }

        private AudioSource CreateSource(string sourceName, bool spatial)
        {
            var source = new GameObject(sourceName).AddComponent<AudioSource>();
            source.transform.SetParent(transform, false);
            source.playOnAwake = false;
            source.spatialBlend = spatial ? 1f : 0f;
            source.minDistance = 1.75f;
            return source;
        }

        /// <summary>같은 곡은 처음으로 되돌리지 않고, 일시 정지 중이면 이어서 재생한다.</summary>
        public void PlayBGM(AudioClip clip, bool loop = true)
        {
            if (clip == null) return;

            bgm.loop = loop;
            if (bgm.clip == clip)
            {
                if (bgmPaused)
                {
                    ResumeBGM();
                    return;
                }
                if (bgm.isPlaying) return;
            }

            bgmPaused = false;
            bgm.clip = clip;
            bgm.Play();
        }

        internal bool TryGet(Cue cue, out SoundBank.Entry entry) => effects.TryGetValue(cue, out entry);

        public static void Play(Cue cue, float volume = 1f)
        {
            var manager = Instance;
            if (manager && manager.TryGet(cue, out var entry))
                manager.PlaySFX(entry.clip, entry.volume * volume);
        }

        public static void PlayAt(Cue cue, Vector3 position, float volume = 1f)
        {
            var manager = Instance;
            if (manager && manager.TryGet(cue, out var entry))
                manager.PlaySFXAtPoint(entry.clip, position, entry.volume * volume);
        }

        public static void PlayUI(Cue cue)
        {
            var manager = Instance;
            if (manager && manager.TryGet(cue, out var entry))
                manager.ui.PlayOneShot(entry.clip, entry.volume);
        }

        public void PauseBGM()
        {
            if (!bgm.isPlaying) return;
            bgm.Pause();
            bgmPaused = true;
        }

        public void ResumeBGM()
        {
            if (!bgmPaused) return;
            bgm.UnPause();
            bgmPaused = false;
        }

        public void StopBGM()
        {
            bgm.Stop();
            bgm.clip = null;
            bgmPaused = false;
        }

        /// <summary>알림음처럼 위치에 영향을 받지 않는 효과음을 겹쳐 재생한다.</summary>
        public void PlaySFX(AudioClip clip, float volume = 1f)
        {
            if (clip != null)
                sfx.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        /// <summary>지정한 월드 좌표에서 거리와 방향을 반영해 효과음을 재생한다.</summary>
        public void PlaySFXAtPoint(AudioClip clip, Vector3 position, float volume = 1f)
        {
            if (clip == null) return;

            AudioSource source = GetSpatialSource();
            source.transform.position = position;
            source.volume = sfx.volume;
            source.PlayOneShot(clip, Mathf.Clamp01(volume));
        }

        private AudioSource GetSpatialSource()
        {
            foreach (AudioSource source in spatialSources)
            {
                if (!source.isPlaying) return source;
            }

            if (spatialSources.Count < MaxSpatialSources)
            {
                AudioSource source = CreateSource("3D SFX", true);
                spatialSources.Add(source);
                return source;
            }

            // 모두 재생 중이면 한 채널씩 순환해서 교체한다.
            AudioSource replacement = spatialSources[nextSource];
            nextSource = (nextSource + 1) % MaxSpatialSources;
            replacement.Stop();
            return replacement;
        }

        public void StopAllSFX()
        {
            ui.Stop();
            StopGameplaySFX();
        }

        public void StopGameplaySFX()
        {
            sfx.Stop();
            foreach (AudioSource source in spatialSources)
                source.Stop();
        }

        public void SetMasterVolume(float volume)
        {
            MasterVolume = Mathf.Clamp01(volume);
            ApplyVolumes();
        }

        public void SetBGMVolume(float volume)
        {
            BGMVolume = Mathf.Clamp01(volume);
            ApplyVolumes();
        }

        public void SetSFXVolume(float volume)
        {
            SFXVolume = Mathf.Clamp01(volume);
            ApplyVolumes();
        }

        public void SetMuted(bool muted)
        {
            IsMuted = muted;
            ApplyVolumes();
        }

        private void ApplyVolumes()
        {
            float master = IsMuted ? 0f : MasterVolume;
            bgm.volume = master * BGMVolume * .26f;
            ui.volume = sfx.volume = master * SFXVolume;
            foreach (AudioSource source in spatialSources)
                source.volume = sfx.volume;
        }
    }
}
