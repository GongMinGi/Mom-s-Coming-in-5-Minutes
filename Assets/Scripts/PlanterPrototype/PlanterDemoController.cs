using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MomsComing.PlanterPrototype
{
    /// <summary>Standalone first-person controls and replay controls for the VaseTest sandbox.</summary>
    public sealed class PlanterDemoController : MonoBehaviour
    {
        public BreakablePlanter planter;
        public Camera viewCamera;
        public CharacterController player;
        public float moveSpeed = 2.6f;
        public float lookSensitivity = 0.1f;
        public bool slowMotion;

        [Header("Fragment interaction scene")]
        public bool firstPersonInteractionMode;
        public PlanterInteractionController interaction;
        [Header("Optional countdown intro")]
        public bool enableCountdown;
        public PlanterCountdown countdown = new PlanterCountdown();

        private PlanterCountdownView countdownView;
        private SoundLoop clock, footsteps;

        private float yaw;
        private float pitch;
        private float verticalSpeed;
        private bool looking;
        private GUIStyle titleStyle;
        private GUIStyle labelStyle;
        private GUIStyle smallStyle;
        private GUIStyle buttonStyle;
        private Texture2D panelTexture;
        private Font interfaceFont;
        private bool lookingBeforeRepair;

        private void Start()
        {
            yaw = player.transform.eulerAngles.y;
            pitch = Mathf.DeltaAngle(0f, viewCamera.transform.localEulerAngles.x);
            if (interaction == null) interaction = GetComponent<PlanterInteractionController>();
            if (firstPersonInteractionMode && enableCountdown)
            {
                countdownView = new PlanterCountdownView(gameObject);
                planter.Resetting += ResetCountdown;
            }
            SetLooking(firstPersonInteractionMode && Application.isFocused);
        }

        public bool IsRepairMode { get; private set; }
        /// <summary>수리 중 FPS 입력과 커서 잠금을 전환한다.</summary>
        public void SetRepairMode(bool value)
        {
            if (value == IsRepairMode) return;
            if (value) lookingBeforeRepair = looking;
            IsRepairMode = value;
            SetLooking(!value && lookingBeforeRepair && isActiveAndEnabled && Application.isFocused);
        }
        private void Update()
        {
#if ENABLE_INPUT_SYSTEM
            if (enableCountdown && Keyboard.current?.f9Key.wasPressedThisFrame == true) FinishCountdownNow();
#else
            if (enableCountdown && Input.GetKeyDown(KeyCode.F9)) FinishCountdownNow();
#endif
            // Repair restores the pot without starting a new round. Only a reset clears the clock.
            if (countdownView != null && (planter.IsBroken || countdown.Current != PlanterCountdown.Phase.Waiting))
            {
                var previous = countdown.Current;
                int seconds = countdown.Remaining;
                double now = Time.realtimeSinceStartupAsDouble;
                countdown.Tick(now);
#if (UNITY_EDITOR || DEBUG) && ENABLE_INPUT_SYSTEM
                if (countdown.InIntro && (Application.isEditor || Debug.isDebugBuild) &&
                    Keyboard.current != null && Keyboard.current.f8Key.wasPressedThisFrame)
                {
                    countdown.SkipIntro(now);
                    countdownView.StopNotification();
                }
#endif
                if (previous == PlanterCountdown.Phase.Reaction && countdown.Current == PlanterCountdown.Phase.Message)
                    countdownView.Notify();
                if (countdown.Current == PlanterCountdown.Phase.Playing)
                {
                    if (countdown.Remaining > 0 && countdown.Remaining <= 30)
                        SoundLoop.Refresh(ref clock, this, Cue.Clock);
                    if (seconds != countdown.Remaining && countdown.Remaining <= 3)
                        SoundManager.Play(countdown.Remaining == 0 ? Cue.LongBeep : Cue.ShortBeep);
                }
                interaction.IntroActive = countdown.InIntro;
            }
            if (IsRepairMode)
            {
#if ENABLE_INPUT_SYSTEM
                if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame) ResetPlanter();
#else
                if (Input.GetKeyDown(KeyCode.R)) ResetPlanter();
#endif
                return;
            }
#if ENABLE_INPUT_SYSTEM
            Keyboard keys = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (firstPersonInteractionMode)
            {
                UpdateFirstPerson(keys, mouse);
                return;
            }
            if (keys != null)
            {
                if (keys.spaceKey.wasPressedThisFrame) planter.Release();
                if (keys.rKey.wasPressedThisFrame) ResetPlanter();
                if (keys.tabKey.wasPressedThisFrame) SetSlowMotion(!slowMotion);
                if (keys.escapeKey.wasPressedThisFrame) SetLooking(false);
                Vector2 movement = new Vector2(
                    (keys.dKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed ? 1f : 0f),
                    (keys.wKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed ? 1f : 0f));
                Move(movement);
            }
            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame) SetLooking(true);
                if (mouse.rightButton.wasReleasedThisFrame) SetLooking(false);
                if (looking)
                {
                    Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
                    yaw += delta.x;
                    pitch = Mathf.Clamp(pitch - delta.y, -75f, 80f);
                    player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
                    viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
                }
            }
