using StarterAssets;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Events;

namespace MomsComing.CatAI
{
    /// <summary>
    /// 고양이와의 상호작용 입력과 포획 연출을 담당하는 클래스
    /// </summary>
    [DefaultExecutionOrder(150)]
    public sealed class CatCapture : MonoBehaviour
    {
        /// <summary>
        /// 현재 손에 든 물건과 대상에 따라 실행할 행동을 구분하는 열거형
        /// </summary>
        private enum Interaction
        {
            None,
            PickUpTreat,
            ReturnTreat,
            OfferTreat,
            Grab
        }

        [SerializeField] private CatRoaming cat;
        [SerializeField] private HouseCatInteraction house;
        [SerializeField] private SmirkMotion motion;
        [SerializeField] private CharacterController player;
        [SerializeField] private Camera playerCamera;
        [SerializeField] private Transform bodyTarget;
        [SerializeField] private LayerMask blockers;
        [SerializeField, Min(0.1f)] private float reach = 0.98f;
        [SerializeField, Min(0.1f)] private float steadySeconds = 0.65f;

        [Header("포획 중 몸부림")]
        [SerializeField] private Vector3 heldOffset = new Vector3(0f, -.32f, .69f);
        [SerializeField, Min(0.1f)] private float captureSeconds = 0.65f;
        [Tooltip("고양이가 잡힌 순간부터 빠져나가기까지 걸리는 시간")]
        [SerializeField, Min(0.1f)] private float holdSeconds = 5f;
        [Tooltip("목표 가닥 수. House_Cat에서는 한 번의 포획 안에 모아야 함")]
        [SerializeField, Min(1)] private int targetFurAmount = 30;
        [Tooltip("한 번 뽑을 때 얻는 최소 가닥 수와 최대 가닥 수")]
        [SerializeField] private Vector2Int furPerPluck = new Vector2Int(2, 4);
        [SerializeField, Range(0f, 10f)] private float shakeDegrees = 3.5f;
        [Tooltip("고양이가 머리를 치는 순간 아래로 꺾이는 시점 각도")]
        [SerializeField, Range(0f, 20f)] private float releaseHitDegrees = 9f;
        [SerializeField, Range(0f, 0.45f)] private float releaseKnockback = 0.28f;
        [SerializeField] private Transform strikePaw;
        [SerializeField] private UnityEvent onFurPlucked = new UnityEvent();

        [Header("간식")]
        [SerializeField] private Transform treatPacket;
        [SerializeField, Min(0.1f)] private float treatReach = 1.6f;

        private StarterAssetsInputs playerInputs;
        private Interaction interaction;
        private bool holdingTreat;
        private float hintStartedAt = float.NegativeInfinity;
        private const float RestHintSeconds = 2.5f;
        private const float TotalHintSeconds = 5.5f;
        private bool readyToCatch;
        private float steadyTime;
        private bool caught;
        private bool previousLookEnabled;
        private Quaternion cameraRestRotation;
        private Quaternion cameraAtWindup;
        private Vector3 cameraRestPosition;
        private Vector3 playerAtCapture;
        private int collectedFur;
        private int furAtCaptureStart;
        private float resultUntil;
        private float elapsed;
        private const float WindupSeconds = 0.28f;
        private const float SwipeSeconds = 0.14f;
        private const float ContactSeconds = 0.14f;
        private const float DropSeconds = 0.38f;
        private static readonly Vector3 RaisedPaw = new Vector3(0.29f, 0.5f, 0.17f);
        private static readonly Vector3 ExtendedPaw = new Vector3(-0.11f, 0.36f, 0.52f);
        private bool striking;
        private bool madeContact;
        private Pose contactPose;
        private Pose landingPose;
        private bool landingOnPerch;
        private Pose pawRestPose;
        private Vector3 pawRestScale;
        private Vector3 startPosition;
        private Quaternion startRotation;
        private GUIStyle messageStyle;
        private Font messageFont;

        /// <summary>
        /// 플레이어가 츄르를 집어 손에 들고 있는지 반환하는 프로퍼티
        /// </summary>
        internal bool IsHoldingTreat => isActiveAndEnabled == true && holdingTreat == true;
        internal bool IsCaught => caught;
        internal Transform Treat => house && house.Serving ? house.Serving : treatPacket;
        internal float Progress => collectedFur / (float)targetFurAmount;
        internal float Remaining => Mathf.Max(0, holdSeconds - elapsed);
        internal bool Gathering => caught && !striking;
        internal bool Ready => readyToCatch;
        int focusFrame = -2;

