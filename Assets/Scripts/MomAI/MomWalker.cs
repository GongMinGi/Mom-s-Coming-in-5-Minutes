using System;
using UnityEngine;
using UnityEngine.AI;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 엄마 캐릭터를 확인 지점까지 걸어가게 하고 도착을 알린다.
    /// NavMeshAgent가 있고 NavMesh 위에 서 있으면 길을 찾아 걷고, 아니면 목적지로 곧장 미끄러지듯 이동한다.
    /// Animator가 있으면 속도 파라미터에 걷는 속도를 넣는다.
    /// </summary>
    public sealed class MomWalker : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float speed = 1.6f;
        [Tooltip("이 거리 안에 들어오면 도착으로 본다")]
        [SerializeField, Min(0.05f)] private float arriveDistance = 0.35f;
        [SerializeField, Min(1f)] private float turnSpeed = 360f;
        [Tooltip("길이 막혀도 이 시간이 지나면 도착으로 처리해 대화가 멈춰 있지 않게 한다")]
        [SerializeField, Min(1f)] private float giveUpSeconds = 15f;

        [Header("애니메이션 (없으면 비워 둔다)")]
        [SerializeField] private Animator animator;
        [SerializeField] private string speedParameter = "Speed";

        private NavMeshAgent agent;
        private MomInspectionPoint target;
        private Vector3 destination;
        private Action onArrived;
        private float elapsed;
        private bool turning;
        private int speedHash;
        private bool hasSpeedParam;

        public bool IsWalking => onArrived != null;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            speedHash = Animator.StringToHash(speedParameter);
            if (animator != null)
                foreach (var p in animator.parameters)
                    if (p.nameHash == speedHash && p.type == AnimatorControllerParameterType.Float) hasSpeedParam = true;
        }

        /// <summary>장소의 확인 지점으로 걸어간다. 지점이 없으면 바로 도착으로 처리한다.</summary>
        public void GoTo(Place place, Action arrived)
        {
            var point = MomInspectionPoint.Find(place);
            if (point == null)
            {
                Debug.LogWarning($"[MomWalker] {place} 확인 지점이 씬에 없어 바로 도착으로 처리한다.", this);
                arrived?.Invoke();
                return;
            }
            GoTo(point, arrived);
        }

        public void GoTo(MomInspectionPoint point, Action arrived)
        {
            target = point;
            destination = point.StandPosition;
            onArrived = arrived;
            elapsed = 0f;
            turning = false;
            if (UseAgent)
            {
                agent.speed = speed;
                agent.stoppingDistance = arriveDistance * 0.5f;
                agent.isStopped = false;
                agent.SetDestination(destination);
            }
        }

        /// <summary>걷기를 멈추고 도착 알림도 버린다. 판을 새로 시작할 때 쓴다.</summary>
        public void Stop()
        {
            onArrived = null;
            target = null;
            if (UseAgent) agent.ResetPath();
            SetAnimSpeed(0f);
        }

        private bool UseAgent => agent != null && agent.enabled && agent.isOnNavMesh;

        private void Update()
        {
            if (onArrived == null) return;
            elapsed += Time.deltaTime;

            if (!turning)
            {
                float remaining;
                if (UseAgent)
                {
                    remaining = agent.pathPending ? float.MaxValue : agent.remainingDistance;
                    SetAnimSpeed(agent.velocity.magnitude);
                    // 목적지까지 길이 없으면 갈 수 있는 데까지만 간다.
                    if (!agent.pathPending && agent.pathStatus != NavMeshPathStatus.PathComplete && agent.velocity.sqrMagnitude < 0.01f)
                        remaining = 0f;
                }
                else
                {
                    Vector3 to = destination - transform.position;
                    to.y = 0f;
                    remaining = to.magnitude;
                    if (remaining > 0.001f)
                    {
                        float step = Mathf.Min(speed * Time.deltaTime, remaining);
                        transform.position += to / remaining * step;
                        transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(to), turnSpeed * Time.deltaTime);
                    }
                    SetAnimSpeed(speed);
                }

                if (remaining <= arriveDistance || elapsed >= giveUpSeconds)
                {
                    if (UseAgent) agent.ResetPath();
                    SetAnimSpeed(0f);
                    turning = true;
                }
                return;
            }

            // 도착하면 확인할 대상을 바라본 뒤 알린다.
            var face = Quaternion.LookRotation(target.FacingFrom(transform.position));
            transform.rotation = Quaternion.RotateTowards(transform.rotation, face, turnSpeed * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, face) < 2f || elapsed >= giveUpSeconds + 2f)
            {
                var done = onArrived;
                onArrived = null;
                target = null;
                done();
            }
        }

        private void SetAnimSpeed(float value)
        {
            if (hasSpeedParam) animator.SetFloat(speedHash, value);
        }
    }
}
