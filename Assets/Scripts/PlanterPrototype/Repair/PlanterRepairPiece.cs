using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>수리 중 실제 조각과 정답 위치를 연결한다.</summary>
    public sealed class PlanterRepairPiece : MonoBehaviour
    {
        public PlanterShardInteractable Shard { get; private set; }
        public Transform SnapTarget { get; private set; }
        public bool IsSnapped { get; private set; }
        public Vector3 MeshCenterWorld => transform.TransformPoint(meshCenter);
        public Vector3 TargetCenterWorld => SnapTarget.TransformPoint(meshCenter);
        private Vector3 meshCenter;
        private Pose pilePose;
        private GameObject selection;
        private PlanterRepairOutline outline;
        private float crackWidth = .006f;
        /// <summary>조각 데이터와 선택용 트리거를 초기화한다.</summary>
        public void Initialize(PlanterShardInteractable shard, Transform target, int layer)
        {
            Shard = shard; SnapTarget = target; IsSnapped = false;
            selection = new GameObject("RepairSelection");
            selection.layer = layer;
            selection.transform.SetParent(transform, false);
            Mesh mesh = GetComponent<MeshFilter>().sharedMesh;
            meshCenter = mesh.bounds.center;
            var collider = selection.AddComponent<MeshCollider>();
            collider.sharedMesh = mesh;
            collider.convex = true;
            collider.isTrigger = true;
            // Original colliders stay disabled. This trigger only serves ray picking.
            shard.Body.detectCollisions = true;
            outline = PlanterRepairOutline.GetOrCreate(transform);
            outline.SetVisible(false);
        }
        /// <summary>더미 위치를 기억한다.</summary>
        public void SavePilePose() => pilePose = new Pose(transform.position, transform.rotation);
        /// <summary>조각을 드래그 영역으로 이동한다.</summary>
        public void BeginDrag(Transform parent) => transform.SetParent(parent, true);
        public void SetMeshCenter(Vector3 center) => transform.position += center - MeshCenterWorld;
        /// <summary>Keep the visible centre fixed while following the guide rotation.</summary>
        public void AlignToTarget()
        {
            Vector3 center = MeshCenterWorld;
            transform.rotation = SnapTarget.rotation;
            SetMeshCenter(center);
        }
        /// <summary>Promote the selected piece while retaining its on-screen centre.</summary>
        public void BringToFront(Camera camera, Transform parent, float depth)
        {
            Vector3 screen = camera.WorldToScreenPoint(MeshCenterWorld);
            BeginDrag(parent);
            AlignToTarget();
            var plane = new Plane(camera.transform.forward, camera.transform.position + camera.transform.forward * depth);
            Ray ray = camera.ScreenPointToRay(screen);
            if (plane.Raycast(ray, out float distance)) SetMeshCenter(ray.GetPoint(distance));
        }
        /// <summary>조각을 더미로 돌려놓는다.</summary>
        public void ReturnToPile(Transform parent)
        {
            transform.SetParent(parent, true);
            transform.SetPositionAndRotation(pilePose.position, pilePose.rotation);
        }
        /// <summary>정답 위치에 조각을 고정한다.</summary>
        public void Snap(Transform parent)
        {
            transform.SetParent(parent, true);
            transform.SetPositionAndRotation(SnapTarget.position, SnapTarget.rotation);
            Vector3 parentScale = parent.lossyScale;
            Vector3 worldScale = SnapTarget.lossyScale;
            transform.localScale = new Vector3(worldScale.x / parentScale.x, worldScale.y / parentScale.y, worldScale.z / parentScale.z);
            IsSnapped = true;
            selection.SetActive(false);
        }
        /// <summary>임시 선택 오브젝트와 컴포넌트를 제거한다.</summary>
        public void SetOutline(Color color, float width, bool showThrough)
        {
            if (outline) outline.SetStyle(color, width, showThrough);
        }
        public void HideOutline() { if (outline) outline.SetVisible(false); }
        public void SetCrackVisible() => SetOutline(new Color(.025f, .018f, .015f, 1f), crackWidth, false);
        public void SetCrackVisible(float width) { crackWidth = width; SetCrackVisible(); }
        public void Dispose(bool keepCrack = false)
        {
            if (selection != null) { selection.SetActive(false); Destroy(selection); }
            if (!keepCrack) PlanterRepairOutline.RemoveFrom(transform);
            Destroy(this);
        }
    }
}
