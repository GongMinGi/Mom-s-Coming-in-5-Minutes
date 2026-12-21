using UnityEngine;
using UnityEngine.AI;

namespace MomsComing.CatAI
{
    /// <summary>
    /// 운반 물체의 현재 충돌 범위를 고양이 이동 경로에서 제외하는 클래스
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CatCarryObstacle : MonoBehaviour
    {
        private Collider solid;
        private NavMeshObstacle obstacle;

        /// <summary>
        /// 화분이나 물감 통의 로컬 충돌 크기로 이동 장애물을 설정하는 메서드
        /// </summary>
        private void Awake()
        {
            solid = GetComponent<Collider>();
            Bounds bounds;
            if (solid is BoxCollider box)
            {
                bounds = new Bounds(box.center, box.size);
            }
            else if (solid is MeshCollider mesh && mesh.sharedMesh != null)
            {
                bounds = mesh.sharedMesh.bounds;
            }
            else
            {
                enabled = false;
                return;
            }
            obstacle = gameObject.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = bounds.center;
            obstacle.size = bounds.size;
            obstacle.carving = true;
            obstacle.carveOnlyStationary = false;
            obstacle.carvingMoveThreshold = 0.05f;
        }

        /// <summary>
        /// 들거나 깨진 물체의 충돌이 꺼지면 고양이가 그 자리를 지나갈 수 있게 하는 메서드
        /// </summary>
        private void LateUpdate()
        {
            if (obstacle.enabled != solid.enabled)
            {
                obstacle.enabled = solid.enabled;
            }
        }

        /// <summary>
        /// 장애물 컴포넌트가 중지되면 경로 차단도 해제하는 메서드
        /// </summary>
        private void OnDisable()
        {
            if (obstacle != null)
            {
                obstacle.enabled = false;
            }
        }
    }
}