        // House_Cat uses the house reticle for selection and input. Only accumulate
        // steady aim once per frame even if a caller refreshes focus before acting.
        internal string FocusCat(bool packet)
        {
            if (!isActiveAndEnabled || caught) return null;
            if (focusFrame < Time.frameCount - 1) steadyTime = 0;
            RefreshInteraction(focusFrame == Time.frameCount ? 0 : Time.deltaTime, packet);
            focusFrame = Time.frameCount;
            if (packet)
            {
                if (interaction == Interaction.ReturnTreat) return "[E] 츄르 반납";
                if (interaction != Interaction.PickUpTreat) return null;
                return house.Serving ? "[E] 츄르 꺼내기" : "[E] 츄르 집기";
            }
            if (interaction == Interaction.OfferTreat) return "[E] 츄르 주기";
            if (interaction != Interaction.Grab) return null;
            return readyToCatch ? "[E] 지금 잡기!" : "[E] 잡기 시도하기";
        }

        private void Awake()
        {
            if (cat == null || player == null || playerCamera == null)
            {
                enabled = false;
                return;
            }
            playerInputs = player.GetComponent<StarterAssetsInputs>();
            if (strikePaw != null)
            {
                pawRestPose = new Pose(strikePaw.localPosition, strikePaw.localRotation);
                pawRestScale = strikePaw.localScale;
            }
        }

        private void LateUpdate()
        {
            if (caught == true)
            {
                if (striking == true)
                {
                    PresentReleaseStrike(Time.deltaTime);
                }
                else
                {
                    PresentCapture(Time.deltaTime);
                }
                return;
            }

            if (house) return;
            RefreshInteraction(Time.deltaTime);
            if (Keyboard.current == null || Keyboard.current.eKey.wasPressedThisFrame == false)
            {
                return;
            }
            UseFocused();
        }

        internal void UseFocused()
        {
            // 한 번의 입력은 표시된 행동 하나에만 사용함
            switch (interaction)
            {
                case Interaction.PickUpTreat:
                    if (!house || !house.Serving)
                    {
                        treatPacket.SetParent(playerCamera.transform, true);
                        treatPacket.SetLocalPositionAndRotation(new Vector3(0.17f, -0.14f, 0.49f), Quaternion.Euler(-55f, -12f, 0f));
                    }
                    holdingTreat = true;
                    if (house) house.TakeTreat();
                    break;
                case Interaction.ReturnTreat:
                    Treat.gameObject.SetActive(false);
                    holdingTreat = false;
                    break;
                case Interaction.OfferTreat:
                    if (cat.TryAcceptTreat() == true)
                    {
                        Treat.gameObject.SetActive(false);
                        holdingTreat = false;
                        hintStartedAt = float.NegativeInfinity;
                    }
                    break;
                case Interaction.Grab:
                    AttemptGrab();
                    break;
                default:
                    return;
            }
            // 츄르를 건넨 프레임에도 빈손의 잡기 안내를 바로 표시함
            if (!house) RefreshInteraction(0f);
            else interaction = Interaction.None;
        }

        /// <summary>
        /// 현재 행동과 포획 가능 여부를 같은 시점의 상태로 갱신하는 메서드
        /// </summary>
        private void RefreshInteraction(float deltaTime, bool packet = false)
        {
            Vector3 body = cat.transform.position + Vector3.up * 0.3f;
            // 먹이를 주고 받을 때는 자세 변화에 흔들리지 않는 같은 몸통 지점을 사용함
            if (holdingTreat == false && cat.IsEatingTreat == false && bodyTarget != null)
            {
                body = bodyTarget.position;
            }
            interaction = ResolveInteraction(body, packet);
            if (interaction == Interaction.Grab && cat.IsRestingQuietly == true && player.isGrounded == true
                && Vector3.ProjectOnPlane(player.velocity, Vector3.up).sqrMagnitude <= 0.04f)
            {
                steadyTime += deltaTime;
            }
            else
            {
                steadyTime = 0f;
            }
            readyToCatch = interaction == Interaction.Grab && cat.CanBeCaught == true
                && (cat.HasTreatOpening == true || steadyTime >= steadySeconds);
        }