#endif
        }

#if ENABLE_INPUT_SYSTEM
        private void UpdateFirstPerson(Keyboard keys, Mouse mouse)
        {
            if (!Application.isFocused)
            {
                SetLooking(false);
                return;
            }
            if (countdownView != null && keys != null && keys.rKey.wasPressedThisFrame)
            {
                ResetPlanter();
                return;
            }
            if (keys != null && keys.escapeKey.wasPressedThisFrame)
            {
                SetLooking(false);
                return;
            }
            if (!looking || Cursor.lockState != CursorLockMode.Locked)
            {
                if (mouse != null && mouse.leftButton.wasPressedThisFrame) SetLooking(true);
                // Consume the recapture frame so an accumulated delta cannot jerk the view.
                return;
            }

            if (countdown.InIntro) return;
            Vector2 movement = Vector2.zero;
            if (keys != null)
            {
                if (keys.spaceKey.wasPressedThisFrame) planter.Release();
                if (keys.rKey.wasPressedThisFrame) ResetPlanter();
                if (keys.tabKey.wasPressedThisFrame) SetSlowMotion(!slowMotion);
                movement = new Vector2(
                    (keys.dKey.isPressed ? 1f : 0f) - (keys.aKey.isPressed ? 1f : 0f),
                    (keys.wKey.isPressed ? 1f : 0f) - (keys.sKey.isPressed ? 1f : 0f));
            }
            Move(movement);

            if (mouse == null) return;
            Vector2 delta = mouse.delta.ReadValue() * lookSensitivity;
            yaw += delta.x;
            pitch = Mathf.Clamp(pitch - delta.y, -75f, 80f);
            player.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }
