using System;
using System.Collections.Generic;
using UnityEngine;

namespace MomsComing
{
    /// <summary>
    /// 인스펙터에 등록한 사운드 설정을 키로 조회하는 클래스
    /// </summary>
    [CreateAssetMenu(fileName = "SoundBank", menuName = "Audio/Sound Bank")]
    public sealed class SoundBank : ScriptableObject
    {
        /// <summary>
        /// 사운드 한 개의 키와 재생 설정을 보관하는 클래스
        /// </summary>
        [Serializable]
        public sealed class Entry
        {
            [SerializeField] private string key;
            [SerializeField] private AudioClip clip;
            [SerializeField, Range(0f, 1f)] private float volume = 1f;
            [SerializeField] private bool loop;
            [Tooltip("효과음의 공간감 (0 = 2D, 1 = 3D)")]
            [SerializeField, Range(0f, 1f)] private float spatialBlend;

            public string Key => key;
            public AudioClip Clip => clip;
            public float Volume => volume;
            public bool Loop => loop;
            public float SpatialBlend => spatialBlend;
        }

        [SerializeField] private Entry[] sounds = Array.Empty<Entry>();
        private Dictionary<string, Entry> lookup;

        /// <summary>
        /// 인스펙터에서 목록을 수정하면 다음 조회 시 사전을 다시 구성하도록 표시함
        /// </summary>
        private void OnValidate()
        {
            lookup = null;
        }

        /// <summary>
        /// 키에 해당하는 유효한 재생 설정을 반환함
        /// </summary>
        public bool TryGet(string key, out Entry entry)
        {
            entry = null;
            if (string.IsNullOrWhiteSpace(key) == true)
            {
                return false;
            }

            if (lookup == null)
            {
                BuildLookup();
            }
            return lookup.TryGetValue(key, out entry);
        }

        /// <summary>
        /// 유효한 항목을 키로 색인하고 잘못된 등록을 알림
        /// </summary>
        private void BuildLookup()
        {
            lookup = new Dictionary<string, Entry>(StringComparer.Ordinal);
            foreach (Entry sound in sounds)
            {
                if (sound == null || string.IsNullOrWhiteSpace(sound.Key) == true || sound.Clip == null)
                {
                    Debug.LogWarning($"[{name}] 키와 클립을 모두 지정해야 함", this);
                    continue;
                }

                // 중복 키는 먼저 등록된 항목을 유지함
                if (lookup.TryAdd(sound.Key, sound) == false)
                {
                    Debug.LogWarning($"[{name}] 중복 사운드 키 '{sound.Key}'", this);
                }
            }
        }
    }
}