        /// <summary>
        /// 손에 든 츄르와 눈앞 대상의 거리 및 시야로 현재 행동을 결정하는 메서드
        /// </summary>
        private Interaction ResolveInteraction(Vector3 body, bool packet)
        {
            if (caught == true || player.enabled == false || player.gameObject.activeInHierarchy == false)
            {
                return Interaction.None;
            }
            Vector3 hand = player.transform.TransformPoint(player.center);
            float handDistanceSquared = (body - hand).sqrMagnitude;
            if (house && house.Serving && packet)
            {
                if ((treatPacket.position-hand).sqrMagnitude > treatReach*treatReach) return Interaction.None;
                return holdingTreat ? Interaction.ReturnTreat : Interaction.PickUpTreat;
            }
            if (holdingTreat == true)
            {
                if (cat.CanAcceptTreat == true && CanReachWithTreat(body) == true && CanSeeBody(body) == true)
                {
                    return Interaction.OfferTreat;
                }
                return Interaction.None;
            }
            if (treatPacket != null && treatPacket.gameObject.activeInHierarchy == true
                && (!house || packet)
                && (treatPacket.position - hand).sqrMagnitude <= treatReach * treatReach
                && Vector3.Angle(playerCamera.transform.forward, treatPacket.position - playerCamera.transform.position) <= 16f
                && (house || HasClearReach(playerCamera.transform.position, treatPacket.position)))
            {
                return Interaction.PickUpTreat;
            }
            float grabReach = reach;
            if (cat.IsEatingTreat == true)
            {
                grabReach = Mathf.Max(reach, treatReach);
            }
            if (cat.CanAttemptGrab == true && handDistanceSquared <= grabReach * grabReach && CanSeeBody(body) == true
                && HasClearReach(hand, body) == true)
            {
                return Interaction.Grab;
            }
            return Interaction.None;
        }

        /// <summary>
        /// 잡기 결과에 따라 실패 대사를 시작하거나 고양이를 품에 안는 메서드
        /// </summary>
        private void AttemptGrab()
        {
            if (readyToCatch == false || cat.TryCapture() == false)
            {
                steadyTime = 0f;
                cat.StartleOnMissedGrab();
                readyToCatch = false;
                // 고양이가 달아나 잡기 안내가 사라져도 아이의 대사는 끝까지 표시함
                hintStartedAt = Time.time;
                return;
            }

            caught = true;
            if (house)
            {
                collectedFur = 0;
                house.SetCapturing(true);
            }
            furAtCaptureStart = collectedFur;
            readyToCatch = false;
            steadyTime = 0f;
            elapsed = 0f;
            resultUntil = 0f;
            hintStartedAt = float.NegativeInfinity;
            if (playerInputs != null)
            {
                // 이동과 중력은 유지하고 이미 입력된 회전량만 비움
                previousLookEnabled = playerInputs.cursorInputForLook;
                playerInputs.cursorInputForLook = false;
                playerInputs.LookInput(Vector2.zero);
            }
            Transform view = playerCamera.transform;
            cameraRestPosition = view.localPosition;
            playerAtCapture = player.transform.position;
            cameraRestRotation = view.localRotation;
            startPosition = view.InverseTransformPoint(transform.position);
            startRotation = Quaternion.Inverse(view.rotation) * transform.rotation;
        }

        /// <summary>
        /// 츄르를 든 손에서 몸통까지 거리와 장애물을 확인하는 메서드
        /// </summary>
        internal bool CanReachWithTreat(Vector3 target)
        {
            Vector3 hand = player.transform.TransformPoint(player.center);
            return (target - hand).sqrMagnitude <= treatReach * treatReach && HasClearReach(hand, target) == true;
        }

        /// <summary>
        /// 대상이 화면 안에 있고 시야가 가리지 않았는지 확인하는 메서드
        /// </summary>
        private bool CanSeeBody(Vector3 target)
        {
            Vector3 screen = playerCamera.WorldToViewportPoint(target);
            if (screen.z <= 0f || screen.x < 0f || screen.x > 1f || screen.y < 0f || screen.y > 1f)
            {
                return false;
            }
            return HasClearReach(playerCamera.transform.position, target);
        }

        /// <summary>
        /// 시선이나 손의 경로가 벽과 가구에 막히지 않았는지 확인하는 메서드
        /// </summary>
        private bool HasClearReach(Vector3 origin, Vector3 target)
        {
            Vector3 offset = target - origin;
            return gameObject.scene.GetPhysicsScene().Raycast(origin, offset.normalized, out RaycastHit hit,
                offset.magnitude, blockers, QueryTriggerInteraction.Ignore) == false;
        }

