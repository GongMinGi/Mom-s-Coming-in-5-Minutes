using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace MomsComing.CatAI
{
    /// <summary>
    /// 방의 실제 콜라이더로 고양이 전용 바닥 경로를 구성하는 클래스
    /// </summary>
    public sealed class CatRoomNavigation : MonoBehaviour
    {
        // Navigation 설정에 등록한 Cat 에이전트와 같은 식별자를 사용함
        internal const int AgentTypeId = 1940027;

        [SerializeField] private BoxCollider floor;
        [SerializeField] private LayerMask geometryLayers;
        [SerializeField] private LayerMask walkableLayers;
        [SerializeField] private BoxCollider roomLimits;

        private NavMeshData data;
        private NavMeshDataInstance instance;

        private void OnEnable()
        {
            if (floor == null)
            {
                Debug.LogWarning("고양이 탐색 범위를 정할 바닥 콜라이더를 연결해야 함", this);
                return;
            }

            // 감지용 트리거는 수집 대상에서 제외하고 방 아래의 실제 충돌 형상만 사용함
            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
            if (roomLimits)
            {
                // The house floor is shared by all rooms. Clip the bake to the lounge,
                // collecting furniture and walls from their separate prefab roots.
                NavMeshBuilder.CollectSources(roomLimits.bounds, geometryLayers, NavMeshCollectGeometry.PhysicsColliders,
                    1, new List<NavMeshBuildMarkup>(), sources);
                sources.RemoveAll(s => s.component is Collider c && (c.isTrigger || c.attachedRigidbody));
            }
            else NavMeshBuilder.CollectSources(transform, geometryLayers, NavMeshCollectGeometry.PhysicsColliders,
                1, new List<NavMeshBuildMarkup>(), sources);
            // 옮긴 물건의 원래 위치가 계속 막히지 않도록 고정 지형 생성 대상에서 제외함
            sources.RemoveAll(source => source.component != null
                && source.component.GetComponentInParent<CatCarryObstacle>() != null);
            for (int index = 0; index < sources.Count; index++)
            {
                NavMeshBuildSource source = sources[index];
                if (source.component != null && walkableLayers.Contain(source.component.gameObject.layer) == true)
                {
                    // 바닥만 걸을 수 있게 하고 식탁 다리와 상판은 실제 높이만큼 공간을 차지하게 함
                    source.area = 0;
                    sources[index] = source;
                }
            }

            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(AgentTypeId);
            Bounds bounds = floor.bounds;
            bounds.Expand(new Vector3(1f, 4f, 1f));
            if (roomLimits) bounds = roomLimits.bounds;
            data = NavMeshBuilder.BuildNavMeshData(settings, sources, bounds, Vector3.zero, Quaternion.identity);
            if (data != null)
            {
                instance = NavMesh.AddNavMeshData(data);
            }
        }

        private void OnDisable()
        {
            if (instance.valid == true)
            {
                instance.Remove();
            }

            if (data != null)
            {
                Destroy(data);
            }
        }
    }
}
