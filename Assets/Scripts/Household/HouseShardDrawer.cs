using MomsComing.PlanterPrototype;
using UnityEngine;

namespace Home
{
    /// <summary>Two recoverable pieces inside one opening, following its sliding tray when needed.</summary>
    [DisallowMultipleComponent]
    public sealed class HouseShardDrawer : MonoBehaviour
    {
        public HouseOpening opening;
        public PlanterPlacementSurface surface;
        public BoxCollider access;
        public Vector3 interiorSize = new(.4f, .12f, .3f);
        [Range(1, 2)] public int limit = 2;

        public bool IsAccessible => isActiveAndEnabled && opening && opening.IsOpen && !opening.IsMoving;
        public bool Contains(PlanterShardInteractable shard) => shard && shard.PlacedSurface == surface;
        public bool CanStore(PlanterShardInteractable shard) => IsAccessible && shard && shard.IsHeld &&
            surface && surface.OccupiedCount < limit && surface.CanPlace(shard);

        public bool TryStore(PlanterShardInteractable shard)
        {
            if (!CanStore(shard)) return false;
            var mesh = shard.GetComponent<MeshFilter>();
            if (!mesh || !mesh.sharedMesh) return false;
            var vertices = mesh.sharedMesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
                vertices[i] = Vector3.Scale(vertices[i], shard.OriginalWorldScale);
            var pose = shard.planter.GetOriginalShardPose(shard.shardIndex);
            var outward = Vector3.ProjectOnPlane(pose.position, Vector3.up);
            var seed = outward.sqrMagnitude < .001f ? Quaternion.identity :
                Quaternion.Euler(90, 90, 0) * Quaternion.Inverse(Quaternion.LookRotation(outward)) * pose.rotation;
            var rotation = HouseRepair.FlatRotation(vertices, seed);
            var bounds = new Bounds(rotation * vertices[0], Vector3.zero);
            foreach (var vertex in vertices) bounds.Encapsulate(rotation * vertex);

            // Keep the two cells separate, even after taking the first piece back out.
            int cell = 0;
            foreach (var occupant in surface.GetStoredShards())
                if (transform.InverseTransformPoint(occupant.WorldBounds.center).x < 0f) cell = 1;
            var cellSize = new Vector3(interiorSize.x / limit - .012f, interiorSize.y - .01f, interiorSize.z - .012f);
            float fit = Mathf.Min(1f, cellSize.x / Mathf.Max(.001f, bounds.size.x),
                cellSize.y / Mathf.Max(.001f, bounds.size.y), cellSize.z / Mathf.Max(.001f, bounds.size.z));
            if (fit <= 0f) return false;
            var center = new Vector3((cell + .5f) * interiorSize.x / limit - interiorSize.x * .5f,
                .004f, 0f);
            center -= new Vector3(bounds.center.x, bounds.min.y, bounds.center.z) * fit;
            var slot = surface.GetSlot(shard);
            slot.SetPositionAndRotation(transform.TransformPoint(center), transform.rotation * rotation);
            if (!surface.Store(shard)) return false;
            shard.transform.localScale *= fit;
            Physics.SyncTransforms();
            return true;
        }

        public PlanterShardInteractable TryRetrieve(Vector3 nearPoint) =>
            IsAccessible && surface ? surface.TryGetRetrievable(nearPoint) : null;

        public void ResetContents()
        {
            if (!surface) return;
            foreach (var shard in surface.GetStoredShards()) shard.ResetInteractionState();
            surface.ClearOccupancy();
        }
    }
}
