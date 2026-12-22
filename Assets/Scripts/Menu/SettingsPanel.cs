using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MomsComing
{
    /// <summary>메인화면과 인게임 메뉴가 같은 프리팹으로 여는 설정창.</summary>
    [DisallowMultipleComponent]
    public sealed class SettingsPanel : MonoBehaviour
    {
        [Serializable]
        public struct Row
        {
            public Slider slider;
            public TMP_Text value;
        }

        [Header("음악")]
        [SerializeField] private Row master;
        [SerializeField] private Row music;
        [SerializeField] private Row effects;
        [Header("조작")]
        [SerializeField] private Row lookSensitivity;
        [SerializeField] private Button closeButton;

        public event Action Closed;
        public bool IsOpen => gameObject.activeSelf;

        private void Awake()
        {
            lookSensitivity.slider.minValue = GameSettings.MinLookSensitivity;
            lookSensitivity.slider.maxValue = GameSettings.MaxLookSensitivity;
            master.slider.onValueChanged.AddListener(value => { GameSettings.MasterVolume = value; Refresh(); });
            music.slider.onValueChanged.AddListener(value => { GameSettings.BGMVolume = value; Refresh(); });
            effects.slider.onValueChanged.AddListener(value => { GameSettings.SFXVolume = value; Refresh(); });
            lookSensitivity.slider.onValueChanged.AddListener(value => { GameSettings.LookSensitivity = value; Refresh(); });
            MenuSound.Bind(closeButton, null);
            MenuSound.Bind(master.slider);
            MenuSound.Bind(music.slider);
            MenuSound.Bind(effects.slider);
            MenuSound.Bind(lookSensitivity.slider);
            closeButton.onClick.AddListener(Close);
        }

        private void OnEnable() => Refresh();

        public void Open() => gameObject.SetActive(true);

        public void Close()
        {
            if (!IsOpen) return;
            gameObject.SetActive(false);
            SoundManager.PlayUI(Cue.Cancel);
            PlayerPrefs.Save();
            Closed?.Invoke();
        }

        private void Refresh()
        {
            Show(master, GameSettings.MasterVolume, "0%");
            Show(music, GameSettings.BGMVolume, "0%");
            Show(effects, GameSettings.SFXVolume, "0%");
            Show(lookSensitivity, GameSettings.LookSensitivity, "0.0");
        }

        private static void Show(Row row, float value, string format)
        {
            row.slider.SetValueWithoutNotify(value);
            row.value.text = value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
