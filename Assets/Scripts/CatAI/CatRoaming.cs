using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;
using System.Collections.Generic;

namespace MomsComing.CatAI
{
    /// <summary>
    /// 고양이의 기본 행동과 이동 상태를 관리하는 클래스
    /// </summary>
    public sealed class CatRoaming : MonoBehaviour
    {
        /// <summary>
        /// 고양이가 현재 수행하는 행동을 구분하는 열거형
        /// </summary>
        internal enum State
        {
            Roaming,
            PausingOnFloor,
            ApproachingFurniture,
            JumpingUp,
            Perching,
            JumpingDown,
            ReturningToBed,
            LyingDown,
            Watching,
            Angry,
            Fleeing,
            ApproachingTreat,
            EatingTreat,
            Captured
        }

        #region 행동 상태와 바닥 이동

        [Header("이동 지점")]
        [SerializeField] private Transform[] floorPoints;

        [Header("배회 설정")]
        [SerializeField, Min(1)] private int walksPerVisit = 2;
        [SerializeField, Min(0.1f)] private float walkSpeed = 2f;
        [SerializeField, Min(0.1f)] private float acceleration = 3.5f;
        [SerializeField, Min(0.1f)] private float deceleration = 4.5f;
        [SerializeField, Min(1f)] private float turnSpeed = 220f;
        [SerializeField, Min(0f)] private float floorRestSeconds = 0.4f;

        private State state;
        private float stateTime;
        private int floorIndex;
        private int floorsVisited;
        private Vector3 destination;
        private NavMeshPath groundPath;
        private Vector3[] corners;
        private int cornerIndex;
        private float currentSpeed;

        #endregion

        #region 가구 탐색과 도약

        [Header("가구 설정")]
        [SerializeField] private LayerMask furnitureLayers;
        [SerializeField, Min(0.1f)] private float furnitureSearchRadius = 8f;
        [SerializeField, Range(0, 100)] private int climbChancePercent = 60;
        [SerializeField, Min(0.1f)] private float jumpSeconds = 0.65f;
        [SerializeField, Min(0f)] private float jumpArcHeight = 1.1f;
        [SerializeField, Min(0f)] private float perchRestSeconds = 1.5f;

        private Collider[] furnitureHits = new Collider[8];
        private readonly HashSet<CatClimbSpot> furnitureCandidates = new HashSet<CatClimbSpot>();
        private Vector3 approachPosition;
        private Vector3 perchPosition;
        private Vector3 jumpOrigin;

        #endregion

        #region 휴식과 모델 자세

        [Header("휴식 설정")]
        [SerializeField] private Transform bedSpot;
        [SerializeField] private CatRestArea restArea;
        internal float RestPrivacyRadius => restPrivacyRadius;
        [SerializeField] private Transform modelRoot;
        [SerializeField] private SmirkMotion motion;
        [FormerlySerializedAs("bedRestSeconds")]
        [SerializeField, Min(0f)] private float lyingRestSeconds = 8f;
        [SerializeField, Min(0f)] private float restIntervalSeconds = 30f;
        [SerializeField, Min(0f)] private float lyingBodyHeight = 0.24f;
        [SerializeField, Min(0.1f)] private float restPrivacyRadius = 1.4f;

        private float nextRestTime;
        private bool resumeFurniture;
        private Vector3 standingPosition;
        private Quaternion standingRotation;
        private Vector3 standingScale;

        #endregion

        #region 츄르와 포획

        [Header("츄르")]
        [SerializeField, Min(0.1f)] private float treatApproachSpeed = 0.8f;
        [SerializeField, Min(1f)] private float eatingSeconds = 4f;
        [SerializeField, Min(0f)] private float afterTreatSeconds = 15f;

        private CatCapture capture;
        private float treatEffectUntil;
        private float nextTreatPathTime;
        private Vector3 lastTreatTarget;
        private Vector3 captureOrigin;
        private Quaternion captureFacing;

        #endregion

        #region 경계와 분노 및 도주

        [Header("분노와 도주 설정")]
        [SerializeField] private CatAlert alert;
        [SerializeField] private GameObject angerCue;
        [SerializeField, Min(0.1f)] private float angerSeconds = 0.55f;
        [SerializeField, Min(0.1f)] private float fleeSpeed = 6.8f;
        [SerializeField, Min(0.1f)] private float fleeAcceleration = 18f;
        [SerializeField, Min(1f)] private float fleeTurnSpeed = 600f;
        [SerializeField, Min(0f), Tooltip("도주 중 회전할 때 유지할 목표 속도(m/s). 0이면 기존 회전 방식을 사용합니다.")]
        private float minimumFleeTurnSpeed;
        [SerializeField, Min(0f), Tooltip("도주 중 공중 동작 재생 배속. 0이면 준비와 착지 동작을 포함한 전체 클립을 재생합니다.")]
        private float fleeJumpRate;
        [SerializeField, Min(0.1f)] private float safeDistance = 4.8f;
        [SerializeField] private CatClimbSpot escapeTable;
        [SerializeField, Range(0, 100), Tooltip("도주 중 원탁과 다른 가구에 모두 점프할 수 있을 때 원탁을 선택할 확률")]
        private int escapeTableChancePercent = 45;

        [SerializeField, Min(0.1f)] private float watchSpeed = 0.75f;
        [SerializeField, Min(0f)] private float minimumFleeSeconds = 7f;
        [SerializeField] private string hissKey = "Cat.Hiss";
        private SoundLoop pawSteps;
        private bool landed;
        private float nextMeow;
        [SerializeField] private CatMessImpact messImpact;

        private bool angerPending;
        private bool escapeFromPerch;
        private float nextEscapeCheck;
        private bool watchingOnPerch;
        private float watchSide;
        private bool escaping;
        private bool tookOffEscaping;
        internal bool ReactionsSuppressed => alert && alert.IsSuppressed;
        private bool KeepRunningThroughTurns => escaping && minimumFleeTurnSpeed > 0f;
        private bool RunningJump => escaping && motion && fleeJumpRate > 0f;
        private float escapeTime;
        private int groundLegsBeforeClimb;
        private CatClimbSpot climbTarget;
        private CatClimbSpot lastClimbed;
        private const float JumpRadius = 0.23f;
        private readonly RaycastHit[] jumpHits = new RaycastHit[8];
        private bool landSideways;

        #endregion

        /// <summary>
        /// 경계를 완전히 푼 채 누워 있어 잡기 준비가 가능한지 반환하는 프로퍼티
        /// </summary>
        public bool IsRestingQuietly => isActiveAndEnabled == true && state == State.LyingDown
            && escaping == false && angerPending == false && alert != null && alert.HasPlayer == true && alert.IsCalm == true;

        /// <summary>
        /// 휴식 표정에 사용할 누운 상태의 경계 여부를 반환하는 프로퍼티
        /// </summary>
        public bool IsRestingOnGuard => state == State.LyingDown && alert != null && alert.IsWary == true;

        private bool IsJumping => state == State.JumpingUp || state == State.JumpingDown;
        private bool IsChaseTarget => state == State.Fleeing || IsJumping;
        internal bool AllowsCloseApproach => state == State.LyingDown || IsEatingTreat ||
            (capture && capture.IsHoldingTreat) || Time.time < treatEffectUntil;

