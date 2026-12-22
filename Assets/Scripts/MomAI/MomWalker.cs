using System;
using UnityEngine;
using UnityEngine.AI;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 엄마 캐릭터를 목적지까지 걸어가게 하고, 도착하면 바라볼 곳을 향한 뒤 알린다.
    /// NavMeshAgent가 있고 NavMesh 위에 서 있으면 길을 찾아 걷고, 아니면 목적지로 곧장 미끄러지듯 이동한다.
    /// 걷는 동안 Walk, 서 있을 때 Idle 동작을 재생한다.
    /// </summary>
    public sealed class MomWalker : MonoBehaviour
    {
        [SerializeField, Min(0.1f)] private float speed = 1.5f;
        [Tooltip("이 거리 안에 들어오면 도착으로 본다")]
        [SerializeField, Min(0.05f)] private float arriveDistance = 0.2f;
        [SerializeField, Min(1f)] private float turnSpeed = 170f;
        [Tooltip("길이 막혀도 이 시간이 지나면 도착으로 처리해 대화가 멈춰 있지 않게 한다")]
        [SerializeField, Min(1f)] private float giveUpSeconds = 15f;

        [Header("애니메이션 (없으면 자식에서 찾는다)")]
        [SerializeField] private Animator animator;

        private NavMeshAgent agent;
        private Vector3 destination, lookTarget;
        private Action onArrived;
        private float elapsed;
        private bool turning;

        public bool IsWalking => onArrived != null;
        public MomAnimatorBridge Pose { get; private set; }

        private void Awake()
        {
            if (animator == null) animator = GetComponentInChildren<Animator>();
            Pose = new MomAnimatorBridge(animator);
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
            GoTo(point.StandPosition, point.StandPosition + point.FacingFrom(point.StandPosition), arrived);
        }

        /// <summary>stand까지 걸어가서 look을 바라본 뒤 arrived를 부른다.</summary>
        public void GoTo(Vector3 stand, Vector3 look, Action arrived)
        {
            destination = stand;
            lookTarget = look;
            onArrived = arrived;
            elapsed = 0f;
            turning = false;
            Pose.Play(MomPose.Walk);
            if (UseAgent)
            {
                agent.speed = speed;
                agent.angularSpeed = turnSpeed;
                agent.stoppingDistance = arriveDistance * 0.5f;
                agent.isStopped = false;
                agent.SetDestination(destination);
            }
        }

        /// <summary>제자리에서 look을 바라본 뒤 arrived를 부른다.</summary>
        public void TurnTo(Vector3 look, Action arrived) => GoTo(transform.position, look, arrived);

        /// <summary>걷기를 멈추고 도착 알림도 버린다. 판을 새로 시작할 때 쓴다.</summary>
        public void Stop()
        {
            onArrived = null;
            if (UseAgent) agent.ResetPath();
            Pose.Play(MomPose.Idle);
        }

        // The agent may be added after this component (MomActionDirector does so once Mom is indoors).
        private bool UseAgent
        {
            get
            {
                if (agent == null) agent = GetComponent<NavMeshAgent>();
                return agent != null && agent.enabled && agent.isOnNavMesh;
            }
        }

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
                }

                if (remaining <= arriveDistance || elapsed >= giveUpSeconds)
                {
                    if (UseAgent) agent.ResetPath();
                    Pose.Play(MomPose.Idle);
                    turning = true;
                }
                return;
            }

            // 도착하면 바라볼 곳을 향한 뒤 알린다.
            Vector3 dir = lookTarget - transform.position;
            dir.y = 0f;
            var face = dir.sqrMagnitude > 0.0001f ? Quaternion.LookRotation(dir) : transform.rotation;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, face, turnSpeed * Time.deltaTime);
            if (Quaternion.Angle(transform.rotation, face) < 2f || elapsed >= giveUpSeconds + 2f)
            {
                var done = onArrived;
                onArrived = null;
                done();
            }
        }
    }
}