        /// <summary>
        /// 고양이를 들어 올리고 품에서 몸부림치는 움직임과 털 획득 결과를 표시하는 메서드
        /// </summary>
        private void PresentCapture(float deltaTime)
        {
            elapsed += deltaTime;
            if (elapsed >= holdSeconds)
            {
                BeginReleaseStrike();
                return;
            }

            float progress = Mathf.Clamp01(elapsed / captureSeconds);
            float lift = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress / 0.72f));
            Vector3 held = motion ? heldOffset : new Vector3(0f, -0.47f, 0.92f);
            // 안기기 시작하면 좌우로 몸을 비틀고 주기적으로 크게 퍼덕이게 함
            float burst = lift * (motion ? .34f : 1f) * (0.60f + 0.40f * Mathf.Sin(elapsed * 5.2f));
            float twist = Mathf.Sin(elapsed * 23f) * burst;
            float kick = Mathf.Sin(elapsed * 31f) * burst;
            Transform view = playerCamera.transform;
            // 몸을 크게 비트는 박자에 맞춰 시점이 밀리고 원래 각도로 돌아오게 함
            view.localRotation = cameraRestRotation * Quaternion.Euler(-kick * shakeDegrees, -twist * shakeDegrees, twist * shakeDegrees * 0.5f);
            Vector3 position = Vector3.Lerp(startPosition, held, lift) + new Vector3(twist * 0.09f, kick * 0.055f, 0f);
            Quaternion rotation = Quaternion.Slerp(startRotation, Quaternion.Euler(-8f, 165f, 0f), lift)
                * Quaternion.Euler(kick * 16f, twist * 24f, -twist * 35f);
            transform.SetPositionAndRotation(view.TransformPoint(position), view.rotation * rotation);