        public bool HasTreatOpening => CanAttemptGrab && !escaping && !IsJumping &&
            (IsEatingTreat || Time.time < treatEffectUntil);

        public bool CanBeCaught => CanAttemptGrab && (IsChaseTarget || IsRestingQuietly || HasTreatOpening);

        /// <summary>
        /// 고양이가 츄르를 먹고 있는지 반환하는 프로퍼티
        /// </summary>
        public bool IsEatingTreat => state == State.EatingTreat;

        /// <summary>
        /// 바닥에서 간식을 받아먹을 수 있는 상태인지 반환하는 프로퍼티
        /// </summary>
        public bool CanAcceptTreat => CanAttemptGrab && !escaping && !IsEatingTreat
            && state != State.JumpingUp && state != State.JumpingDown && state != State.Perching
            && (state != State.Watching || watchingOnPerch == false);

        /// <summary>
        /// 건넨 츄르를 받아 경계도를 평소 수준으로 낮추고 먹기를 시작하는 메서드
        /// </summary>
        public bool TryAcceptTreat()
        {
            if (CanAcceptTreat == false)
            {
                return false;
            }
            alert.SettleAfterTreat();
            EnterState(State.EatingTreat);
            return true;
        }

        /// <summary>
        /// 고양이가 잡기 시도에 반응할 수 있는 상태인지 반환하는 프로퍼티
        /// </summary>
        public bool CanAttemptGrab => isActiveAndEnabled == true && !ReactionsSuppressed && alert != null && alert.HasPlayer == true
            && (IsChaseTarget || (!escaping && !angerPending && state != State.Angry && state != State.Captured
                && (!restArea || !restArea.ShouldStartle(alert.PlayerPosition))));

        /// <summary>
        /// 가까이에서 빗나간 잡기 시도에 놀라 분노하거나 착지 직후 반응하게 하는 메서드
        /// </summary>
        public void StartleOnMissedGrab()
        {
            if (CanAttemptGrab == false)
            {
                return;
            }
            alert.Startle();
            ReactToAlert();
        }

        /// <summary>
        /// 포획 상태를 확정하고 고양이의 자율 이동을 끝내는 메서드
        /// </summary>
        public bool TryCapture()
        {
            if (CanBeCaught == false)
            {
                return false;
            }
            // If no safe release point can be found, never restore a mid-air pose.
            captureOrigin = IsJumping ? approachPosition : transform.position;
            escaping = false;
            angerPending = false;
            climbTarget = null;
            captureFacing = transform.rotation;
            escapeFromPerch = state == State.Perching || (state == State.Watching && watchingOnPerch == true);
            EnterState(State.Captured);
            return true;
        }

        /// <summary>
        /// 품에서 내려갈 때 사용할 착지 자세와 가구 위 착지 여부를 구하는 메서드
        /// </summary>
        internal Pose GetReleasePose(out bool onPerch)
        {
            // 바닥을 찾지 못하면 잡히기 전 위치와 가구에서 뛰어내릴 경로를 사용함
            Vector3 heldPosition = transform.position;
            onPerch = escapeFromPerch;
            if (alert != null && alert.HasPlayer == true)
            {
                Vector3 feet = alert.PlayerPosition;
                NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = CatRoomNavigation.AgentTypeId, areaMask = NavMesh.AllAreas };
                if (NavMesh.SamplePosition(feet, out NavMeshHit floor, 2f, filter) == true)
                {
                    Vector3 forward = Vector3.ProjectOnPlane(heldPosition - feet, Vector3.up).normalized;
                    if (forward.sqrMagnitude < 0.01f)
                    {
                        forward = captureFacing * Vector3.forward;
                    }
                    // 벽이나 가구에 막히면 옆이나 뒤에서 착지할 공간을 찾음
                    for (int index = 0; index < 4; index++)
                    {
                        Vector3 direction = Quaternion.Euler(0f, 90f * index, 0f) * forward;
                        Vector3 target = floor.position + direction * 0.9f;
                        if (NavMesh.Raycast(floor.position, target, out _, filter) == false
                            && NavMesh.SamplePosition(target, out NavMeshHit landing, 0.25f, filter) == true)
                        {
                            onPerch = false;
                            return new Pose(landing.position, Quaternion.LookRotation(direction));
                        }
                    }
                }
            }
            return new Pose(captureOrigin, captureFacing);
        }

        /// <summary>
        /// 착지 연출이 중단되면 가까운 안전 지점에 바로 내려놓는 메서드
        /// </summary>
        public void ReleaseFromCapture(bool furWasCollected)
        {
            if (state == State.Captured)
            {
                Pose landing = GetReleasePose(out bool onPerch);
                ReleaseFromCapture(furWasCollected, landing, onPerch);
            }
        }

        /// <summary>
        /// 내려오는 동작이 끝난 착지 지점에서 경계 또는 도주를 시작하는 메서드
        /// </summary>
        internal void ReleaseFromCapture(bool furWasCollected, Pose landing, bool onPerch)
        {
            if (state != State.Captured)
            {
                return;
            }
            transform.SetPositionAndRotation(landing.position, landing.rotation);
            SoundManager.PlayAt(Cue.CatLand, landing.position);
            if (ReactionsSuppressed)
            {
                EnterState(onPerch ? State.Perching : State.PausingOnFloor);
                return;
            }
            escapeFromPerch = onPerch;
            treatEffectUntil = 0f;
            if (furWasCollected == true && alert != null)
            {
                alert.BecomeWaryAfterPluck();
                BeginWatching(escapeFromPerch);
                escapeFromPerch = false;
                return;
            }
            if (alert != null && alert.HasPlayer == true)
            {
                alert.Startle();
            }
            StartEscape();
        }

        private void Start()
        {
            if (HasRoute() == false)
            {
                Debug.LogWarning("배회 지점 두 곳 이상을 연결해야 함", this);
                enabled = false;
                return;
            }

            if (modelRoot != null)
            {
                standingPosition = modelRoot.localPosition;
                standingRotation = modelRoot.localRotation;
                standingScale = modelRoot.localScale;
            }

            groundPath = new NavMeshPath();
            if (restArea) nextRestTime = Time.time + Random.Range(.1f, .5f) * restIntervalSeconds;
            capture = GetComponent<CatCapture>();
            floorIndex = Random.Range(0, floorPoints.Length);
            BeginMove(State.Roaming, floorPoints[floorIndex].position);
        }

        bool restingForKickoff;

        internal void RestForKickoff(Vector3 bed, Vector3 landing)
        {
            restingForKickoff = true;
            transform.SetPositionAndRotation(bed, Quaternion.LookRotation(Vector3.ProjectOnPlane(landing-bed,Vector3.up)));
            EnterState(State.LyingDown);
        }

        internal void JumpFromTable(Vector3 landing)
        {
            if (!restingForKickoff) return;
            restingForKickoff = false;
            var filter = new NavMeshQueryFilter { agentTypeID = CatRoomNavigation.AgentTypeId, areaMask = NavMesh.AllAreas };
            if (NavMesh.SamplePosition(landing, out var floor, .5f, filter)) landing = floor.position;
            SoundManager.PlayAt(Cue.CatAnnoyed, transform.position);
            BeginMove(State.JumpingDown, landing);
        }

