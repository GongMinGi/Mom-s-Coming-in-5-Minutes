using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 엄마가 확인하러 와서 서서 볼 자리. 청소기, 베란다, 소파, 쓰레기통, 화분 옆에 빈 오브젝트로 두고 장소를 고른다.
    /// 오브젝트 위치가 서는 자리, 파란 화살표(앞쪽)가 바라볼 방향이다. 바라볼 대상을 정하면 그쪽을 본다.
    /// </summary>
    public sealed class MomInspectionPoint : MonoBehaviour
    {
        [SerializeField] private Place place = Place.Vacuum;
        [Tooltip("비워 두면 이 오브젝트의 앞쪽을 본다")]
        [SerializeField] private Transform lookAt;

        public Place Place => place;
        public Vector3 StandPosition => transform.position;

        /// <summary>도착해서 바라볼 수평 방향.</summary>
        public Vector3 FacingFrom(Vector3 position)
        {
            Vector3 dir = lookAt != null ? lookAt.position - position : transform.forward;
            dir.y = 0f;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
        }

        /// <summary>씬에서 장소에 맞는 확인 지점을 찾는다. 없으면 null이다.</summary>
        public static MomInspectionPoint Find(Place place)
        {
            foreach (var p in FindObjectsByType<MomInspectionPoint>(FindObjectsSortMode.None))
                if (p.place == place) return p;
            return null;
        }

        private void OnDrawGizmos()
        {
            Gizmos.color = new Color(1f, 0.5f, 0.7f);
            Gizmos.DrawWireSphere(transform.position, 0.25f);
            Gizmos.DrawLine(transform.position, transform.position + FacingFrom(transform.position) * 0.6f);
        }
    }
}
