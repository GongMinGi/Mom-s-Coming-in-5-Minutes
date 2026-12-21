using UnityEngine;

namespace MomsComing.CatAI
{
    /// <summary>
    /// 가구의 도약 지점과 착지 지점을 한 쌍으로 관리하는 클래스
    /// </summary>
    public sealed class CatClimbSpot : MonoBehaviour
    {
        [SerializeField] private Transform approach;
        [SerializeField] private Transform perch;
        [SerializeField, Range(1, 100), Tooltip("일반 배회 중 이 가구를 선택할 상대 가중치. 도주에는 적용되지 않습니다.")]
        private int roamWeight = 1;
        public int RoamWeight => roamWeight;

        [Tooltip("Turn parallel to a narrow ledge during the upward jump.")]
        public bool landSideways;

        /// <summary>
        /// 가구와 두 이동 지점의 사용 가능 여부를 확인하는 메서드
        /// </summary>
        public bool IsAvailable()
        {
            return isActiveAndEnabled == true && approach != null && perch != null
                && approach.gameObject.activeInHierarchy == true && perch.gameObject.activeInHierarchy == true;
        }

        /// <summary>
        /// 바닥 도약 지점의 월드 좌표를 반환하는 프로퍼티
        /// </summary>
        public Vector3 ApproachPosition => approach.position;

        /// <summary>
        /// 가구 위 착지 지점의 월드 좌표를 반환하는 프로퍼티
        /// </summary>
        public Vector3 PerchPosition => perch.position;
    }
}
