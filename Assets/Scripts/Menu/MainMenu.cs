using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MomsComing
{
    /// <summary>메인화면의 시작, 설정, 종료 버튼을 연결한다.</summary>
    [DisallowMultipleComponent]
    public sealed class MainMenu : MonoBehaviour
    {
        [SerializeField, Tooltip("시작 버튼으로 여는 씬. Build Settings에 들어 있어야 한다.")]
        private string gameScene = "House_Polishing";
        [SerializeField, Tooltip("비워 두면 재생하지 않는다.")] private AudioClip music;
        [SerializeField] private Button startButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button quitButton;
        [SerializeField] private SettingsPanel settings;
        [SerializeField] private GameObject loading;

        private void Awake()
        {
            MenuSound.Bind(startButton);
            MenuSound.Bind(settingsButton);
            MenuSound.Bind(quitButton, Cue.Cancel);
            startButton.onClick.AddListener(StartGame);
            settingsButton.onClick.AddListener(settings.Open);
            quitButton.onClick.AddListener(Quit);
        }

        private void Start()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            if (music != null) SoundManager.Instance.PlayBGM(music);
        }

        private void Update()
        {
            if (settings.IsOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                settings.Close();
        }

        public void StartGame()
        {
            if (loading.activeSelf) return;
            loading.SetActive(true);
            SceneManager.LoadSceneAsync(gameScene);
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }
    }
}
