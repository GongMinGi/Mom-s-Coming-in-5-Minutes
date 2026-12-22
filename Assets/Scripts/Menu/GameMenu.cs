using System;
using MomsComing.PlanterPrototype;
using StarterAssets;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MomsComing
{
    /// <summary>ESC로 여는 인게임 메뉴. 플레이 씬에 프리팹만 놓으면 플레이어와 수리 상태를 스스로 찾는다.</summary>
    // 수리 화면이 같은 ESC로 닫히기 전에 상태를 읽어, 한 번 눌러 두 단계가 진행되지 않게 한다.
    [DefaultExecutionOrder(-100), DisallowMultipleComponent]
    public sealed class GameMenu : MonoBehaviour
    {
        [SerializeField, Tooltip("종료를 확인하면 돌아가는 씬.")] private string mainMenuScene = "MainMenu";
        [SerializeField, Tooltip("비워 두면 메인화면 음악을 멈추기만 한다.")] private AudioClip music;
        [SerializeField] private GameObject overlay;
        [SerializeField] private GameObject menuPanel;
        [SerializeField] private Button resumeButton;
        [SerializeField] private Button settingsButton;
        [SerializeField] private Button restartButton;
        [SerializeField] private Button quitButton;
        [SerializeField] private SettingsPanel settings;
        [Header("확인 팝업")]
        [SerializeField] private GameObject confirmPanel;
        [SerializeField] private TMP_Text confirmMessage;
        [SerializeField] private Button confirmButton;
        [SerializeField] private Button cancelButton;
        [SerializeField, TextArea] private string restartMessage = "처음부터 다시 시작할까요?\n지금까지 한 일은 사라져요.";
        [SerializeField, TextArea] private string quitMessage = "게임을 끝내고 메인화면으로 나갈까요?\n지금까지 한 일은 사라져요.";

        private FirstPersonController movement;
        private StarterAssetsInputs inputs;
        private PlanterRepairController repair;
        private Action confirmed;
        private bool leaving;
        private bool previousAudioPause;
        private bool wasMoving, wasLocked, wasLooking, wasVisible;
        private CursorLockMode previousLock;
        private float previousTimeScale;

        public bool IsOpen => overlay.activeSelf;

        // 무너지는 연출 중에는 이미 1인칭으로 돌아왔으므로 닫을 수리 화면이 없다.
        private bool RepairOwnsEscape => repair && repair.IsActive && repair.State != PlanterRepairState.Collapsing;

        private void Awake()
        {
            MenuSound.Bind(resumeButton, null);
            MenuSound.Bind(settingsButton);
            MenuSound.Bind(restartButton);
            MenuSound.Bind(quitButton);
            MenuSound.Bind(confirmButton);
            resumeButton.onClick.AddListener(Resume);
            settingsButton.onClick.AddListener(OpenSettings);
            restartButton.onClick.AddListener(() => Ask(restartMessage, Restart));
            quitButton.onClick.AddListener(() => Ask(quitMessage, ReturnToMainMenu));
            confirmButton.onClick.AddListener(() => confirmed?.Invoke());
            MenuSound.Bind(cancelButton, Cue.Cancel);
            cancelButton.onClick.AddListener(CloseConfirm);
            settings.Closed += ShowMenu;
        }

        private void Start()
        {
            movement = FindAnyObjectByType<FirstPersonController>();
            inputs = FindAnyObjectByType<StarterAssetsInputs>();
            repair = FindAnyObjectByType<PlanterRepairController>();
            if (EventSystem.current == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            // 메인화면에서 넘어오면 창의 포커스가 바뀌지 않아 StarterAssetsInputs가 커서를 잠그지 못한다.
            if (inputs && inputs.cursorLocked) Cursor.lockState = CursorLockMode.Locked;

            SoundManager sound = SoundManager.Instance;
            if (music != null) sound.PlayBGM(music);
            else sound.StopBGM();
        }

        private void Update()
        {
            if (leaving || Keyboard.current == null || !Keyboard.current.escapeKey.wasPressedThisFrame) return;
            if (confirmPanel.activeSelf) { SoundManager.PlayUI(Cue.Cancel); CloseConfirm(); }
            else if (settings.IsOpen) settings.Close();
            else if (IsOpen) Resume();
            else if (!RepairOwnsEscape) Open();
        }

        public void Open()
        {
            if (IsOpen || leaving) return;
            previousTimeScale = Time.timeScale;
            previousAudioPause = AudioListener.pause;
            AudioListener.pause = true;
            SoundManager.PlayUI(Cue.Confirm);
            previousLock = Cursor.lockState;
            wasVisible = Cursor.visible;
            wasMoving = movement && movement.enabled;
            wasLocked = inputs && inputs.cursorLocked;
            wasLooking = inputs && inputs.cursorInputForLook;

            Time.timeScale = 0f;
            SetGameplayInput(false, false, false);
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            overlay.SetActive(true);
            ShowMenu();
        }

        public void Resume()
        {
            if (!IsOpen || leaving) return;
            overlay.SetActive(false);
            AudioListener.pause = previousAudioPause;
            SoundManager.PlayUI(Cue.Cancel);
            Time.timeScale = previousTimeScale;
            SetGameplayInput(wasMoving, wasLocked, wasLooking);
            // 에디터는 ESC에서 커서 잠금을 먼저 풀기도 하므로 원래 의도한 잠금 상태를 따른다.
            Cursor.lockState = wasLocked ? CursorLockMode.Locked : previousLock;
            Cursor.visible = wasVisible;
        }

        /// <summary>현재 씬을 처음부터 다시 연다.</summary>
        public void Restart() => Leave(SceneManager.GetActiveScene().name);

        /// <summary>일시정지 메뉴에서 메인화면으로 돌아간다.</summary>
        public void ReturnToMainMenu() => Leave(mainMenuScene);

        public void ReturnAfterEnding()
        {
            if (leaving) return;
            leaving = true;
            EndingTransition.Begin(mainMenuScene);
        }

        private void Leave(string scene)
        {
            if (leaving) return;
            leaving = true;
            if (IsOpen) AudioListener.pause = previousAudioPause;
            SoundManager.Instance.StopGameplaySFX();
            SceneManager.LoadScene(scene);
        }

        private void SetGameplayInput(bool move, bool lockCursor, bool look)
        {
            if (movement) movement.enabled = move;
            if (!inputs) return;
            inputs.cursorLocked = lockCursor;
            inputs.cursorInputForLook = look;
            inputs.look = Vector2.zero;
            inputs.jump = false;
        }

        private void ShowMenu()
        {
            settings.gameObject.SetActive(false);
            confirmPanel.SetActive(false);
            menuPanel.SetActive(true);
        }

        private void OpenSettings()
        {
            menuPanel.SetActive(false);
            settings.Open();
        }

        private void Ask(string message, Action action)
        {
            confirmed = action;
            confirmMessage.text = message;
            confirmPanel.SetActive(true);
        }

        private void CloseConfirm()
        {
            confirmed = null;
            confirmPanel.SetActive(false);
        }

        private void OnDestroy()
        {
            // 멈춘 채로 씬을 떠나도 다음 씬은 정상 속도로 시작한다.
            if (IsOpen)
            {
                Time.timeScale = 1f;
                AudioListener.pause = previousAudioPause;
            }
        }
    }
}
