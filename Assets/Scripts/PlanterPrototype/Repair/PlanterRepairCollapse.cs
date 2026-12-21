using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Release the actual pieces, then let them slide over the table edge.</summary>
    public sealed class PlanterRepairCollapse : MonoBehaviour
    {
        [SerializeField] private Transform collapseAnchor;
        [SerializeField] private Collider tableCollider;
        [SerializeField, Min(0f)] private float outwardSpeed = .38f;
        [SerializeField, Min(.1f)] private float slideSpeed = 1.4f;
        [SerializeField, Min(.1f)] private float collapseDuration = 2.4f;

        private readonly List<PlanterShardInteractable> releasedShards = new();
        private PhysicsMaterial slideMaterial;

        public IEnumerator Collapse(PlanterRepairAssembly assembly)
        {
            RestorePhysics();
            assembly.ResetRotation();
            Vector3 center = assembly.AssembledPose.position;
            Vector3 direction = Vector3.ProjectOnPlane(collapseAnchor != null ? collapseAnchor.forward : Vector3.back, Vector3.up);
            if (direction.sqrMagnitude < .001f) direction = Vector3.back;
            direction.Normalize();

            if (slideMaterial == null)
            {
                slideMaterial = new PhysicsMaterial("Repair collapse temporary sliding")
                {
                    staticFriction = 0f, dynamicFriction = 0f, bounciness = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                    hideFlags = HideFlags.HideAndDontSave
                };
            }

            foreach (var piece in assembly.Pieces)
                if (piece != null && piece.Shard != null)
                {
                    releasedShards.Add(piece.Shard);
                    // Clear returns the assembly anchor to the left; keep a centered failed pot in place.
                    piece.Shard.transform.SetParent(piece.Shard.planter != null ? piece.Shard.planter.debrisRoot : null, true);
                }
            // Destroy is deferred: Clear also disables every helper trigger immediately.
            assembly.Clear();

            for (int i = 0; i < releasedShards.Count; i++)
            {
                var shard = releasedShards[i];
                Vector3 outward = Vector3.ProjectOnPlane(shard.WorldBounds.center - center, Vector3.up).normalized;
                if (tableCollider != null)
                {
                    float penetration = tableCollider.bounds.max.y + .014f - shard.WorldBounds.min.y;
                    if (penetration > 0f) shard.transform.position += Vector3.up * penetration;
                }
                shard.ReleaseFromRepair(direction * slideSpeed + outward * outwardSpeed + Vector3.up * .08f);
                shard.ApplyRepairSlideMaterial(slideMaterial);
                shard.Body.angularVelocity = new Vector3(Mathf.Sin(i * 2.4f), .3f, Mathf.Cos(i * 2.4f)) * 2.1f;
            }

            // Convex fracture hulls overlap at their cuts; avoid a separation explosion.
            for (int i = 0; i < releasedShards.Count; i++)
            for (int j = i + 1; j < releasedShards.Count; j++)
            {
                var first = releasedShards[i].GetComponent<Collider>();
                var second = releasedShards[j].GetComponent<Collider>();
                if (first != null && second != null) Physics.IgnoreCollision(first, second, true);
            }
            Physics.SyncTransforms();

            float elapsed = 0f;
            var wait = new WaitForFixedUpdate();
            while (elapsed < collapseDuration)
            {
                yield return wait;
                elapsed += Time.fixedDeltaTime;
                foreach (var shard in releasedShards)
                {
                    if (shard == null || shard.IsHeld || shard.IsInRepair || shard.PlacedSurface != null) continue;
                    if (tableCollider == null) continue;
                    Bounds pieceBounds = shard.WorldBounds;
                    // Keep the slick contact on the desk, then recover normal floor friction.
                    if (pieceBounds.max.y < tableCollider.bounds.max.y - .1f)
                    {
                        shard.RestoreRepairPhysics();
                        continue;
                    }
                    if (!IsAboveTable(pieceBounds)) continue;
                    // A small assisted slide prevents flat thin fragments resting on the desk.
                    Vector3 velocity = shard.Body.linearVelocity;
                    float speed = Vector3.Dot(velocity, direction);
                    if (speed < slideSpeed)
                        shard.Body.linearVelocity = velocity + direction * Mathf.Min(slideSpeed - speed, Time.fixedDeltaTime * 4f);
                    shard.Body.WakeUp();
                }
            }
            RestorePhysics();
        }

        private bool IsAboveTable(Bounds piece)
        {
            Bounds table = tableCollider.bounds;
            return piece.center.x >= table.min.x && piece.center.x <= table.max.x &&
                piece.center.z >= table.min.z && piece.center.z <= table.max.z &&
                piece.min.y <= table.max.y + .15f && piece.center.y >= table.max.y - .015f;
        }

        public void RestorePhysics()
        {
            foreach (var shard in releasedShards)
                if (shard != null) shard.RestoreRepairPhysics();
            releasedShards.Clear();
        }

        private void OnDisable() => RestorePhysics();

        private void OnDestroy()
        {
            RestorePhysics();
            if (slideMaterial != null) Destroy(slideMaterial);
        }
    }
}
