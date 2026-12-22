using System.Collections;
using Home;
using MomsComing.PlanterPrototype;
using StarterAssets;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MomsComing.MomAI
{
    /// <summary>One house round: accident, incoming message, five minutes, entrance and conversation.</summary>
    [DefaultExecutionOrder(150), DisallowMultipleComponent]
    public sealed class HouseMomSequence : MonoBehaviour
    {
        [Header("House references (resolved from the scene when empty)")]
        public HousePlanters planters;
        public HouseRepair repair;
        public HouseOpenings openings;
        public GameObject momPrefab;
        public MomCinematicDialogueView dialogue;
        [Header("Entrance blocking, in world coordinates")]
        public bool automaticEntrancePositions = true;
        public Vector3 playerWaitingPosition = new Vector3(0, 0, 0);
        public Vector3 momOutsidePosition = new Vector3(0, 0, 0);
        public Vector3 momInsidePosition = new Vector3(0, 0, 0);
        [Min(.1f)] public float walkSpeed = 1.15f;
        public bool promptApiKeyOnStart = true;
        [Tooltip("엄마가 확인 방문과 루틴을 직접 걸어가서 하고, 플레이어 시점이 따라간다. 끄면 대사로만 처리한다.")]
        public bool momActsInHouse = true;
        public bool showTestingControls = true;
        public PlanterCountdown countdown = new PlanterCountdown();

        public bool ArrivalStarted { get; private set; }
        public bool MomEntered { get; private set; }
        public int FinalSuspicion { get; private set; }
        public GameObject MomInstance => mom;

        HouseCutPlayer cuts;
        HouseKickoff kickoff;
        GameMenu menu;
        double clockTime;
        PlanterCountdownView clockView;
        GameObject mom;
        Animator animator;
        BreakablePlanter roundHero;
        bool ownsControls, wasMoving, wasTracking, wasLooking, wasCursorLocked, wasVisible;
        bool windowWasOpened, pausedForKey;
        CursorLockMode previousLock;
        Vector3 vacuumHome;
        RobotVacuumDrive vacuum;
        readonly System.Collections.Generic.List<Renderer> hiddenCarriedRenderers = new();
        readonly System.Collections.Generic.List<MomsComing.CatAI.CatCapture> pausedCaptures = new();
        float previousTimeScale = 1f;

        void Start()
        {
            if (!planters) planters = FindAnyObjectByType<HousePlanters>();
            if (!repair && planters) repair = planters.repair;
            if (!openings) openings = FindAnyObjectByType<HouseOpenings>();
            if (!dialogue) dialogue = GetComponent<MomCinematicDialogueView>();
            if (!dialogue) dialogue = gameObject.AddComponent<MomCinematicDialogueView>();
            if (!planters || !repair || !openings || !openings.Entrance || !momPrefab)
            {
                Debug.LogError("HouseMomSequence requires the house, repair controls, entrance and Mom_Expressions prefab.", this);
                enabled = false;
                return;
            }
            _ = GameplaySuspicionManager.Instance;
            if (automaticEntrancePositions) ResolveEntrancePositions();
            clockView = new PlanterCountdownView(gameObject);
            mom = Instantiate(momPrefab, momOutsidePosition, Quaternion.identity, transform);
            mom.name = "Mom · entrance and conversation";
            animator = mom.GetComponentInChildren<Animator>();
            if (animator) animator.applyRootMotion = false;
            mom.SetActive(false);
            vacuum = FindAnyObjectByType<RobotVacuumDrive>();
            if (vacuum) vacuumHome = vacuum.transform.position;
            roundHero = planters.Hero;
            menu = FindAnyObjectByType<GameMenu>();
            cuts = GetComponent<HouseCutPlayer>();
            if (cuts) dialogue.ConversationEnded += EndRound;
            kickoff = planters.kickoff;
            if (kickoff && kickoff.isActiveAndEnabled)
            {
                BlockGameplay(true);
                kickoff.Begin(planters);
            }
            if (promptApiKeyOnStart)
            {
                BlockGameplay(true);
                dialogue.ShowApiKeyPrompt();
                PauseForKey(true);
            }
        }

        void Update()
        {
            if (clockView == null || (menu && menu.IsOpen)) return;
            // Repair can change timeScale. Only an explicit pause should stop the round clock.
            clockTime += Time.unscaledDeltaTime;
#if ENABLE_INPUT_SYSTEM
            var keys = Keyboard.current;
            if (keys?.f9Key.wasPressedThisFrame == true) FinishCountdownNow();
#if UNITY_EDITOR || DEBUG
            if (!ArrivalStarted && countdown.InIntro && keys?.f8Key.wasPressedThisFrame == true)
            {
                countdown.SkipIntro(clockTime);
                clockView.StopNotification();
            }
#endif
#else
            if (Input.GetKeyDown(KeyCode.F9)) FinishCountdownNow();
#endif
            if (ArrivalStarted)
            {
                PauseForKey(false);
                BlockGameplay(true);
                return;
            }
            // RestartRound replaces the runtime hero; repairs keep the same hero and clock.
            if (roundHero != planters.Hero)
            {
                roundHero = planters.Hero;
                countdown.Reset();
                clockView.StopNotification();
                windowWasOpened = false;
                if (vacuum) vacuum.ResetUsage();
            }
            if (openings.LivingWindow && openings.LivingWindow.IsOpen) windowWasOpened = true;
            bool keyPrompt = dialogue.IsKeyPromptVisible;
            PauseForKey(keyPrompt);
            if (!keyPrompt && kickoff && kickoff.InProgress) kickoff.Advance();
            if (!keyPrompt && (countdown.Current != PlanterCountdown.Phase.Waiting || (roundHero && roundHero.IsBroken)))
            {
                var before = countdown.Current;
                countdown.Tick(clockTime);
                if (before != PlanterCountdown.Phase.Message && countdown.Current == PlanterCountdown.Phase.Message)
                    clockView.Notify();
            }
            if (countdown.IsExpired)
            {
                StartArrival();
                return;
            }
            BlockGameplay(keyPrompt || countdown.InIntro || (kickoff && kickoff.InProgress));
        }

        void ResolveEntrancePositions()
        {
            var entrance = openings.Entrance;
            entrance.SetOpen(false, true);
            var panel = entrance.panels[0].part;
            var renderer = panel.GetComponentInChildren<Renderer>();
            Vector3 threshold = renderer ? renderer.bounds.center : panel.position;
            float floor = repair.movement.transform.position.y;
            threshold.y = floor;
            // Use the closed door's thin horizontal axis: FBX local axes use Blender's Z-up.
            Vector3 inward;
            if (renderer)
            {
                var size = renderer.bounds.size;
                inward = size.x < size.z ? Vector3.right : Vector3.forward;
                if (Vector3.Dot(inward, planters.table.position - threshold) < 0) inward = -inward;
            }
            else
                inward = Vector3.ProjectOnPlane(planters.table.position - threshold, Vector3.up).normalized;
            playerWaitingPosition = threshold + inward * 2.8f;
            momOutsidePosition = threshold - inward * 1.25f;
            // 문짝이 닫힐 때 쓸고 지나가는 범위(문 폭) 밖까지 들어와 선다.
            momInsidePosition = threshold + inward * 1.5f;
        }

        /// <summary>Available from F9, the on-screen button, UnityEvents and the component context menu.</summary>
        [ContextMenu("Finish Countdown Now (F9)")]
        public void FinishCountdownNow()
        {
            if (!Application.isPlaying || ArrivalStarted) return;
            if (planters) roundHero = planters.Hero;
            countdown.FinishNow();
            clockView?.StopNotification();
        }

        void StartArrival()
        {
            if (ArrivalStarted) return;
            ArrivalStarted = true;
            // CatCapture.OnDisable releases a held cat, which would normally start a chase.
            foreach (var cat in FindObjectsByType<CatAI.CatRoaming>(FindObjectsInactive.Include))
                if (cat.gameObject.scene == gameObject.scene) cat.SuppressForMomArrival();
            if (kickoff) kickoff.Finish();
            FinalSuspicion = GameplaySuspicionManager.Instance.CaptureForConversation();
            // Aborting restores the repair camera and controls before entrance takes ownership.
            if (repair.Controller.IsActive) repair.Controller.AbortRepair();
            foreach (var capture in FindObjectsByType<MomsComing.CatAI.CatCapture>(FindObjectsInactive.Exclude))
                if (capture.enabled)
                {
                    pausedCaptures.Add(capture);
                    capture.enabled = false;
                }
            BlockGameplay(false);
            PauseForKey(false);
            var snapshot = HouseMomStateCapture.Capture(planters, repair, openings, vacuum, vacuumHome,
                windowWasOpened, vacuum && vacuum.RanThisRound);
            if (vacuum) vacuum.enabled = false;
            dialogue.Configure(snapshot, FinalSuspicion);
            BlockGameplay(true);
            var character = repair.movement.GetComponent<CharacterController>();
            bool enabledBefore = character && character.enabled;
            if (character) character.enabled = false;
            var root = repair.movement.transform;
            Vector3 door = (momOutsidePosition + momInsidePosition) * .5f;
            Vector3 direction = door - playerWaitingPosition;
            direction.y = 0;
            root.SetPositionAndRotation(playerWaitingPosition, Quaternion.LookRotation(direction));
            if (character) character.enabled = enabledBefore;
            // Keep the established doorway framing while Cinemachine is suspended.
            Camera camera = repair.house.viewCamera;
            foreach (var carried in camera.GetComponentsInChildren<Renderer>())
                if (carried.enabled)
                {
                    hiddenCarriedRenderers.Add(carried);
                    carried.enabled = false;
                }
            camera.orthographic = false;
            Vector3 eye = playerWaitingPosition + Vector3.up * 1.15f; // 아이 눈높이
            camera.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(door + Vector3.up * 1.45f - eye));
            Physics.SyncTransforms();
            StartCoroutine(EnterHouse());
        }

        IEnumerator EnterHouse()
        {
            var entrance = openings.Entrance;
            entrance.SetOpen(false, true);
            entrance.shortcut = UnityEngine.InputSystem.Key.None;
            if (cuts) yield return cuts.Play(cuts.arrival,repair.house.viewCamera);
            SoundManager.Play(Cue.DoorUnlock);
            dialogue.SetSubtitle("[현관문 잠금이 풀리는 소리]");
            yield return new WaitForSeconds(.65f);
            entrance.Open();
            // Let the leaf clear the doorway before the character crosses its plane.
            while (entrance.IsMoving) yield return null;
            mom.transform.SetPositionAndRotation(momOutsidePosition,
                Quaternion.LookRotation(momInsidePosition - momOutsidePosition));
            mom.SetActive(true);
            if (animator)
            {
                animator.speed = 1f;
                animator.Play("Walk", 0, 0);
            }
            dialogue.SetSubtitle("엄마  ·  엄마 왔다~");
            var eye = repair.house.viewCamera.transform;
            var waitingEye = playerWaitingPosition + Vector3.up * 1.15f;
            var approach = momInsidePosition - momOutsidePosition;
            while (Vector3.Distance(mom.transform.position, momInsidePosition) > .015f)
            {
                mom.transform.position = Vector3.MoveTowards(mom.transform.position, momInsidePosition,
                    walkSpeed * Time.deltaTime);
                if (cuts)
                {
                    float progress = Vector3.Distance(mom.transform.position, momOutsidePosition) / approach.magnitude;
                    float dolly = Mathf.Sin(Mathf.PI * progress);
                    Vector3 position = waitingEye - (approach.normalized * .23f + Vector3.up * .13f) * dolly;
                    var target = mom.transform.position + Vector3.up * Mathf.Lerp(1.24f, 1.50f, progress);
                    eye.SetPositionAndRotation(position, Quaternion.LookRotation(target - position));
                }
                yield return null;
            }
            Vector3 towardPlayer = playerWaitingPosition - mom.transform.position;
            towardPlayer.y = 0;
            Quaternion facing = Quaternion.LookRotation(towardPlayer);
            while (Quaternion.Angle(mom.transform.rotation, facing) > 1f)
            {
                mom.transform.rotation = Quaternion.RotateTowards(mom.transform.rotation, facing,
                    220f * Time.deltaTime);
                yield return null;
            }
            // 귀가 인사는 편하게 선 자세로 한다. 목 긋기(Threatening)는 위협·분노 때만 쓴다.
            if (animator) new MomAnimatorBridge(animator).Play(MomPose.Idle);
            // 엄마가 문 앞을 완전히 벗어나고 돌아선 다음에 문을 닫는다.
            yield return new WaitForSeconds(.3f);
            entrance.Close();
            while (entrance.IsMoving) yield return null;
            MomEntered = true;
            if (momActsInHouse) dialogue.SetDirector(CreateDirector());
            yield return new WaitForSeconds(.45f);
            dialogue.BeginConversation();
        }

        /// <summary>엄마가 직접 걸어가서 확인하게 하고, 플레이어 시점이 엄마를 따라가게 한다.</summary>
        MomActionDirector CreateDirector()
        {
            if (!mom.GetComponent<MomWalker>()) mom.AddComponent<MomWalker>();
            var director = mom.GetComponent<MomActionDirector>();
            if (!director) director = mom.AddComponent<MomActionDirector>();
            ItemReceiver basket = null, trash = null;
            foreach (var receiver in FindObjectsByType<ItemReceiver>(FindObjectsSortMode.None))
            {
                if (receiver.Kind == ReceiverKind.LaundryBasket) basket = receiver;
                else if (receiver.Kind == ReceiverKind.TrashBin) trash = receiver;
            }
            director.Setup(new MomActionDirector.House
            {
                planters = planters,
                repair = repair,
                openings = openings,
                household = repair.house,
                vacuum = vacuum,
                laundryBasket = basket,
                trashBin = trash
            }, repair.house.viewCamera, playerWaitingPosition);
            return director;
        }

        void EndRound(Ending ending)
        {
            dialogue.ConversationEnded -= EndRound;
            StartCoroutine(ShowEnding(ending));
        }

        IEnumerator ShowEnding(Ending ending)
        {
            // Keep the two intermediate verdicts and their authored lines distinct.
            if (ending == Ending.Caught || ending == Ending.Happy)
            {
                dialogue.enabled = false;
                if (ending == Ending.Caught) SoundManager.Play(Cue.FinalScolding);
                yield return cuts.Play(ending == Ending.Happy ? cuts.happy : cuts.failure, repair.house.viewCamera,
                    holdLastFrame: menu != null);
            }
            else yield return new WaitForSeconds(2.5f);
            if (menu) menu.ReturnAfterEnding();
        }

        void PauseForKey(bool value)
        {
            if (pausedForKey == value) return;
            pausedForKey = value;
            if (value) { previousTimeScale = Time.timeScale; Time.timeScale = 0; }
            else Time.timeScale = previousTimeScale;
        }

        void BlockGameplay(bool block)
        {
            if (!repair || (!block && !ownsControls)) return;
            var inputs = repair.inputs;
            if (block && !ownsControls)
            {
                wasMoving = repair.movement && repair.movement.enabled;
                wasTracking = repair.cameraBrain && repair.cameraBrain.enabled;
                wasCursorLocked = inputs && inputs.cursorLocked;
                wasLooking = inputs && inputs.cursorInputForLook;
                wasVisible = Cursor.visible;
                previousLock = Cursor.lockState;
            }
            ownsControls = block;
            if (repair.movement) repair.movement.enabled = !block && wasMoving;
            if (repair.cameraBrain) repair.cameraBrain.enabled = !block && wasTracking;
            if (repair.house) repair.house.IntroActive = block;
            if (inputs)
            {
                inputs.cursorLocked = !block && wasCursorLocked;
                inputs.cursorInputForLook = !block && wasLooking;
                inputs.move = inputs.look = Vector2.zero;
                inputs.jump = inputs.sprint = false;
            }
            Cursor.lockState = block ? CursorLockMode.None : previousLock;
            Cursor.visible = block ? dialogue && (dialogue.IsKeyPromptVisible || dialogue.IsConversationActive) &&
                dialogue.enabled : wasVisible;
        }

        void OnGUI()
        {
            if (menu && menu.IsOpen) return;
            if (!ArrivalStarted) clockView?.Draw(countdown);
#if UNITY_EDITOR || DEBUG
            if (!showTestingControls || ArrivalStarted) return;
            var oldColor = GUI.backgroundColor;
            GUI.backgroundColor = new Color(.60f, .91f, .76f);
            float debugY = countdown.InIntro ? 60f * Mathf.Min(Screen.width / 900f, Screen.height / 720f) : 18f;
            if (GUI.Button(new Rect(Screen.width - 210, debugY, 192, 34), "DEV   F9   →   00:00")) FinishCountdownNow();
            GUI.backgroundColor = oldColor;
#endif
        }

        void OnDisable()
        {
            StopAllCoroutines();
            if (dialogue) dialogue.ConversationEnded -= EndRound;
            if (cuts) cuts.Stop();
            PauseForKey(false);
            BlockGameplay(false);
            foreach (var carried in hiddenCarriedRenderers)
                if (carried) carried.enabled = true;
            hiddenCarriedRenderers.Clear();
            foreach (var capture in pausedCaptures)
                if (capture) capture.enabled = true;
            pausedCaptures.Clear();
            clockView?.StopNotification();
        }

        void OnDestroy()
        {
            clockView?.Dispose();
            if (mom) Destroy(mom);
        }
    }
}