        internal void SuppressForMomArrival()
        {
            if (alert) alert.SuppressForArrival();
            if (pawSteps) pawSteps.Stop();
            if (!string.IsNullOrEmpty(hissKey)) SoundManager.Instance?.StopSFX(hissKey, gameObject);
            escaping = false;
            angerPending = false;
            climbTarget = null;
            currentSpeed = 0f;
            if (state == State.Angry || state == State.Fleeing || state == State.Watching)
            {
                bool perched = state == State.Angry ? escapeFromPerch : state == State.Watching && watchingOnPerch;
                EnterState(perched ? State.Perching : State.PausingOnFloor);
                escapeFromPerch = false;
            }
        }

        private void LateUpdate()
        {
            if (restingForKickoff || state == State.Captured)
            {
                return;
            }
            // 플레이어의 Update 이동이 끝난 뒤 같은 프레임의 실제 속도를 읽음
            if (!ReactionsSuppressed && alert != null && alert.HasPlayer == true)
            {
                alert.Observe(Time.deltaTime, state == State.LyingDown);
                ReactToAlert();
            }
            Vector3 previous = transform.position;
            bool wasEscaping = escaping;
            if (escaping == true)
            {
                escapeTime += Time.deltaTime;
            }
            bool inFlight = IsJumping;
            AdvanceState(Time.deltaTime);
            if (!inFlight && !IsJumping && Time.deltaTime > 0f &&
                (transform.position - previous).sqrMagnitude > .01f * Time.deltaTime * Time.deltaTime)
                SoundLoop.Refresh(ref pawSteps, this, escaping ? Cue.CatRun : Cue.CatWalk, spatial: true);
            if (ReactionsSuppressed) return;
            if (messImpact) messImpact.CheckTable(previous, transform.position);
            if ((escaping == true || wasEscaping == true) && messImpact != null)
            {
                messImpact.PushAlong(previous, transform.position);
            }
        }

        /// <summary>
        /// 경계도에 따라 평소 행동을 중단하고 플레이어를 주시하거나 분노하는 메서드
        /// </summary>
        private void ReactToAlert()
        {
            if (state == State.Angry || escaping == true)
            {
                return;
            }

            // Proximity also counts when the player is standing still or sneaking.
            if (restArea && !IsJumping && restArea.ShouldStartle(alert.PlayerPosition)) alert.Startle();
            if (alert.IsAngry == true)
            {
                angerPending = true;
            }
            // 공중에서는 분노를 기억하고 발이 바닥이나 발판에 닿은 뒤 반응함
            if (state == State.JumpingUp || state == State.JumpingDown)
            {
                return;
            }
            if (angerPending == true)
            {
                angerPending = false;
                escapeFromPerch = state == State.Perching || (state == State.Watching && watchingOnPerch == true);
                EnterState(State.Angry);
                if (capture != null) capture.NoteScare();
            }
            else if (capture != null && capture.IsHoldingTreat == true && IsEatingTreat == false)
            {
                if (state == State.Perching || (state == State.Watching && watchingOnPerch == true))
                {
                    BeginMove(State.JumpingDown, approachPosition);
                }
                else if (state != State.ApproachingTreat)
                {
                    EnterState(State.ApproachingTreat);
                    corners = System.Array.Empty<Vector3>();
                    cornerIndex = 0;
                    nextTreatPathTime = 0f;
                }
            }
            else if (alert.IsWary == true && state != State.Watching && state != State.LyingDown && IsEatingTreat == false)
            {
                BeginWatching(state == State.Perching);
            }
        }

        /// <summary>
        /// 현재 위치에 맞춰 플레이어를 살피며 옆걸음치는 경계를 시작하는 메서드
        /// </summary>
        private void BeginWatching(bool onPerch)
        {
            watchingOnPerch = onPerch;
            watchSide = Random.value < 0.5f ? -1f : 1f;
            EnterState(State.Watching);
        }

        /// <summary>
        /// 현재 행동의 완료 조건을 확인하고 다음 상태로 전환하는 메서드
        /// </summary>
        private void AdvanceState(float deltaTime)
        {
            stateTime += deltaTime;
            // Roll the time once. If the player is nearby, keep walking and check again
            // without picking another destination or moving the cushion.
            if (restArea && Time.time >= nextRestTime &&
                (state == State.Roaming || state == State.PausingOnFloor || state == State.ApproachingFurniture) &&
                (!alert || !alert.HasPlayer || (alert.IsCalm && !restArea.Contains(alert.PlayerPosition))))
            {
                resumeFurniture = state == State.ApproachingFurniture;
                TryBeginRest();
                return;
            }
            switch (state)
            {
                case State.Roaming:
                    if (Walk(deltaTime) == true)
                    {
                        floorsVisited++;
                        EnterState(State.PausingOnFloor);
                    }
                    break;

                case State.PausingOnFloor:
                    if (stateTime >= floorRestSeconds)
                    {
                        if (floorsVisited >= walksPerVisit)
                        {
                            floorsVisited = 0;
                            VisitFurnitureOrResumeWalk();
                        }
                        else
                        {
                            BeginNextWalk();
                        }
                    }
                    break;

                case State.ApproachingFurniture:
                    if (Walk(deltaTime) == true)
                    {
                        // 도약 지점에 도착한 순간 한 번만 결정하고 휴식 중에는 다시 뽑지 않음
                        if (Random.Range(0, 100) < climbChancePercent)
                        {
                            BeginMove(State.JumpingUp, perchPosition);
                        }
                        else if (restArea)
                        {
                            BeginNextWalk();
                        }
                        else
                        {
                            TryBeginRest();
                        }
                    }
                    break;

                case State.JumpingUp:
                    if (Jump(deltaTime) == true)
                    {
                        if (RunningJump)
                        {
                            TryEscapeJump();
                            if (state == State.JumpingDown) break;
                        }
                        EnterState(State.Perching);
                        nextEscapeCheck = 0f;
                    }
                    break;

                case State.Perching:
                    if (escaping == true)
                    {
                        // 막힌 착지 지점은 짧게 비켜서며 다른 각도로 다시 확인함
                        if (stateTime >= nextEscapeCheck)
                        {
                            nextEscapeCheck = stateTime + 0.15f;
                            TryEscapeJump();
                        }
                        if (state == State.Perching)
                        {
                            StepOnPerch(deltaTime);
                        }
                    }
                    else if (stateTime >= perchRestSeconds)
                    {
                        BeginMove(State.JumpingDown, approachPosition);
                    }
                    break;

                case State.JumpingDown:
                    if (Jump(deltaTime) == true)
                    {
                        if (escaping == true)
                        {
                            if (RunningJump)
                                currentSpeed = Mathf.Max(currentSpeed, fleeSpeed * .8f);
                            EnterState(State.Fleeing);
                            corners = System.Array.Empty<Vector3>();
                            cornerIndex = 0;
                            nextEscapeCheck = 0f;
                            break;
                        }
                        // 휴식 자리가 없는 기존 씬에서는 착지 직후 배회를 재개함
                        if (!restArea && bedSpot != null && modelRoot != null && Time.time >= nextRestTime)
                        {
                            BeginMove(State.ReturningToBed, bedSpot.position);
                        }
                        else
                        {
                            BeginNextWalk();
                        }
                    }
                    break;

                case State.ReturningToBed:
                    if (Walk(deltaTime) == true && TurnTowards(bedSpot.forward, deltaTime) == true)
                    {
                        TryBeginRest();
                    }
                    break;

                case State.LyingDown:
                    // 경계 중에는 누운 자세를 유지하고 분노 한계에 닿으면 경계 처리에서 일어남
                    if (stateTime >= lyingRestSeconds && (alert == null || alert.HasPlayer == false || alert.IsCalm == true))
                    {
                        if (restArea && resumeFurniture) BeginMove(State.ApproachingFurniture, approachPosition);
                        else BeginNextWalk();
                    }
                    break;

                case State.Watching:
                    if (alert.HasPlayer == false || alert.IsCalm == true)
                    {
                        if (watchingOnPerch == true)
                        {
                            EnterState(State.Perching);
                        }
                        else
                        {
                            BeginNextWalk();
                        }
                    }
                    else
                    {
                        StepWhileWatching(deltaTime);
                    }
                    break;

                case State.Angry:
                    if (alert.HasPlayer == true)
                    {
                        TurnTowards(alert.PlayerPosition - transform.position, deltaTime);
                    }
                    if (stateTime >= angerSeconds)
                    {
                        StartEscape();
                    }
                    break;

                case State.Fleeing:
                    Flee(deltaTime);
                    break;

                case State.ApproachingTreat:
                    ApproachTreat(deltaTime);
                    break;

                case State.EatingTreat:
                    if (stateTime >= eatingSeconds && alert.HasPlayer == true)
                    {
                        treatEffectUntil = Time.time + afterTreatSeconds;
                    }
                    if (stateTime >= eatingSeconds || alert.HasPlayer == false)
                    {
                        BeginNextWalk();
                    }
                    else
                    {
                        TurnTowards(alert.PlayerPosition - transform.position, deltaTime);
                    }
                    break;
            }
        }