            if ((!house || Cursor.lockState == CursorLockMode.Locked) &&
                Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame == true)
            {
                CollectFur();
            }
        }

        /// <summary>
        /// 한 번 뽑은 털을 누적하고 목표량을 처음 채우면 완료를 알리는 메서드
        /// </summary>
        private void CollectFur()
        {
            if (!Gathering || collectedFur >= targetFurAmount || (house && !house.CanGather))
            {
                return;
            }
            // 포획이 끝나도 누적량은 유지하고 남은 목표량까지만 더함
            int amount = Random.Range(furPerPluck.x, furPerPluck.y + 1);
            collectedFur += Mathf.Min(amount, targetFurAmount - collectedFur);
            if (collectedFur == targetFurAmount)
            {
                if (house) house.Award();
                BeginReleaseStrike();
                onFurPlucked.Invoke();
            }
        }

        /// <summary>
        /// 털 뽑기 입력을 끝내고 현재 자세에서 마지막 앞발질을 시작하는 메서드
        /// </summary>
        private void BeginReleaseStrike()
        {
            if (motion) motion.Strike();
            striking = true;
            elapsed = 0f;
            Transform view = playerCamera.transform;
            cameraAtWindup = view.localRotation;
            startPosition = view.InverseTransformPoint(transform.position);
            startRotation = Quaternion.Inverse(view.rotation) * transform.rotation;
        }

        /// <summary>
        /// 앞발을 들어 보인 뒤 화면 중심을 향해 휘두르고 접촉 순간을 확정하는 메서드
        /// </summary>
        private void PresentReleaseStrike(float deltaTime)
        {
            elapsed += deltaTime;
            Transform view = playerCamera.transform;
            if (madeContact == true)
            {
                PresentLanding();
                return;
            }
            float windup = Mathf.SmoothStep(0f, 1f, elapsed / WindupSeconds);
            // Cinemachine updates between frames. Keep the swipe in the same view as the
            // struggle and recoil, including when the player was looking down to grab.
            if (house) view.localRotation = Quaternion.Slerp(cameraAtWindup, cameraRestRotation, windup);
            float swipe = Mathf.Clamp01((elapsed - WindupSeconds) / SwipeSeconds);
            float swing = swipe * swipe;
            Vector3 position = Vector3.Lerp(startPosition, motion ? new Vector3(.04f, -.27f, .74f) : new Vector3(0.05f, -0.37f, 1.08f), windup);
            position = Vector3.Lerp(position, motion ? new Vector3(0f, -.20f, .51f) : new Vector3(0f, -0.36f, 0.90f), swing);
            Quaternion rotation = Quaternion.Slerp(startRotation, Quaternion.Euler(-6f, 165f, 12f), windup);
            rotation = Quaternion.Slerp(rotation, Quaternion.Euler(0f, 180f, 0f), swing);
            PoseStrikePaw(Vector3.Lerp(RaisedPaw * windup, ExtendedPaw, swing));
            transform.SetPositionAndRotation(view.TransformPoint(position), view.rotation * rotation);
            if (swipe >= 1f)
            {
                // 접촉 자세를 월드 좌표에 남겨 카메라가 밀려날 때 고양이와 실제 거리가 벌어지게 함
                contactPose = new Pose(transform.position, transform.rotation);
                landingPose = cat.GetReleasePose(out landingOnPerch);
                madeContact = true;
                if (motion) motion.Drop();
                elapsed = 0f;
                RestoreLookInput();
            }
        }

        /// <summary>
        /// 어깨에 붙은 앞발이 목표 지점까지 뻗도록 기본 도형을 회전하고 늘리는 메서드
        /// </summary>
        private void PoseStrikePaw(Vector3 offset)
        {
            if (strikePaw == null)
            {
                return;
            }
            Vector3 restLimb = pawRestPose.rotation * Vector3.down * pawRestScale.y;
            Vector3 limb = restLimb + offset;
            strikePaw.SetLocalPositionAndRotation(pawRestPose.position + offset * 0.5f,
                Quaternion.FromToRotation(restLimb, limb) * pawRestPose.rotation);
            strikePaw.localScale = new Vector3(pawRestScale.x, limb.magnitude, pawRestScale.z);
        }

        /// <summary>
        /// 타격 반동을 보여준 뒤 고양이를 접촉 자세에서 실제 착지 위치까지 내려보내는 메서드
        /// </summary>
        private void PresentLanding()
        {
            // 처음에는 뒤로 빠르게 튕기고 고양이와 떨어진 뒤에는 천천히 시점을 복구함
            float recoil = Mathf.SmoothStep(0f, 1f, elapsed / 0.055f)
                * (1f - Mathf.SmoothStep(0f, 1f, (elapsed - 0.085f) / 0.32f));
            float angle = releaseHitDegrees * recoil;
            Vector3 kick = cameraRestRotation * Vector3.back * (releaseKnockback * recoil);
            playerCamera.transform.SetLocalPositionAndRotation(RestPosition() + kick,
                cameraRestRotation * Quaternion.Euler(angle, 0f, -angle * 0.3f));

            float drop = Mathf.Clamp01((elapsed - ContactSeconds) / DropSeconds);
            PoseStrikePaw(ExtendedPaw * (1f - Mathf.SmoothStep(0f, 1f, drop)));
            Vector3 position = Vector3.Lerp(contactPose.position, landingPose.position, drop);
            position.y = Mathf.Lerp(contactPose.position.y, landingPose.position.y, drop * drop);
            transform.SetPositionAndRotation(position, Quaternion.Slerp(contactPose.rotation, landingPose.rotation, drop));
            if (drop >= 1f)
            {
                ReleaseCat();
                resultUntil = Time.time + 2f;
            }
        }

        private Vector3 RestPosition()
        {
            // House_Cat's Cinemachine camera is a world root. The player can
            // still move during the capture and must not snap back on release.
            return house && player && !playerCamera.transform.parent
                ? cameraRestPosition + (player.transform.position - playerAtCapture)
                : cameraRestPosition;
        }

        private void OnValidate()
        {
            furPerPluck.x = Mathf.Clamp(furPerPluck.x, 1, int.MaxValue - 1);
            furPerPluck.y = Mathf.Clamp(furPerPluck.y, furPerPluck.x, int.MaxValue - 1);
        }

        /// <summary>
        /// 포획을 끝내고 시점과 마우스 입력을 복구한 뒤 고양이를 놓아주는 메서드
        /// </summary>
        private void ReleaseCat()
        {
            caught = false;
            striking = false;
            if (playerCamera != null)
            {
                playerCamera.transform.SetLocalPositionAndRotation(RestPosition(), cameraRestRotation);
            }
            if (madeContact == false)
            {
                RestoreLookInput();
            }
            PoseStrikePaw(Vector3.zero);
            if (cat != null)
            {
                if (madeContact == true)
                {
                    cat.ReleaseFromCapture(collectedFur > furAtCaptureStart, landingPose, landingOnPerch);
                }
                else
                {
                    cat.ReleaseFromCapture(collectedFur > furAtCaptureStart);
                }
            }
            madeContact = false;
            if (house)
            {
                collectedFur = 0;
                interaction = Interaction.None;
                house.SetCapturing(false);
            }
        }

        /// <summary>
        /// 몸부림 중 잠갔던 마우스 시점 입력을 복구하는 메서드
        /// </summary>
        private void RestoreLookInput()
        {
            if (playerInputs != null)
            {
                playerInputs.LookInput(Vector2.zero);
                playerInputs.cursorInputForLook = previousLookEnabled;
            }
        }

        private void OnDisable()
        {
            steadyTime = 0f;
            interaction = Interaction.None;
            readyToCatch = false;
            hintStartedAt = float.NegativeInfinity;
            resultUntil = 0f;
            if (caught == true)
            {
                ReleaseCat();
            }
        }

        private void OnGUI()
        {
            float hintAge = Time.time - hintStartedAt;
            bool showHint = caught == false && hintAge < TotalHintSeconds;
            bool showResult = !house && Time.time < resultUntil;
            if (house && !showHint) return;
            if (striking == true || (interaction == Interaction.None && caught == false && showHint == false && showResult == false))
            {
                return;
            }
            if (messageStyle == null)
            {
                messageFont = Font.CreateDynamicFontFromOSFont(
                    new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR" }, 24);
                messageStyle = new GUIStyle(GUI.skin.box)
                {
                    alignment = TextAnchor.MiddleCenter,
                    font = messageFont,
                    fontSize = 22,
                    wordWrap = true
                };
            }
            float center = Screen.width * 0.5f;
            float row = Screen.height * 0.72f;
            messageStyle.normal.textColor = Color.white;
            if (caught == true || showResult == true)
            {
                string notice = $"고양이를 놓쳤다!   모은 털 {collectedFur}/{targetFurAmount}가닥";
                if (collectedFur >= targetFurAmount)
                {
                    notice = $"털을 뽑았다!   {collectedFur}/{targetFurAmount}가닥";
                }
                else if (caught == true && striking == false)
                {
                    notice = $"좌클릭 연타   모은 털 {collectedFur}/{targetFurAmount}가닥   {holdSeconds - elapsed:0.0}초";
                }
                GUI.Box(new Rect(center - 210f, row, 420f, 46f), notice, messageStyle);
                row += 48f;
            }
            if (!house && interaction == Interaction.Grab)
            {
                string text = "[E] 잡기 시도하기";
                if (readyToCatch == true)
                {
                    text = "[E] 지금 잡기!";
                    messageStyle.normal.textColor = new Color(1f, 0.86f, 0.42f);
                }
                GUI.Box(new Rect(center - 108f, row, 216f, 46f), text, messageStyle);
                row += 48f;
                messageStyle.normal.textColor = Color.white;
            }
            if (!house && interaction == Interaction.OfferTreat)
            {
                GUI.Box(new Rect(center - 118f, row, 236f, 44f), "[E] 츄르 주기", messageStyle);
            }
            else if (!house && interaction == Interaction.PickUpTreat)
            {
                GUI.Box(new Rect(center - 118f, row, 236f, 44f), "[E] 츄르 집기", messageStyle);
            }
            if (showHint == true)
            {
                string line = "아이   “앗, 놀랐나 봐. 쉴 때 살금살금 다가가 볼까?”";
                if (house) line = "아이   “쉬고 있을 때 Ctrl을 누르고 살금살금 다가가 보자.”";
                if (hintAge >= RestHintSeconds && treatPacket != null && treatPacket.gameObject.activeInHierarchy == true)
                {
                    line = "아이   “츄르라면 좋아할 텐데… 하나 줘 볼까?”";
                    if (house && house.Serving) line = "아이   “소파 위 츄르통에서 하나 더 꺼내 볼까?”";
                }
                else if (hintAge >= RestHintSeconds)
                {
                    line = "아이   “간식은 다 썼네… 다음엔 누워서 쉴 때까지 기다려 보자.”";
                }
                float width = Mathf.Min(670f, Screen.width - 20f);
                float height = messageStyle.CalcHeight(new GUIContent(line), width) + 10f;
                GUI.Box(new Rect(center - width * 0.5f, Screen.height * 0.60f - height, width, height), line, messageStyle);
            }
        }

        private void OnDestroy()
        {
            if (messageFont != null)
            {
                Destroy(messageFont);
            }
        }
    }
}
