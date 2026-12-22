using UnityEngine;

namespace MomsComing
{
    /// <summary>메인화면과 인게임이 함께 쓰는 설정. 값은 PlayerPrefs에 남아 다음 실행에도 유지된다.</summary>
    public static class GameSettings
    {
        public const float MinLookSensitivity = 0.1f;
        public const float MaxLookSensitivity = 3f;
        public const float DefaultLookSensitivity = 2f;

        private const string MasterKey = "Settings.MasterVolume";
        private const string MusicKey = "Settings.BGMVolume";
        private const string EffectsKey = "Settings.SFXVolume";
        private const string LookKey = "Settings.LookSensitivity";

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(MasterKey, 1f);
            set => SetVolume(MasterKey, value);
        }

        public static float BGMVolume
        {
            get => PlayerPrefs.GetFloat(MusicKey, 1f);
            set => SetVolume(MusicKey, value);
        }

        public static float SFXVolume
        {
            get => PlayerPrefs.GetFloat(EffectsKey, 1f);
            set => SetVolume(EffectsKey, value);
        }

        /// <summary>FirstPersonController.RotationSpeed에 곱하는 배율.</summary>
        public static float LookSensitivity
        {
            get => PlayerPrefs.GetFloat(LookKey, DefaultLookSensitivity);
            set => PlayerPrefs.SetFloat(LookKey, Mathf.Clamp(value, MinLookSensitivity, MaxLookSensitivity));
        }

        private static void SetVolume(string key, float value)
        {
            PlayerPrefs.SetFloat(key, Mathf.Clamp01(value));
            ApplyVolumes();
        }

        // 어느 씬에서 실행을 시작해도 저장된 음량으로 시작한다.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void ApplyVolumes()
        {
            SoundManager sound = SoundManager.Instance;
            if (sound == null) return;
            sound.SetMasterVolume(MasterVolume);
            sound.SetBGMVolume(BGMVolume);
            sound.SetSFXVolume(SFXVolume);
        }
    }
}
