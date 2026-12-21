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
        private enum State
        {
            Roaming,
            PausingOnFloor,
            ApproachingFurniture,
            JumpingUp,
            Perching,
            JumpingDown,
            ReturningToBed,
            LyingDown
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
        [SerializeField] private Transform modelRoot;
        [FormerlySerializedAs("bedRestSeconds")]
        [SerializeField, Min(0f)] private float lyingRestSeconds = 8f;
        [SerializeField, Min(0f)] private float restIntervalSeconds = 30f;
        [SerializeField, Min(0f)] private float lyingBodyHeight = 0.24f;
        [SerializeField, Min(0.1f)] private float restPrivacyRadius = 1.4f;
        [SerializeField] private CharacterController player;

        private float nextRestTime;
        private Vector3 standingPosition;
        private Quaternion standingRotation;

        #endregion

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
            }

            groundPath = new NavMeshPath();
            floorIndex = Random.Range(0, floorPoints.Length);
            BeginMove(State.Roaming, floorPoints[floorIndex].position);
        }

        private void LateUpdate()
        {
            AdvanceState(Time.deltaTime);
        }

        /// <summary>
        /// 현재 행동의 완료 조건을 확인하고 다음 상태로 전환하는 메서드
        /// </summary>
        private void AdvanceState(float deltaTime)
        {
            stateTime += deltaTime;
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
                        else
                        {
                            TryBeginRest();
                        }
                    }
                    break;

                case State.JumpingUp:
                    if (Jump(deltaTime) == true)
                    {
                        EnterState(State.Perching);
                    }
                    break;

                case State.Perching:
                    if (stateTime >= perchRestSeconds)
                    {
                        BeginMove(State.JumpingDown, approachPosition);
                    }
                    break;

                case State.JumpingDown:
                    if (Jump(deltaTime) == true)
                    {
                        // 휴식 자리가 없는 기존 씬에서는 착지 직후 배회를 재개함
                        if (bedSpot != null && modelRoot != null && Time.time >= nextRestTime)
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
                    if (stateTime >= lyingRestSeconds)
                    {
                        BeginNextWalk();
                    }
                    break;
            }
        }

        /// <summary>
        /// 휴식 자리에 플레이어가 기다리고 있으면 지나치고 안전하면 눕는 메서드
        /// </summary>
        private void TryBeginRest()
        {
            bool playerIsWaiting = player != null && player.enabled == true && player.gameObject.activeInHierarchy == true
                && (player.transform.position - transform.position).sqrMagnitude <= restPrivacyRadius * restPrivacyRadius;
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
            if (state == State.LyingDown)
            {
                nextRestTime = Time.time + restIntervalSeconds;
                if (modelRoot != null)
                {
                    modelRoot.SetLocalPositionAndRotation(standingPosition, standingRotation);
                }
            }

            state = nextState;
            stateTime = 0f;
            if (state == State.LyingDown && modelRoot != null)
            {
                // 이동 기준점은 휴식 자리에 두고 모델만 옆으로 눕힘
                Vector3 lyingPosition = standingPosition + Vector3.up * lyingBodyHeight;
                Quaternion lyingRotation = standingRotation * Quaternion.Euler(0f, 0f, 90f);
                modelRoot.SetLocalPositionAndRotation(lyingPosition, lyingRotation);
            }
        }

        /// <summary>
        /// 근처에서 감지된 가구 중 한 곳을 균등하게 선택하는 메서드
        /// </summary>
        private void VisitFurnitureOrResumeWalk()
        {
            CatClimbSpot selected = null;
            int availableCount = 0;
            CollectFurniture();
            foreach (CatClimbSpot spot in furnitureCandidates)
            {
                // 유효한 후보가 n개째일 때 1/n 확률로 교체하면 모든 가구의 선택 확률이 같아짐
                availableCount++;
                if (Random.Range(0, availableCount) == 0)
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
            approachPosition = selected.ApproachPosition;
            perchPosition = selected.PerchPosition;
            BeginMove(State.ApproachingFurniture, approachPosition);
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
            currentSpeed = 0f;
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
            // 첫 꼭짓점은 현재 위치이고 마지막 지점은 바닥이나 방석의 실제 높이에 맞춤
            if (route.Length > 1)
            {
                route[route.Length - 1] = new Vector3(end.position.x, target.y, end.position.z);
            }
            return true;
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
            Vector3 offset = corner - transform.position;
            Vector3 direction = Vector3.ProjectOnPlane(offset, Vector3.up).normalized;
            TurnTowards(direction, deltaTime);
            float speedLimit = walkSpeed;
            float speedIncrease = acceleration;
            float braking = deceleration;

            // 급한 모퉁이와 최종 지점에 가까워질수록 남은 제동 거리에 맞춰 속도를 줄임
            float cornerSpeed = 0f;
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
            float targetSpeed = Mathf.Min(speedLimit * alignment, brakingSpeed);
            float rate = speedIncrease;
            if (targetSpeed < currentSpeed)
            {
                rate = braking;
            }
            currentSpeed = Mathf.MoveTowards(currentSpeed, targetSpeed, rate * deltaTime);
            transform.position = Vector3.MoveTowards(transform.position, corner, currentSpeed * deltaTime);
            if (transform.position == corner)
            {
                cornerIndex++;
            }
            return cornerIndex >= corners.Length;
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
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, rotationSpeed * deltaTime);
            return Quaternion.Angle(transform.rotation, target) < 0.1f;
        }

        /// <summary>
        /// 도약 진행률에 따라 포물선을 그리고 착지 여부를 반환하는 메서드
        /// </summary>
        private bool Jump(float deltaTime)
        {
            // 반대쪽을 보고 있다면 발을 떼기 전에 먼저 도약 방향으로 몸을 돌림
            if (TurnTowards(destination - jumpOrigin, deltaTime) == false)
            {
                stateTime = 0f;
                return false;
            }
            float duration = jumpSeconds;
            float progress = Mathf.Clamp01(stateTime / duration);
            transform.position = JumpPosition(jumpOrigin, destination, progress);
            return progress >= 1f;
        }

        /// <summary>
        /// 도약 진행률에 해당하는 고양이 발의 월드 좌표를 계산하는 메서드
        /// </summary>
        private Vector3 JumpPosition(Vector3 origin, Vector3 target, float progress)
        {
            Vector3 position = Vector3.Lerp(origin, target, progress);
            // 출발과 착지 시점에는 추가 높이가 0이 됨
            position.y += 4f * jumpArcHeight * progress * (1f - progress);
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