        /// <summary>
        /// 움직이는 플레이어에게 바닥 경로로 접근한 뒤 츄르를 받을 자리에서 기다리는 메서드
        /// </summary>
        private void ApproachTreat(float deltaTime)
        {
            if (capture.IsHoldingTreat == false || alert.HasPlayer == false)
            {
                BeginNextWalk();
                return;
            }
            Vector3 target = alert.PlayerPosition;
            bool targetMoved = (target - lastTreatTarget).sqrMagnitude >= 0.04f;
            if (Time.time >= nextTreatPathTime && (targetMoved == true || corners.Length == 0))
            {
                nextTreatPathTime = Time.time + 0.3f;
                lastTreatTarget = target;
                NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = CatRoomNavigation.AgentTypeId, areaMask = NavMesh.AllAreas };
                corners = System.Array.Empty<Vector3>();
                cornerIndex = 1;
                if (NavMesh.SamplePosition(target, out NavMeshHit feet, 1.5f, filter) == true
                    && TryGroundPath(feet.position, out corners) == true && corners.Length > 1)
                {
                    // 마지막 경로 구간에서 손이 닿는 만큼 물러서 플레이어와 겹치지 않게 함
                    int last = corners.Length - 1;
                    Vector3 stop = Vector3.MoveTowards(corners[last], corners[last - 1], 0.95f);
                    if (capture.CanReachWithTreat(stop + Vector3.up * 0.3f) == true)
                    {
                        corners[last] = stop;
                    }
                }
            }
            if (Walk(deltaTime) == true)
            {
                currentSpeed = 0f;
                TurnTowards(target - transform.position, deltaTime);
            }
        }

        /// <summary>
        /// 휴식 자리에 플레이어가 기다리고 있으면 지나치고 안전하면 눕는 메서드
        /// </summary>
        private void TryBeginRest()
        {
            bool playerIsWaiting = alert != null && alert.HasPlayer == true
                && (restArea ? restArea.Contains(alert.PlayerPosition)
                    : (alert.PlayerPosition - transform.position).sqrMagnitude <= restPrivacyRadius * restPrivacyRadius);
            if (Time.time < nextRestTime || playerIsWaiting == true)
            {
                BeginNextWalk();
                return;
            }
            EnterState(State.LyingDown);
        }

        /// <summary>
        /// 상태 타이머를 초기화하고 휴식의 시작과 종료에 맞춰 자세를 변경하는 메서드
        /// </summary>
        private void EnterState(State nextState)
        {
            if (motion) motion.Change(nextState, RunningJump ? fleeJumpRate : 0f);
            if (angerCue != null && (state == State.Angry || nextState == State.Angry))
            {
                angerCue.SetActive(nextState == State.Angry);
            }
            if (!motion && state == State.Angry && modelRoot != null)
            {
                modelRoot.localScale = standingScale;
                modelRoot.SetLocalPositionAndRotation(standingPosition, standingRotation);
            }
            if (nextState == State.JumpingUp || nextState == State.JumpingDown)
            {
                landed = false;
                // Cancelling flight from the player must not rewind an airborne jump.
                tookOffEscaping = escaping;
            }
            if (nextState == State.EatingTreat || (nextState == State.PausingOnFloor && Time.time >= nextMeow))
            {
                SoundManager.PlayAt(Cue.CatMeow, transform.position);
                nextMeow = Time.time + 24f;
            }
            if (nextState == State.Angry)
            {
                if (!string.IsNullOrEmpty(hissKey))
                    SoundManager.Instance?.PlayBankSFX(hissKey, gameObject, Cue.CatHiss);
                treatEffectUntil = 0f;
            }
            if (state == State.LyingDown)
            {
                nextRestTime = Time.time + restIntervalSeconds * (restArea ? Random.Range(.2f, 1f) : 1f);
                if (!motion && modelRoot != null)
                {
                    modelRoot.SetLocalPositionAndRotation(standingPosition, standingRotation);
                }
            }

            state = nextState;
            stateTime = 0f;
            if (!motion && state == State.Angry && modelRoot != null)
            {
                // 몸을 세우고 등을 높여 하악질하는 순간의 실루엣을 강조함
                modelRoot.localScale = Vector3.Scale(standingScale, new Vector3(1.12f, 1.28f, 0.86f));
                modelRoot.localRotation = standingRotation * Quaternion.Euler(-10f, 0f, 0f);
            }
            if (!motion && state == State.LyingDown && modelRoot != null)
            {
                // 이동 기준점은 휴식 자리에 두고 모델만 옆으로 눕힘
                Vector3 lyingPosition = standingPosition + Vector3.up * lyingBodyHeight;
                Quaternion lyingRotation = standingRotation * Quaternion.Euler(0f, 0f, 90f);
                modelRoot.SetLocalPositionAndRotation(lyingPosition, lyingRotation);
            }
        }

        /// <summary>
        /// 일반 배회 중 근처 가구를 각 지점의 가중치에 비례해 선택한다.
        /// </summary>
        private void VisitFurnitureOrResumeWalk()
        {
            CatClimbSpot selected = null;
            int totalWeight = 0;
            CollectFurniture();
            foreach (CatClimbSpot spot in furnitureCandidates)
            {
                totalWeight += spot.RoamWeight;
                if (Random.Range(0, totalWeight) < spot.RoamWeight)
                {
                    selected = spot;
                }
            }

            if (selected == null)
            {
                BeginNextWalk();
                return;
            }

            // 한 번 방문할 때는 같은 가구의 도약 및 착지 지점을 왕복함
            SetClimbSpot(selected);
            BeginMove(State.ApproachingFurniture, approachPosition);
        }

        private void SetClimbSpot(CatClimbSpot spot)
        {
            approachPosition = spot.ApproachPosition;
            perchPosition = LandingFor(spot);
            landSideways = spot.landSideways;
        }

        private Vector3 LandingFor(CatClimbSpot spot)
        {
            return spot == escapeTable && messImpact
                ? messImpact.TableLanding(spot.PerchPosition, JumpRadius)
                : spot.PerchPosition;
        }

        private bool CanJumpTo(CatClimbSpot spot, Vector3 origin)
        {
            bool knocksPot = spot == escapeTable && messImpact;
            Collider pot = knocksPot ? messImpact.KnockableTablePot : null;
            Collider plant = knocksPot ? messImpact.KnockableTablePlant : null;
            return IsJumpClear(gameObject.scene.GetPhysicsScene(), origin, LandingFor(spot), pot, plant);
        }

        /// <summary>
        /// 감지 레이어 안의 활성 가구를 중복 없이 모으는 메서드
        /// </summary>
        private void CollectFurniture()
        {
            PhysicsScene physicsScene = gameObject.scene.GetPhysicsScene();
            int hitCount = physicsScene.OverlapSphere(transform.position, furnitureSearchRadius, furnitureHits,
                furnitureLayers, QueryTriggerInteraction.Collide);
            // 버퍼가 가득 차면 더 넓혀 재조회해야 뒤쪽 가구도 같은 확률로 선택됨
            while (hitCount == furnitureHits.Length)
            {
                System.Array.Resize(ref furnitureHits, furnitureHits.Length * 2);
                hitCount = physicsScene.OverlapSphere(transform.position, furnitureSearchRadius, furnitureHits,
                    furnitureLayers, QueryTriggerInteraction.Collide);
            }

            furnitureCandidates.Clear();
            for (int index = 0; index < hitCount; index++)
            {
                CatClimbSpot spot = furnitureHits[index].GetComponentInParent<CatClimbSpot>();
                if (spot != null && spot.gameObject.scene == gameObject.scene && spot.IsAvailable() == true)
                {
                    furnitureCandidates.Add(spot);
                }
            }
        }

        /// <summary>
        /// 플레이어를 바라보며 바닥에서 뒷걸음치거나 가구 위를 조금씩 옮겨 다니는 메서드
        /// </summary>
        private void StepWhileWatching(float deltaTime)
        {
            Vector3 away = Vector3.ProjectOnPlane(transform.position - alert.PlayerPosition, Vector3.up).normalized;
            if (watchingOnPerch == true)
            {
                TurnTowards(-away, deltaTime);
                StepOnPerch(deltaTime);
                return;
            }
            if (away == Vector3.zero)
            {
                away = -transform.forward;
            }

            NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = CatRoomNavigation.AgentTypeId, areaMask = NavMesh.AllAreas };
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit start, 0.15f, filter) == false)
            {
                return;
            }
            // 한두 발 옆으로 옮기고 속도를 낮춰 플레이어 쪽을 살피는 리듬을 만듦
            float stride = Mathf.SmoothStep(0f, 1f, Mathf.PingPong(stateTime * 1.8f, 1f));
            for (int index = 0; index < 6; index++)
            {
                Vector3 direction = Quaternion.Euler(0f, watchSide * (78f + 60f * index), 0f) * away;
                Vector3 target = start.position + direction * 0.35f;
                if (NavMesh.Raycast(start.position, target, out NavMeshHit hit, filter) == false)
                {
                    if (restArea)
                    {
                        // Walk has no strafe cycle. Plant the feet until the turn finishes.
                        if (!TurnTowards(direction, deltaTime)) return;
                    }
                    else TurnTowards(Vector3.Lerp(-away, direction, .25f + .60f * stride), deltaTime);
                    float stepSpeed = watchSpeed * (0.12f + 0.88f * stride);
                    Vector3 next = start.position + direction * Mathf.Min(stepSpeed * deltaTime, 0.35f);
                    next.y = restArea ? FloorHeight(next) : transform.position.y;
                    transform.position = next;
                    return;
                }
            }
            TurnTowards(-away, deltaTime);
        }

        /// <summary>
        /// 발판 중심 가까이에서 옆으로 짧게 발을 옮기는 메서드
        /// </summary>
        private void StepOnPerch(float deltaTime)
        {
            if (restArea) return;
            Vector3 across = Vector3.Cross(Vector3.up, perchPosition - approachPosition).normalized;
            Vector3 target = perchPosition + across * (Mathf.Sin(stateTime * 3f) * 0.15f);
            transform.position = Vector3.MoveTowards(transform.position, target, watchSpeed * deltaTime);
        }

        /// <summary>
        /// 직전에 방문한 바닥 지점을 제외하고 새 목적지를 선택하는 메서드
        /// </summary>
        private void BeginNextWalk()
        {
            int offset = Random.Range(1, floorPoints.Length);
            floorIndex = (floorIndex + offset) % floorPoints.Length;
            BeginMove(State.Roaming, floorPoints[floorIndex].position);
        }

        /// <summary>
        /// 도약의 양 끝점을 기록하거나 바닥 목적지까지의 경로를 준비하는 메서드
        /// </summary>
        private void BeginMove(State nextState, Vector3 target)
        {
            EnterState(nextState);
            destination = target;
            jumpOrigin = transform.position;
            if (!RunningJump || !IsJumping) currentSpeed = 0f;
            if (nextState == State.JumpingUp || nextState == State.JumpingDown)
            {
                return;
            }

            // 바닥에 닿지 않거나 길이 끊긴 목적지는 건너뛰고 다음 배회 때 다시 선택함
            if (TryGroundPath(target, out corners) == false)
            {
                floorsVisited = 0;
                EnterState(State.PausingOnFloor);
            }
            cornerIndex = 1;
        }

        /// <summary>
        /// 고양이의 현재 위치에서 목적지까지 완전히 연결된 바닥 경로를 구하는 메서드
        /// </summary>
        private bool TryGroundPath(Vector3 target, out Vector3[] route)
        {
            route = System.Array.Empty<Vector3>();
            NavMeshQueryFilter filter = new NavMeshQueryFilter
            {
                agentTypeID = CatRoomNavigation.AgentTypeId,
                areaMask = NavMesh.AllAreas
            };
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit start, 0.15f, filter) == false
                || NavMesh.SamplePosition(target, out NavMeshHit end, 0.15f, filter) == false
                || NavMesh.CalculatePath(start.position, end.position, filter, groundPath) == false
                || groundPath.status != NavMeshPathStatus.PathComplete)
            {
                return false;
            }

            route = groundPath.corners;
            // Skip intermediate polygon corners only if the straight segment stays on the cat mesh.
            if (motion && route.Length > 2)
            {
                int count = 1;
                for (int i = 1; i < route.Length - 1; i++)
                    if (NavMesh.Raycast(route[count-1], route[i+1], out _, filter))
                        route[count++] = route[i];
                route[count++] = route[route.Length-1];
                System.Array.Resize(ref route, count);
            }
            // 첫 꼭짓점은 현재 위치이고 마지막 지점은 바닥이나 방석의 실제 높이에 맞춤
            if (route.Length > 1)
            {
                route[route.Length - 1] = new Vector3(end.position.x, target.y, end.position.z);
            }
            return true;
        }

        /// <summary>
        /// 가구 아래의 플레이어와 장애물을 피할 수 있는 방향으로 뛰어내리는 메서드
        /// </summary>
        private void TryEscapeJump()
        {
            NavMeshQueryFilter filter = new NavMeshQueryFilter
            {
                agentTypeID = CatRoomNavigation.AgentTypeId,
                areaMask = NavMesh.AllAreas
            };
            Vector3 offset = approachPosition - perchPosition;
            offset.y = 0f;
            PhysicsScene physicsScene = gameObject.scene.GetPhysicsScene();
            float bestDistance = -1f;
            Vector3 landing = approachPosition;
            // 달리며 멀리 뛰면 상판 가장자리와 발밑 파편을 넘을 수 있다. 좁은 곳은 기존 거리도 검사한다.
            const float runningReach = 1.45f;
            bool extend = RunningJump && offset.magnitude < runningReach;
            for (int index = 0; index < (extend ? 16 : 8); index++)
            {
                Vector3 reach = extend && index < 8 ? offset.normalized * runningReach : offset;
                Vector3 candidate = perchPosition + Quaternion.Euler(0f, (index % 8) * 45f, 0f) * reach;
                candidate.y = approachPosition.y;
                if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.15f, filter) == false)
                {
                    continue;
                }
                candidate = hit.position;
                float distance = 0f;
                if (alert.HasPlayer == true)
                {
                    distance = Mathf.Min(Vector3.Distance(candidate, alert.PlayerPosition), safeDistance) + Random.value;
                }
                if (RunningJump)
                {
                    Vector3 direction = Vector3.ProjectOnPlane(candidate - transform.position, Vector3.up).normalized;
                    distance += Vector3.Dot(transform.forward, direction) * .75f;
                }
                if (distance > bestDistance && IsJumpClear(physicsScene, transform.position, candidate) == true)
                {
                    bestDistance = distance;
                    landing = candidate;
                }
            }
            if (bestDistance >= 0f)
            {
                BeginMove(State.JumpingDown, landing);
            }
            else if (restArea && stateTime >= perchRestSeconds &&
                (!alert.HasPlayer || Vector3.ProjectOnPlane(approachPosition - alert.PlayerPosition, Vector3.up).sqrMagnitude > .8f * .8f))
            {
                // A narrow shelf may overlap the clearance sphere in every direction.
                // Retrace its authored jump if the player is clear of the takeoff spot.
                BeginMove(State.JumpingDown, approachPosition);
            }
        }

        /// <summary>
        /// 실제 도약 곡선을 따라 고양이 몸통이 닿을 장애물이 있는지 확인하는 메서드
        /// </summary>
        private bool IsJumpClear(PhysicsScene physicsScene, Vector3 origin, Vector3 landing,
            Collider movablePot = null, Collider movablePlant = null)
        {
            Vector3 bodyOffset = Vector3.up * 0.3f;
            int solidLayers = Physics.DefaultRaycastLayers;
            if (messImpact != null)
            {
                solidLayers &= ~messImpact.PropLayers.value;
            }
            Vector3 previous = origin + bodyOffset;
            for (int step = 1; step <= 8; step++)
            {
                Vector3 next = JumpPosition(origin, landing, step / 8f) + bodyOffset;
                Vector3 segment = next - previous;
                if (physicsScene.SphereCast(previous, JumpRadius, segment.normalized, out RaycastHit hit,
                    segment.magnitude, solidLayers, QueryTriggerInteraction.Ignore) == true)
                {
                    if (!movablePot || (hit.collider != movablePot && hit.collider != movablePlant)) return false;
                    // 화분과 심긴 식물 뒤에 있는 벽이나 플레이어까지 무시하지 않도록 같은 구간을 전부 확인한다.
                    int count = physicsScene.SphereCast(previous, JumpRadius, segment.normalized, jumpHits,
                        segment.magnitude, solidLayers, QueryTriggerInteraction.Ignore);
                    if (count == jumpHits.Length) return false;
                    for (int i = 0; i < count; i++)
                        if (jumpHits[i].collider != movablePot && jumpHits[i].collider != movablePlant) return false;
                }
                previous = next;
            }
            return true;
        }

        /// <summary>
        /// 배회 경로를 버리고 플레이어를 피할 경로를 처음 선택하는 메서드
        /// </summary>
        private void StartEscape()
        {
            if (ReactionsSuppressed) return;
            escaping = true;
            escapeTime = 0f;
            climbTarget = null;
            lastClimbed = null;
            groundLegsBeforeClimb = 0;
            if (escapeFromPerch == true)
            {
                EnterState(State.Perching);
            }
            else
            {
                EnterState(State.Fleeing);
            }
            escapeFromPerch = false;
            floorsVisited = 0;
            currentSpeed = 0f;
            nextEscapeCheck = 0f;
            corners = System.Array.Empty<Vector3>();
            cornerIndex = 0;
        }

        /// <summary>
        /// 추격자의 위치가 바뀌면 경로를 다시 고르고 진정할 때까지 도주하는 메서드
        /// </summary>
        private void Flee(float deltaTime)
        {
            if (alert.HasPlayer == false || (escapeTime >= minimumFleeSeconds && alert.IsCalm == true))
            {
                escaping = false;
                climbTarget = null;
                BeginNextWalk();
                return;
            }

            Vector3 threat = alert.PlayerPosition;
            threat.y = transform.position.y;
            bool arrived = cornerIndex >= corners.Length;
            if (arrived && TryBeginEscapeClimb()) return;

            // 옆에서 따라오는 동안에는 선택한 경로를 유지하고 실제 진행 방향이 막힐 때만 다시 선택함
            bool blocked = false;
            if (arrived == false && stateTime >= nextEscapeCheck)
            {
                Vector3 ahead = Vector3.MoveTowards(transform.position, corners[cornerIndex], 1.1f);
                blocked = ClearsPosition(transform.position, ahead, threat, 0.7f) == false;
            }
            if (arrived == true || blocked == true)
            {
                if (arrived == true && groundLegsBeforeClimb > 0)
                {
                    groundLegsBeforeClimb--;
                }
                nextEscapeCheck = stateTime + 0.25f;
                ChooseEscapePath(threat);
            }
            // 마지막 달리기 프레임에 도약을 시작해 다음 프레임부터 바로 공중으로 이동한다.
            if (Walk(deltaTime) && RunningJump) TryBeginEscapeClimb();
        }

        private bool TryBeginEscapeClimb()
        {
            CatClimbSpot reached = climbTarget;
            climbTarget = null;
            if (!reached || !reached.IsAvailable() || !CanJumpTo(reached, transform.position)) return false;
            SetClimbSpot(reached);
            lastClimbed = reached;
            groundLegsBeforeClimb = Random.Range(2, 4);
            BeginMove(State.JumpingUp, perchPosition);
            return true;
        }

        /// <summary>
        /// 배회 지점과 주변 바닥을 비교해 플레이어와 거리를 벌리는 경로를 선택하는 메서드
        /// </summary>
        private void ChooseEscapePath(Vector3 threat)
        {
            float bestScore = float.NegativeInfinity;
            climbTarget = null;
            Vector3[] bestRoute = System.Array.Empty<Vector3>();
            // 가구를 이용할 차례에는 도약 지점을 먼저 고르고 착지 뒤 다시 바닥을 질주함
            if (groundLegsBeforeClimb == 0)
            {
                CollectFurniture();
                Vector3[] tableRoute = null;
                float tableScore = float.NegativeInfinity;
                foreach (CatClimbSpot spot in furnitureCandidates)
                {
                    if (spot == lastClimbed && furnitureCandidates.Count > 1)
                    {
                        continue;
                    }
                    if (spot == escapeTable)
                    {
                        ConsiderEscapeTarget(spot.ApproachPosition, threat, ref tableScore, ref tableRoute, spot);
                    }
                    else if (ConsiderEscapeTarget(spot.ApproachPosition, threat, ref bestScore, ref bestRoute, spot))
                    {
                        climbTarget = spot;
                    }
                }
                if (tableRoute != null && (!climbTarget || Random.Range(0, 100) < escapeTableChancePercent))
                {
                    climbTarget = escapeTable;
                    bestRoute = tableRoute;
                }
            }
            if (climbTarget != null)
            {
                corners = bestRoute;
                cornerIndex = 1;
                return;
            }
            foreach (Transform point in floorPoints)
            {
                ConsiderEscapeTarget(point.position, threat, ref bestScore, ref bestRoute);
            }

            // 배회 지점이 전부 플레이어 쪽에 있어도 옆이나 뒤쪽의 빈 바닥으로 피할 수 있게 함
            for (int index = 0; index < 8; index++)
            {
                Vector3 offset = Quaternion.Euler(0f, index * 45f, 0f) * Vector3.forward * 2.4f;
                ConsiderEscapeTarget(transform.position + offset, threat, ref bestScore, ref bestRoute);
            }
            // 구석에서는 짧은 옆걸음 경로까지 살펴 다음 질주를 이어감
            if (bestRoute.Length == 0)
            {
                NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = CatRoomNavigation.AgentTypeId, areaMask = NavMesh.AllAreas };
                // 벽과 플레이어 사이에 몰리면 바로 앞의 열린 바닥 중 플레이어와 가장 덜 가까워지는 쪽으로 빠져나감
                for (int index = 0; index < 8; index++)
                {
                    Vector3 offset = Quaternion.Euler(0f, index * 45f, 0f) * Vector3.forward * 0.75f;
                    Vector3 target = transform.position + offset;
                    if (NavMesh.Raycast(transform.position, target, out NavMeshHit boundary, filter) == true)
                    {
                        target = Vector3.MoveTowards(boundary.position, transform.position, 0.04f);
                    }
                    if (TryGroundPath(target, out Vector3[] route) == false || route.Length < 2)
                    {
                        continue;
                    }
                    Vector3 end = route[route.Length - 1];
                    Vector3 step = end - transform.position;
                    float progress = Vector3.Dot(threat - transform.position, step) / Mathf.Max(0.0001f, step.sqrMagnitude);
                    Vector3 closest = transform.position + step * Mathf.Clamp01(progress);
                    float clearance = Vector3.Distance(closest, threat);
                    if (step.sqrMagnitude < 0.01f || ClearsPosition(transform.position, end, threat, 0.5f) == false)
                    {
                        continue;
                    }
                    float score = clearance + Vector3.Distance(end, threat);
                    if (score > bestScore)
                    {
                        bestScore = score;
                        bestRoute = route;
                    }
                }
            }
            corners = bestRoute;
            cornerIndex = 1;
            if (bestRoute.Length == 0)
            {
                currentSpeed = 0f;
            }
        }

        /// <summary>
        /// 플레이어를 가로지르는 구간을 제외하고 더 안전한 도주 후보를 보관하는 메서드
        /// </summary>
        private bool ConsiderEscapeTarget(Vector3 target, Vector3 threat, ref float bestScore, ref Vector3[] bestRoute,
            CatClimbSpot spot = null)
        {
            if (TryGroundPath(target, out Vector3[] route) == false || route.Length < 2)
            {
                return false;
            }

            float length = 0f;
            Vector3 previous = transform.position;
            for (int index = 1; index < route.Length; index++)
            {
                Vector3 next = route[index];
                next.y = threat.y;
                Vector3 segment = next - previous;
                if (ClearsPosition(previous, next, threat, 0.8f) == false)
                {
                    return false;
                }
                length += segment.magnitude;
                previous = next;
            }

            if (length < 0.2f)
            {
                return false;
            }
            // 안전한 경로 사이에서는 거리와 무작위 점수를 섞어 질주 방향이 다양해지게 함
            float score = Mathf.Min(Vector3.Distance(previous, threat), safeDistance)
                + Mathf.Min(length, 3f) * 0.35f + Random.Range(0f, 2.5f);
            // 실제 경로의 끝에서 점프가 가능한 후보만 남긴다. 이동 중 바뀐 장애물은 도착 후 다시 확인한다.
            if (score > bestScore && (!spot || CanJumpTo(spot, route[route.Length - 1])))
            {
                bestScore = score;
                bestRoute = route;
                return true;
            }
            return false;
        }

        /// <summary>
        /// 이미 가까운 경우에도 플레이어 곁에서 바깥으로 빠져나갈 수 있는지 검사하는 메서드
        /// </summary>
        private static bool ClearsPosition(Vector3 from, Vector3 to, Vector3 player, float radius)
        {
            Vector3 segment = Vector3.ProjectOnPlane(to - from, Vector3.up);
            Vector3 offset = Vector3.ProjectOnPlane(player - from, Vector3.up);
            float fraction = Mathf.Clamp01(Vector3.Dot(offset, segment) / Mathf.Max(segment.sqrMagnitude, 0.0001f));
            float clearance = (offset - segment * fraction).magnitude;
            return clearance + 0.025f >= Mathf.Min(radius, offset.magnitude);
        }

        /// <summary>
        /// 경로의 회전 각도와 남은 거리에 맞춰 가감속하고 도착 여부를 반환하는 메서드
        /// </summary>
        private bool Walk(float deltaTime)
        {
            if (cornerIndex >= corners.Length)
            {
                return true;
            }

            Vector3 corner = corners[cornerIndex];
            // 이미 계산한 경로 위에 새 장애물이 놓였으면 도착으로 처리하기 전에 우회로를 구함
            NavMeshQueryFilter filter = new NavMeshQueryFilter { agentTypeID = CatRoomNavigation.AgentTypeId, areaMask = NavMesh.AllAreas };
            if (NavMesh.Raycast(transform.position, corner, out NavMeshHit boundary, filter) == true
                && Vector3.Distance(boundary.position, corner) > 0.025f)
            {
                if (state == State.Fleeing)
                {
                    ChooseEscapePath(alert.PlayerPosition);
                }
                else if (TryGroundPath(corners[corners.Length - 1], out corners) == true && corners.Length > 1)
                {
                    cornerIndex = 1;
                }
                else
                {
                    BeginNextWalk();
                }
                return false;
            }
            if (restArea) corner.y = transform.position.y;
            Vector3 offset = corner - transform.position;
            Vector3 direction = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
            if (!TurnTowards(direction, deltaTime) && restArea && !KeepRunningThroughTurns)
            {
                currentSpeed = 0f;
                return false;
            }
            float speedLimit = walkSpeed;
            float speedIncrease = acceleration;
            float braking = deceleration;
            if (state == State.ApproachingTreat)
            {
                speedLimit = treatApproachSpeed;
            }
            if (state == State.Fleeing)
            {
                speedLimit = fleeSpeed;
                speedIncrease = fleeAcceleration;
                braking = fleeAcceleration;
            }

            // 급한 모퉁이와 최종 지점에 가까워질수록 남은 제동 거리에 맞춰 속도를 줄임
            float cornerSpeed = 0f;
            if (escaping == true)
            {
                cornerSpeed = speedLimit * 0.8f;
            }
            if (cornerIndex + 1 < corners.Length)
            {
                Vector3 exitDirection = (corners[cornerIndex + 1] - corner).normalized;
                cornerSpeed = speedLimit * Mathf.Clamp01(Vector3.Dot(direction, exitDirection));
            }

            float brakingSpeed = Mathf.Sqrt(cornerSpeed * cornerSpeed + 2f * braking * offset.magnitude);
            float alignment = Mathf.Clamp01(Vector3.Dot(transform.forward, direction));
            if (direction == Vector3.zero)
            {
                alignment = 1f;
            }
            if (escaping == true)
            {
                alignment = Mathf.Max(0.35f, alignment);
            }
            float targetSpeed = Mathf.Min(speedLimit * alignment, brakingSpeed);
            if (KeepRunningThroughTurns)
                targetSpeed = Mathf.Max(targetSpeed, Mathf.Min(minimumFleeTurnSpeed, speedLimit));
            float rate = speedIncrease;
            if (targetSpeed < currentSpeed)
            {
                rate = braking;
            }
            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, rate * deltaTime);
            // 도주 중에는 모퉁이를 건너뛰지 않고 남은 이동 거리를 다음 구간에 사용한다.
            float remaining = currentSpeed * deltaTime;
            Vector3 next = transform.position;
            while (true)
            {
                float distance = Vector3.Distance(next, corner);
                next = Vector3.MoveTowards(next, corner, remaining);
                if (next != corner) break;
                cornerIndex++;
                if (!KeepRunningThroughTurns || cornerIndex >= corners.Length) break;
                remaining -= distance;
                if (remaining <= 0f) break;
                corner = corners[cornerIndex];
                if (restArea) corner.y = next.y;
            }
            if (restArea) next.y = FloorHeight(next);
            transform.position = next;
            return cornerIndex >= corners.Length;
        }

        // The living room floor is level. Only raise the paws over the fixed cushion.
        private float FloorHeight(Vector3 position)
        {
            if (!bedSpot) return 0f;
            float distance = Vector3.ProjectOnPlane(position - bedSpot.position, Vector3.up).magnitude;
            return Mathf.Lerp(bedSpot.position.y, bedSpot.parent.position.y,
                Mathf.SmoothStep(0f, 1f, (distance - .21f) / .27f));
        }

        /// <summary>
        /// 수평 목표 방향을 향해 초당 회전 각도를 제한하고 정렬 여부를 반환하는 메서드
        /// </summary>
        private bool TurnTowards(Vector3 direction, float deltaTime)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.000001f)
            {
                return true;
            }

            Quaternion target = Quaternion.LookRotation(direction);
            float rotationSpeed = turnSpeed;
            if (escaping == true || state == State.Angry)
            {
                rotationSpeed = fleeTurnSpeed;
            }
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, rotationSpeed * deltaTime);
            return Quaternion.Angle(transform.rotation, target) < 0.1f;
        }

        /// <summary>
        /// 도약 진행률에 따라 포물선을 그리고 착지 여부를 반환하는 메서드
        /// </summary>
        private bool Jump(float deltaTime)
        {
            // 반대쪽을 보고 있다면 발을 떼기 전에 먼저 도약 방향으로 몸을 돌림
            Vector3 direction = destination - jumpOrigin;
            bool runningTakeoff = tookOffEscaping && motion && fleeJumpRate > 0f;
            float clipTime = runningTakeoff ? SmirkMotion.TakeoffTime + stateTime * fleeJumpRate
                : stateTime * (tookOffEscaping ? 1.4f : 1f);
            if (motion && landSideways && state == State.JumpingUp && clipTime > SmirkMotion.TakeoffTime)
                TurnTowards(Vector3.Cross(Vector3.up, direction), deltaTime);
            else if (!TurnTowards(direction, deltaTime) && (!tookOffEscaping || restArea) &&
                !(tookOffEscaping && minimumFleeTurnSpeed > 0f) && !runningTakeoff)
            {
                stateTime = 0f;
                return false;
            }
            if (motion)
            {
                bool up = state == State.JumpingUp;
                if (!runningTakeoff) motion.Jump(up, clipTime);
                float flight = Mathf.InverseLerp(SmirkMotion.TakeoffTime, SmirkMotion.ContactTime(up), clipTime);
                transform.position = JumpPosition(jumpOrigin, destination, flight);
                if (!landed && flight >= 1f)
                {
                    landed = true;
                    SoundManager.PlayAt(Cue.CatLand, transform.position);
                }
                return runningTakeoff ? flight >= 1f : clipTime >= 1.2f;
            }
            float duration = jumpSeconds;
            if (tookOffEscaping)
            {
                duration *= 0.72f;
            }
            float progress = Mathf.Clamp01(stateTime / duration);
            transform.position = JumpPosition(jumpOrigin, destination, progress);
            if (progress >= 1f) SoundManager.PlayAt(Cue.CatLand, transform.position);
            return progress >= 1f;
        }

        /// <summary>
        /// 도약 진행률에 해당하는 고양이 발의 월드 좌표를 계산하는 메서드
        /// </summary>
        private Vector3 JumpPosition(Vector3 origin, Vector3 target, float progress)
        {
            Vector3 position = Vector3.Lerp(origin, target, progress);
            // 출발과 착지 시점에는 추가 높이가 0이 됨
            // Lift paws above the near edge of tall furniture before crossing it.
            float arc = Mathf.Max(jumpArcHeight, Mathf.Abs(target.y - origin.y) * .50f);
            position.y += 4f * arc * progress * (1f - progress);
            return position;
        }

        /// <summary>
        /// 배회에 필요한 바닥 지점의 연결 여부를 확인하는 메서드
        /// </summary>
        private bool HasRoute()
        {
            if (floorPoints == null || floorPoints.Length < 2)
            {
                return false;
            }

            foreach (Transform point in floorPoints)
            {
                if (point == null)
                {
                    return false;
                }
            }

            return true;
        }
    }
}
