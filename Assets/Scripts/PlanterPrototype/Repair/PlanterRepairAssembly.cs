using System.Collections.Generic;
using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>가이드 생성, 조각 배치, 스냅과 회전을 담당한다.</summary>
    public sealed class PlanterRepairAssembly : MonoBehaviour
    {
        [SerializeField] private Transform assemblyRoot, guideRoot, snappedPiecesRoot, piecePileRoot, draggingRoot;
        [SerializeField] private Material guideMaterial;
        [SerializeField] private Vector2 pileSize = new Vector2(.45f,.4f);
        [SerializeField] private float snapDistance = 45f;
        [SerializeField] private string selectionLayer = "RepairPiece";
        private readonly List<PlanterRepairPiece> pieces = new();
        private readonly List<Transform> guides = new();
        private Pose restingPose;
        private Pose assemblyStartPose;
        private Bounds assemblyBounds;
        private bool hasRestingPose;
        private float tableHeight;
        public IReadOnlyList<PlanterRepairPiece> Pieces => pieces;
        public int CollectedCount => pieces.Count;
        public int SnappedCount { get; private set; }
        public bool AreAllCollectedPiecesSnapped => CollectedCount > 0 && SnappedCount == CollectedCount;
        public Transform DraggingRoot => draggingRoot;
        public Transform AssemblyRoot => assemblyRoot;
        public Pose AssemblyPose => new Pose(assemblyRoot.position, assemblyRoot.rotation);
        public Pose AssembledPose => AssemblyPose;
        /// <summary>선택 레이어와 필수 참조를 검사한다.</summary>
        public bool IsReady => LayerMask.NameToLayer(selectionLayer) >= 0 && assemblyRoot && guideRoot && snappedPiecesRoot && piecePileRoot && draggingRoot;
        /// <summary>전체 가이드와 수집 조각을 준비한다.</summary>
        public void Prepare(BreakablePlanter planter, List<PlanterShardInteractable> shards)
        {
            Clear();
            if (!hasRestingPose)
            {
                restingPose = new Pose(assemblyRoot.position, assemblyRoot.rotation);
                assemblyStartPose = restingPose;
                hasRestingPose = true;
            }
            ResetRotation();
            SnappedCount = 0;
            for (int i=0;i<planter.ShardCount;i++) guides.Add(CreateGuide(planter,i));
            CacheAssemblyBounds();
            foreach (var shard in shards) PreparePiece(shard);
            Physics.SyncTransforms();
        }
        /// <summary>원본 메시로 투명 정답 가이드를 만든다.</summary>
        private Transform CreateGuide(BreakablePlanter planter,int index)
        {
            var obj = new GameObject($"Guide_{index}");
            obj.transform.SetParent(guideRoot,false);
            var mesh = planter.ceramicShards[index].GetComponent<MeshFilter>().sharedMesh;
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var materials = new Material[mesh.subMeshCount];
            for(int i=0;i<materials.Length;i++) materials[i]=guideMaterial;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=materials;
            // Boundary lines provide the transparent shell without solid faces
            // hiding the target on the far side of the vase.
            renderer.enabled = false;
            var pose=planter.GetOriginalShardPose(index);
            obj.transform.SetLocalPositionAndRotation(pose.position,pose.rotation);
            obj.transform.localScale=planter.GetOriginalShardScale(index);
            var visual = GetComponent<PlanterRepairVisual>();
            if (visual) visual.SetGuide(obj.transform);
            else PlanterRepairOutline.GetOrCreate(obj.transform).SetStyle(new Color(.73f, .87f, .92f, .22f), .002f, false);
            return obj.transform;
        }
        /// <summary>실제 조각을 충돌 없는 더미에 배치한다.</summary>
        private void PreparePiece(PlanterShardInteractable shard)
        {
            shard.EnterRepair(piecePileRoot);
            shard.transform.localRotation=Random.rotation;
            var piece=shard.gameObject.AddComponent<PlanterRepairPiece>();
            piece.Initialize(shard,guides[shard.shardIndex],LayerMask.NameToLayer(selectionLayer));
            // Position visible mesh centres, regardless of each shard's saved pivot.
            Vector3 center = new Vector3(Random.Range(-pileSize.x / 2, pileSize.x / 2),
                .16f + pieces.Count * .008f, Random.Range(-pileSize.y / 2, pileSize.y / 2));
            piece.SetMeshCenter(piecePileRoot.TransformPoint(center));
            piece.SavePilePose(); pieces.Add(piece);
        }
        /// <summary>화면 거리 기준으로 정답 위치에 스냅한다.</summary>
        public bool TrySnap(PlanterRepairPiece piece,Vector2 pointer,Camera camera)
        {
            if(!piece || piece.IsSnapped || !camera) return false;
            Vector3 target=camera.WorldToScreenPoint(piece.TargetCenterWorld);
            Vector3 center=camera.WorldToScreenPoint(piece.MeshCenterWorld);
            float tolerance = snapDistance * Screen.height / 1080f;
            if(target.z<=0 || center.z<=0 || Vector2.Distance((Vector2)center,(Vector2)target)>tolerance) return false;
            piece.Snap(snappedPiecesRoot); SnappedCount++;
            piece.SnapTarget.gameObject.SetActive(false);
            return true;
        }
        /// <summary>실패한 드래그를 원래 더미로 돌린다.</summary>
        public void ReturnToPile(PlanterRepairPiece piece) => piece.ReturnToPile(piecePileRoot);
        /// <summary>Skip manual collection/dragging while using the controller's inspector test option.</summary>
        public void SnapAllPiecesForTesting()
        {
            var visual = GetComponent<PlanterRepairVisual>();
            foreach (var piece in pieces)
            {
                if (!piece || piece.IsSnapped) continue;
                piece.Snap(snappedPiecesRoot);
                piece.SnapTarget.gameObject.SetActive(false);
                SnappedCount++;
                if (visual) visual.ShowCrack(piece);
            }
            Physics.SyncTransforms();
        }
        /// <summary>Keep selection in front of both the ghost and the overlapping pile.</summary>
        public float GetSelectionDepth(Camera camera)
        {
            float assemblyDepth = Vector3.Dot(assemblyRoot.position - camera.transform.position, camera.transform.forward);
            float pileDepth = Vector3.Dot(piecePileRoot.position - camera.transform.position, camera.transform.forward);
            return Mathf.Max(camera.nearClipPlane + .4f, Mathf.Min(assemblyDepth, pileDepth) - .65f);
        }
        /// <summary>카메라 기준으로 조립 영역을 회전한다.</summary>
        public void RotateAssembly(Vector2 delta,Camera camera)
        {
            assemblyRoot.Rotate(camera.transform.up,-delta.x,Space.World);
            assemblyRoot.Rotate(camera.transform.right,delta.y,Space.World);
            // Rotate about the ceramic centre, then raise a tilted vase enough to
            // keep the entire guide and fitted ceramic above the opaque tabletop.
            Vector3 restingCenter = restingPose.position + restingPose.rotation * Vector3.Scale(assemblyBounds.center, assemblyRoot.lossyScale);
            assemblyRoot.position = restingCenter - assemblyRoot.TransformVector(assemblyBounds.center);
            float lowestPoint = float.PositiveInfinity;
            Vector3 center = assemblyBounds.center, extent = assemblyBounds.extents;
            for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            for (int z = -1; z <= 1; z += 2)
                lowestPoint = Mathf.Min(lowestPoint, assemblyRoot.TransformPoint(center + Vector3.Scale(extent, new Vector3(x, y, z))).y);
            assemblyRoot.position += Vector3.up * Mathf.Max(0f, tableHeight - lowestPoint);
        }
        private void CacheAssemblyBounds()
        {
            bool first = true;
            float lowest = float.PositiveInfinity;
            foreach (Transform guide in guides)
            foreach (Vector3 vertex in guide.GetComponent<MeshFilter>().sharedMesh.vertices)
            {
                Vector3 world = guide.TransformPoint(vertex);
                Vector3 local = assemblyRoot.InverseTransformPoint(world);
                if (first) { assemblyBounds = new Bounds(local, Vector3.zero); first = false; }
                else assemblyBounds.Encapsulate(local);
                lowest = Mathf.Min(lowest, world.y);
            }
            tableHeight = lowest;
        }
        /// <summary>붕괴 전 화분을 정방향으로 돌린다.</summary>
        public void ResetRotation()
        {
            if (assemblyRoot && hasRestingPose) assemblyRoot.SetPositionAndRotation(restingPose.position, restingPose.rotation);
        }
        /// <summary>Move the upright vase and its rotation pivot together for the glue phase.</summary>
        public void SetRestingPosition(Vector3 position)
        {
            restingPose.position = position;
            ResetRotation();
        }
        /// <summary>수리 취소 시 원래 인덱스 슬롯으로 복구한다.</summary>
        public void RestorePieces(PlanterPlacementSurface surface)
        {
            foreach(var piece in pieces)
                if(!piece.Shard.ReturnToSurface(surface)) piece.Shard.ReleaseFromRepair(Vector3.zero);
        }
        /// <summary>임시 가이드와 수리 컴포넌트를 정리한다.</summary>
        public void Clear(bool keepCracks = false)
        {
            var input = GetComponent<PlanterRepairInput>();
            if (input) input.ResetInput();
            foreach(var piece in pieces) if(piece) piece.Dispose(keepCracks);
            foreach(var guide in guides) if(guide) { guide.gameObject.SetActive(false); Destroy(guide.gameObject); }
            pieces.Clear(); guides.Clear(); SnappedCount=0;
            if (hasRestingPose) restingPose = assemblyStartPose;
            ResetRotation();
        }
    }
}
