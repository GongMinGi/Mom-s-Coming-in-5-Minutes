using UnityEngine;
using UnityEngine.AI;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 귀가 뒤 플레이어 시점. 플레이어는 조작할 수 없고, 엄마가 확인하러 가면 뒤를 따라 걸으며 엄마를 바라본다.
    /// NavMesh가 있으면 길을 따라 걷고, 없으면 엄마 쪽으로 곧장 다가간다.
    /// </summary>
    public sealed class MomFollowView : MonoBehaviour
    {
        [SerializeField, Min(.5f)] private float keepDistance = 1.4f;
        [SerializeField, Min(.1f)] private float speed = 1.7f;
        // 아이 눈높이. 엄마(머리 약 1.5m)를 살짝 올려다보게 된다.
        [SerializeField] private float eyeHeight = 1.15f;
        [SerializeField] private float momHeadHeight = 1.5f;
        [SerializeField, Min(.1f)] private float lookSharpness = 4f;

        private Camera view;
        private Transform mom;
        private NavMeshAgent agent;
        private float repathTimer;

        /// <summary>플레이어 눈 위치(카메라)의 발밑과 따라갈 엄마를 정한다.</summary>
        public static MomFollowView Create(Camera view, Vector3 feet, Transform mom)
        {
            var go = new GameObject("Player · follows Mom");
            if (NavMesh.SamplePosition(feet, out var hit, 1.5f, MomActionDirector.HumanPath)) feet = hit.position;
            go.transform.position = feet;
            var follow = go.AddComponent<MomFollowView>();
            follow.view = view;
            follow.mom = mom;
            if (NavMesh.SamplePosition(feet, out _, .2f, MomActionDirector.HumanPath))
            {
                follow.agent = go.AddComponent<NavMeshAgent>();
                follow.agent.radius = .25f;
                follow.agent.height = 1.6f;
                follow.agent.speed = follow.speed;
                follow.agent.acceleration = 6f;
                follow.agent.stoppingDistance = follow.keepDistance;
                follow.agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
                follow.agent.updateRotation = false;
            }
            return follow;
        }

        public Vector3 Eye => transform.position + Vector3.up * eyeHeight;

        private bool CanSee(Vector3 momFeet)
        {
            Vector3 eye = Eye, head = momFeet + Vector3.up * momHeadHeight;
            foreach (var hit in Physics.RaycastAll(eye, head - eye, Vector3.Distance(eye, head), ~0, QueryTriggerInteraction.Ignore))
                if (!hit.transform.IsChildOf(mom)) return false;
            return true;
        }

        private void LateUpdate()
        {
            if (!view || !mom) return;
            Vector3 target = mom.position;
            Vector3 flat = target - transform.position;
            flat.y = 0f;
            float distance = flat.magnitude;

            if (agent && agent.isOnNavMesh)
            {
                repathTimer -= Time.deltaTime;
                if (repathTimer <= 0f)
                {
                    repathTimer = .2f;
                    // 길을 따라 잰 거리로 멈춘다. 벽 너머로 가까운 것은 가까운 게 아니다.
                    // 엄마가 벽에 가려 안 보이면 보일 때까지 더 다가간다.
                    agent.stoppingDistance = CanSee(target) ? keepDistance : .6f;
                    agent.SetDestination(target);
                }
            }
            else if (distance > keepDistance + .25f)
            {
                transform.position += flat / distance * Mathf.Min(speed * Time.deltaTime, distance - keepDistance);
            }

            Vector3 eye = Eye;
            Vector3 head = target + Vector3.up * momHeadHeight;
            var look = Quaternion.LookRotation(head - eye);
            float t = 1f - Mathf.Exp(-lookSharpness * Time.deltaTime);
            view.transform.SetPositionAndRotation(eye, Quaternion.Slerp(view.transform.rotation, look, t));
        }
    }
}