#endif

        public void ResetPlanter()
        {
            MomsComing.MomAI.GameplaySuspicionManager.Instance?.ResetRound();
            if (interaction != null) interaction.ResetInteraction();
            planter.ResetPrototype();
            if (interaction != null && interaction.gluePickups != null)
                foreach (PlanterGluePickup pickup in interaction.gluePickups)
                    if (pickup != null)
                    {
                        pickup.ResetPickup();
                        if (pickup.repair != null) pickup.repair.SetHasGlue(false);
                    }
        }

        private void ResetCountdown()
        {
            countdown.Reset();
            if (clock) clock.Stop();
            countdownView?.StopNotification();
            if (interaction != null) interaction.IntroActive = false;
        }

        [ContextMenu("Finish Countdown Now (F9)")]
        public void FinishCountdownNow()
        {
            if (!enableCountdown) return;
            countdown.FinishNow();
            countdownView?.StopNotification();
            if (interaction != null) interaction.IntroActive = false;
        }

        private void Move(Vector2 input)
        {
            if (!player.enabled) return;
            if (player.isGrounded && verticalSpeed < 0f) verticalSpeed = -1f;
            verticalSpeed += Physics.gravity.y * Time.unscaledDeltaTime;
            Vector3 horizontal = player.transform.TransformDirection(new Vector3(input.x, 0f, input.y).normalized);
            player.Move((horizontal * moveSpeed + Vector3.up * verticalSpeed) * Time.unscaledDeltaTime);
            if (player.isGrounded && Vector3.ProjectOnPlane(player.velocity, Vector3.up).sqrMagnitude > .02f)
                SoundLoop.Refresh(ref footsteps, this, Cue.Barefoot);
        }

        private void SetLooking(bool value)
        {
            looking = value;
            Cursor.lockState = value ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !value;
        }

        public void SetSlowMotion(bool value)
        {
            slowMotion = value;
            Time.timeScale = value ? 0.3f : 1f;
            Time.fixedDeltaTime = 0.02f * Time.timeScale;
        }

        private void InitializeStyles()
        {
            if (titleStyle != null) return;
            interfaceFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Arial" }, 18);
            titleStyle = new GUIStyle(GUI.skin.label) { font = interfaceFont, fontSize = 25, fontStyle = FontStyle.Bold };
            titleStyle.normal.textColor = new Color(0.98f, 0.94f, 0.84f);
            labelStyle = new GUIStyle(GUI.skin.label) { font = interfaceFont, fontSize = 15 };
            labelStyle.normal.textColor = new Color(0.92f, 0.92f, 0.86f);
            smallStyle = new GUIStyle(labelStyle) { fontSize = 12 };
            smallStyle.normal.textColor = new Color(0.71f, 0.79f, 0.75f);
            buttonStyle = new GUIStyle(GUI.skin.button) { font = interfaceFont, fontSize = 15, fontStyle = FontStyle.Bold };
            panelTexture = new Texture2D(1, 1);
            panelTexture.SetPixel(0, 0, new Color(0.065f, 0.13f, 0.12f, 0.94f));
            panelTexture.Apply();
        }

        private void OnGUI()
        {
            countdownView?.Draw(countdown);
            float debugY = countdown.InIntro ? 60f * Mathf.Min(Screen.width / 900f, Screen.height / 720f) : 18f;
            if (enableCountdown && !countdown.IsExpired && GUI.Button(new Rect(Screen.width - 198, debugY, 180, 32), "DEV  F9  →  00:00"))
                FinishCountdownNow();
            if (IsRepairMode || countdown.InIntro) return;
            InitializeStyles();
            float scale = Mathf.Clamp(Screen.width / 1280f, 0.6f, 1.5f);
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            if (firstPersonInteractionMode)
            {
                DrawInteractionInstructions();
                GUI.matrix = previous;
                return;
            }
            GUI.DrawTexture(new Rect(24, 24, 328, 137), panelTexture);
            GUI.Label(new Rect(42, 35, 300, 23), "MOM'S COMING IN 5 MINUTES", smallStyle);
            GUI.Label(new Rect(40, 61, 300, 38), "화분 파괴 테스트", titleStyle);
            string state = !planter.IsReleased ? "준비됨 · 화분을 떨어뜨려 보세요" :
                !planter.IsBroken ? "낙하 중" : planter.spill.IsPouring ? "파손됨 · 흙이 쏟아지는 중" : "도자기 조각 · 흙 · 식물 분리 완료";
            GUI.Label(new Rect(42, 108, 300, 26), state, labelStyle);
            GUI.DrawTexture(new Rect(24, height - 98, width - 48, 74), panelTexture);
            GUI.enabled = !planter.IsReleased;
            if (GUI.Button(new Rect(40, height - 83, 168, 40), "떨어뜨리기  [SPACE]", buttonStyle)) planter.Release();
            GUI.enabled = true;
            if (GUI.Button(new Rect(218, height - 83, 144, 40), "다시 놓기  [R]", buttonStyle)) ResetPlanter();
            if (GUI.Button(new Rect(372, height - 83, 166, 40), slowMotion ? "정상 속도  [TAB]" : "느리게 보기  [TAB]", buttonStyle)) SetSlowMotion(!slowMotion);
            GUI.Label(new Rect(560, height - 79, width - 590, 25), "WASD 이동  ·  마우스 오른쪽 버튼을 누른 채 둘러보기", smallStyle);
            GUI.Label(new Rect(560, height - 58, width - 590, 23), "화분 조각과 식물은 물리 오브젝트 · 흙더미는 바닥에 남습니다", smallStyle);
            GUI.matrix = previous;
        }

        private void DrawInteractionInstructions()
        {
            bool original = countdownView == null;
            bool repair = original || (interaction != null && interaction.gluePickups.Length > 0);
            float panelHeight = original ? 180 : repair ? 155 : 132;
            float offset = original ? 25 : 0;
            GUI.DrawTexture(new Rect(20, 20, original ? 370 : 340, panelHeight), panelTexture);
            if (original) GUI.Label(new Rect(34, 29, 302, 22), "MOM'S COMING IN 5 MINUTES", smallStyle);
            GUI.Label(new Rect(32, original ? 50 : 28, 306, 36), "Broken planter", titleStyle);
            string state = !planter.IsReleased ? "Press SPACE to drop the planter" :
                !planter.IsBroken ? "Planter falling..." : "Aim at a fragment and press E to pick up";
            GUI.Label(new Rect(34, 65 + offset, 302, 22), state, smallStyle);
            GUI.Label(new Rect(34, 88 + offset, 302, 20), "WASD Move   |   Mouse Look   |   E Interact", smallStyle);
            if (repair) GUI.Label(new Rect(34, original ? 135 : 111, 340, 20), "테이블: Enter 수리  |  본드 병: E 줍기", smallStyle);
            GUI.Label(new Rect(34, original ? 158 : panelHeight - 21, 340, 20), "R Reset   |   TAB Slow motion   |   ESC Cursor", smallStyle);
            if (Cursor.lockState != CursorLockMode.Locked)
                GUI.Label(new Rect(20, panelHeight + 26, 360, 24), "Click the game view to continue", labelStyle);
        }

        private void OnApplicationFocus(bool focus)
        {
            if (!focus) SetLooking(false);
        }

        private void OnDisable()
        {
            if (interaction != null) interaction.IntroActive = false;
            countdownView?.StopNotification();
            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;
            SetLooking(false);
        }

        private void OnDestroy()
        {
            if (planter != null) planter.Resetting -= ResetCountdown;
            countdownView?.Dispose();
            if (panelTexture != null) Destroy(panelTexture);
            if (interfaceFont != null) Destroy(interfaceFont);
        }
    }
}
