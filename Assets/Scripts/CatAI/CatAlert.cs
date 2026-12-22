using UnityEngine;

namespace MomsComing.CatAI
{
    /// <summary>
    /// 플레이어의 접근 속도와 고양이의 성격에 따라 경계도를 계산하는 클래스
    /// </summary>
    public sealed class CatAlert : MonoBehaviour
    {
        [SerializeField] private CharacterController player;
        [SerializeField, Min(0.1f)] private float alertRadius = 4.5f;
        [SerializeField, Min(0.1f)] private float fastApproachSpeed = 2.5f;
        [SerializeField, Min(0f)] private float restingFootstepRadius = 2f;
        [SerializeField, Range(0f, 99f)] private float baseline = 65f;
        [SerializeField, Min(0.1f)] private float gainPerMeter = 18f;
        [SerializeField, Min(0.1f)] private float calmPerSecond = 7f;
        [SerializeField] private float currentAlert;
        internal bool IsSuppressed { get; private set; }

        // Each new House scene creates a fresh cat. The lock lasts through this scene's ending.
        internal void SuppressForArrival()
        {
            IsSuppressed = true;
            currentAlert = baseline;
        }

        /// <summary>
        /// 연결된 플레이어의 현재 위치를 반환하는 프로퍼티
        /// </summary>
        public Vector3 PlayerPosition => player.transform.position;

        /// <summary>
        /// 플레이어가 현재 경계 대상인지 반환하는 프로퍼티
        /// </summary>
        public bool HasPlayer => player != null && player.enabled == true && player.gameObject.activeInHierarchy == true;

        /// <summary>
        /// 분노 한계에 도달했는지 반환하는 프로퍼티
        /// </summary>
        public bool IsAngry => currentAlert >= 100f;

        /// <summary>
        /// 경계 자극이 가라앉아 평소 행동을 재개할 수 있는지 반환하는 프로퍼티
        /// </summary>
        public bool IsCalm => currentAlert <= baseline;

        /// <summary>
        /// 플레이어의 접근을 알아차릴 만큼 경계도가 올랐는지 반환하는 프로퍼티
        /// </summary>
        public bool IsWary => currentAlert >= baseline + (100f - baseline) * 0.25f;

        private void Awake()
        {
            currentAlert = baseline;
        }

        /// <summary>
        /// 손을 뻗는 위협을 감지해 경계도를 분노 한계까지 올리는 메서드
        /// </summary>
        public void Startle()
        {
            if (IsSuppressed) return;
            currentAlert = 100f;
        }

        /// <summary>
        /// 털을 뽑힌 뒤 플레이어를 주시하도록 경계도를 설정하는 메서드
        /// </summary>
        public void BecomeWaryAfterPluck()
        {
            if (IsSuppressed) return;
            currentAlert = Mathf.Lerp(baseline, 100f, 0.5f);
        }

        /// <summary>
        /// 간식을 받았을 때 쌓인 경계도를 평소 수준으로 되돌리는 메서드
        /// </summary>
        public void SettleAfterTreat()
        {
            currentAlert = baseline;
        }

        /// <summary>
        /// 접근 속도와 휴식 중 가까운 발소리를 경계도에 반영하는 메서드
        /// </summary>
        public void Observe(float deltaTime, bool isResting = false)
        {
            if (IsSuppressed) return;
            Vector3 toCat = transform.position - PlayerPosition;
            float distanceSquared = toCat.sqrMagnitude;
            bool inRange = distanceSquared <= alertRadius * alertRadius;
            toCat.y = 0f;
            // 고양이 자신의 이동과 플레이어의 수직 낙하 속도는 접근 속도에 포함하지 않음
            float approachSpeed = Vector3.Dot(player.velocity, toCat.normalized);
            if (isResting == true && distanceSquared <= restingFootstepRadius * restingFootstepRadius && player.isGrounded == true)
            {
                // 누운 고양이 바로 옆을 뛰어 지나가도 발소리에 반응함
                approachSpeed = Vector3.ProjectOnPlane(player.velocity, Vector3.up).magnitude;
            }
            if (inRange == true && approachSpeed >= fastApproachSpeed)
            {
                currentAlert = Mathf.Min(100f, currentAlert + approachSpeed * gainPerMeter * deltaTime);
            }
            else
            {
                currentAlert = Mathf.MoveTowards(currentAlert, baseline, calmPerSecond * deltaTime);
            }
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireSphere(transform.position, alertRadius);
        }
    }
}
