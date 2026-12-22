using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MomsComing
{
    /// <summary>
    /// 씬 전환 후에도 사운드 뱅크 조회와 배경음 및 효과음 재생을 담당하는 클래스
    /// </summary>
    [DefaultExecutionOrder(-2000), DisallowMultipleComponent, AutoStaticsCleanup]
    public sealed partial class SoundManager : MonoBehaviour
    {
        /// <summary>
        /// 풀에서 재사용할 효과음 채널과 현재 재생의 소유자를 보관하는 클래스
        /// </summary>
        private sealed class Voice
        {
            public readonly AudioSource Source;
            public float Gain;
            public string Key;
            public GameObject Owner;

            /// <summary>
            /// 풀에서 관리할 오디오 소스를 연결함
            /// </summary>
            public Voice(AudioSource source)
            {
                Source = source;
            }

            /// <summary>
            /// 재생을 정지하고 채널에 남은 클립과 소유자 참조를 해제함
            /// </summary>
            public void Release()
            {
                Source.Stop();
                Source.clip = null;
                Owner = null;
                Key = null;
            }
        }

        private const int MaxPooledSources = 16;
        private const string PrefabPath = "SoundManager";
        private static SoundManager instance;
        private static bool isQuitting;

        [SerializeField] private SoundBank globalBank;
        private readonly List<SceneSoundBank> sceneBanks = new List<SceneSoundBank>();
        private readonly List<Voice> voices = new List<Voice>();
        private AudioSource bgm;
        private AudioSource sfx;
        private AudioSource ui;
        private readonly Dictionary<Cue, CueBank.Entry> effects = new();
        private readonly List<AudioClip> prepared = new();
        internal float EffectsLevel => sfx.volume;
        private float bgmGain = 1f;
        private int nextSource;
        private bool bgmPaused;

        internal bool TryGet(Cue cue, out CueBank.Entry entry) => effects.TryGetValue(cue, out entry);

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

        /// <summary>
        /// 배치된 관리자를 반환하고 첫 요청 시 관리자가 없으면 공용 프리팹을 생성함
        /// </summary>
        public static SoundManager Instance
        {
            get
            {
                if (instance == null && Application.isPlaying == true && isQuitting == false)
                {
                    GameObject prefab = Resources.Load<GameObject>(PrefabPath);
                    if (prefab != null)
                    {
                        Instantiate(prefab);
                    }
                    else
                    {
                        Debug.LogError($"사운드 관리자 프리팹을 찾을 수 없음 ({PrefabPath})");
                    }
                }
                return instance;
            }
        }

        public float MasterVolume { get; private set; } = 1f;
        public float BGMVolume { get; private set; } = 1f;
        public float SFXVolume { get; private set; } = 1f;
        public bool IsMuted { get; private set; }

        /// <summary>
        /// 관리자 한 개를 유지하고 배경음과 일반 효과음 채널을 준비함
        /// </summary>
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
            bgm = CreateSource("BGM");
            sfx = CreateSource("SFX");
            ui = CreateSource("UI");
            ui.ignoreListenerPause = bgm.ignoreListenerPause = true;
            ApplyVolumes();
            var bank = Resources.Load<CueBank>("GameSounds");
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

        /// <summary>
        /// 종료 중 새 관리자를 생성하지 않도록 표시함
        /// </summary>
        private void OnApplicationQuit()
        {
            isQuitting = true;
        }

        /// <summary>
        /// 현재 관리자가 파괴되면 정적 참조를 해제함
        /// </summary>
        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
            foreach (var clip in prepared) Destroy(clip);
        }

        /// <summary>
        /// 관리자 아래에 자동 재생이 꺼진 오디오 채널을 생성함
        /// </summary>
        private AudioSource CreateSource(string sourceName)
        {
            AudioSource source = new GameObject(sourceName).AddComponent<AudioSource>();
            source.transform.SetParent(transform, false);
            source.playOnAwake = false;
            return source;
        }

        /// <summary>
        /// 활성화된 씬 뱅크를 조회 목록에 추가함
        /// </summary>
        internal void Register(SceneSoundBank binding)
        {
            sceneBanks.Add(binding);
        }

        /// <summary>
        /// 비활성화된 씬 뱅크를 조회 목록에서 제거함
        /// </summary>
        internal void Unregister(SceneSoundBank binding)
        {
            sceneBanks.Remove(binding);
        }

        /// <summary>
        /// 호출자의 씬 뱅크에서 먼저 찾고 일치하는 키가 없으면 공용 뱅크를 조회함
        /// </summary>
        private bool TryResolve(string key, GameObject owner, out SoundBank.Entry entry, bool warn = true)
        {
            Scene scene = owner != null ? owner.scene : SceneManager.GetActiveScene();
            // 추가 로드된 다른 씬의 뱅크가 같은 키를 가로채지 않도록 소속 씬을 확인함
            for (int i = sceneBanks.Count - 1; i >= 0; i--)
            {
                SceneSoundBank binding = sceneBanks[i];
                if (binding.gameObject.scene == scene && binding.Bank != null &&
                    binding.Bank.TryGet(key, out entry) == true)
                {
                    return true;
                }
            }

            if (globalBank != null && globalBank.TryGet(key, out entry) == true)
            {
                return true;
            }

            entry = null;
            if (warn) Debug.LogWarning($"[{scene.name}] 사운드 키 '{key}'를 찾을 수 없음", this);
            return false;
        }

        /// <summary>
        /// 등록된 키로 배경음을 조회해 전용 채널에서 재생함
        /// </summary>
        public void PlayBankBGM(string key, GameObject owner = null)
        {
            if (TryResolve(key, owner, out SoundBank.Entry entry) == true)
            {
                PlayBGM(entry.Clip, entry.Loop, entry.Volume);
            }
        }

        /// <summary>
        /// 클립을 직접 지정해 배경음을 재생함
        /// </summary>
        public void PlayBGM(AudioClip clip, bool loop = true)
        {
            PlayBGM(clip, loop, .26f);
        }

        /// <summary>
        /// 곡별 설정을 적용하고 같은 곡이면 재생 위치를 유지함
        /// </summary>
        private void PlayBGM(AudioClip clip, bool loop, float gain)
        {
            if (clip == null)
            {
                return;
            }

            bgmGain = Mathf.Clamp01(gain);
            bgm.volume = IsMuted == true ? 0f : MasterVolume * BGMVolume * bgmGain;
            bgm.loop = loop;
            if (bgm.clip == clip)
            {
                if (bgmPaused == true)
                {
                    ResumeBGM();
                    return;
                }
                if (bgm.isPlaying == true)
                {
                    return;
                }
            }

            bgmPaused = false;
            bgm.clip = clip;
            bgm.Play();
        }

        /// <summary>
        /// 재생 중인 배경음을 일시 정지함
        /// </summary>
        public void PauseBGM()
        {
            if (bgm.isPlaying == true)
            {
                bgm.Pause();
                bgmPaused = true;
            }
        }

        /// <summary>
        /// 일시 정지한 지점부터 배경음을 다시 재생함
        /// </summary>
        public void ResumeBGM()
        {
            if (bgmPaused == true)
            {
                bgm.UnPause();
                bgmPaused = false;
            }
        }

        /// <summary>
        /// 배경음을 정지하고 현재 곡을 해제함
        /// </summary>
        public void StopBGM()
        {
            bgm.Stop();
            bgm.clip = null;
            bgmPaused = false;
        }

        /// <summary>
        /// 클립을 직접 지정해 위치에 영향을 받지 않는 효과음을 겹쳐 재생함
        /// </summary>
        public void PlaySFX(AudioClip clip, float volume = 1f)
        {
            if (clip != null)
            {
                sfx.PlayOneShot(clip, Mathf.Clamp01(volume));
            }
        }

        /// <summary>
        /// 지정한 월드 좌표에서 클립을 공간 효과음으로 한 번 재생함
        /// </summary>
        public void PlaySFXAtPoint(AudioClip clip, Vector3 position, float volume = 1f)
        {
            if (clip != null)
            {
                PlayVoice(clip, position, volume, false, 1f, null, null);
            }
        }

        /// <summary>
        /// 등록된 키로 효과음을 조회해 소유자와 연결된 채널에서 재생함
        /// </summary>
        public void PlayBankSFX(string key, GameObject owner, Cue? fallback = null)
        {
            if (owner == null) return;
            if (TryResolve(key, owner, out SoundBank.Entry entry, !fallback.HasValue))
            {
                PlayVoice(entry.Clip, owner.transform.position, entry.Volume, entry.Loop,
                    entry.SpatialBlend, key, owner);
            }
            else if (fallback.HasValue && TryGet(fallback.Value, out var effect))
            {
                PlayVoice(effect.clip, owner.transform.position, effect.volume, false, 1f, key, owner);
            }
        }

        /// <summary>
        /// 지정한 소유자가 재생한 동일 키의 효과음을 모두 정지함
        /// </summary>
        public void StopSFX(string key, GameObject owner)
        {
            if (owner == null)
            {
                return;
            }
            foreach (Voice voice in voices)
            {
                if (voice.Owner == owner && voice.Key == key)
                {
                    voice.Release();
                }
            }
        }

        /// <summary>
        /// 재생이 끝난 채널을 회수하고 공간 효과음의 위치를 소유자에 맞춤
        /// </summary>
        private void LateUpdate()
        {
            foreach (Voice voice in voices)
            {
                if (voice.Source.clip == null)
                {
                    continue;
                }

                // 고정 좌표 재생에는 소유자가 없고 키 기반 재생에는 항상 소유자가 있음
                bool ownerDestroyed = voice.Key != null && voice.Owner == null;
                if (ownerDestroyed == true || IsFinished(voice) == true)
                {
                    voice.Release();
                }
                else if (voice.Owner != null && voice.Source.spatialBlend > 0f)
                {
                    voice.Source.transform.position = voice.Owner.transform.position;
                }
            }
        }

        /// <summary>
        /// 리스너 일시 정지를 고려해 효과음의 재생 완료 여부를 확인함
        /// </summary>
        private static bool IsFinished(Voice voice)
        {
            return AudioListener.pause == false && voice.Source.isPlaying == false;
        }

        /// <summary>
        /// 풀에서 빌린 채널에 이번 효과음의 설정과 소유자를 적용해 재생함
        /// </summary>
        private void PlayVoice(AudioClip clip, Vector3 position, float gain, bool loop,
            float spatialBlend, string key, GameObject owner)
        {
            Voice voice = GetVoice();
            voice.Owner = owner;
            voice.Key = key;
            voice.Gain = Mathf.Clamp01(gain);
            AudioSource source = voice.Source;
            source.transform.position = position;
            source.spatialBlend = spatialBlend;
            source.minDistance = 1.75f;
            source.volume = sfx.volume * voice.Gain;
            source.loop = loop;
            source.clip = clip;
            source.Play();
        }

        /// <summary>
        /// 빈 채널을 재사용하고 최대 개수를 채우면 순환 순서로 교체함
        /// </summary>
        private Voice GetVoice()
        {
            foreach (Voice voice in voices)
            {
                if (voice.Source.clip == null || IsFinished(voice) == true)
                {
                    return voice;
                }
            }

            if (voices.Count < MaxPooledSources)
            {
                Voice voice = new Voice(CreateSource("Pooled SFX"));
                voices.Add(voice);
                return voice;
            }

            Voice replacement = voices[nextSource];
            nextSource = (nextSource + 1) % MaxPooledSources;
            replacement.Release();
            return replacement;
        }

        /// <summary>
        /// 일반 효과음과 풀에서 재생 중인 모든 효과음을 정지함
        /// </summary>
        public void StopAllSFX()
        {
            ui.Stop();
            StopGameplaySFX();
        }

        public void StopGameplaySFX()
        {
            sfx.Stop();
            foreach (Voice voice in voices)
            {
                voice.Release();
            }
        }

        /// <summary>
        /// 전체 음량을 설정함
        /// </summary>
        public void SetMasterVolume(float volume)
        {
            MasterVolume = Mathf.Clamp01(volume);
            ApplyVolumes();
        }

        /// <summary>
        /// 배경음 그룹 음량을 설정함
        /// </summary>
        public void SetBGMVolume(float volume)
        {
            BGMVolume = Mathf.Clamp01(volume);
            ApplyVolumes();
        }

        /// <summary>
        /// 효과음 그룹 음량을 설정함
        /// </summary>
        public void SetSFXVolume(float volume)
        {
            SFXVolume = Mathf.Clamp01(volume);
            ApplyVolumes();
        }

        /// <summary>
        /// 전체 음소거 상태를 설정함
        /// </summary>
        public void SetMuted(bool muted)
        {
            IsMuted = muted;
            ApplyVolumes();
        }

        /// <summary>
        /// 전체 음량과 그룹 음량 및 개별 음량을 곱해 재생 중인 채널에 반영함
        /// </summary>
        private void ApplyVolumes()
        {
            float master = IsMuted == true ? 0f : MasterVolume;
            bgm.volume = master * BGMVolume * bgmGain;
            ui.volume = sfx.volume = master * SFXVolume;
            foreach (Voice voice in voices)
            {
                voice.Source.volume = sfx.volume * voice.Gain;
            }
        }
    }
}
