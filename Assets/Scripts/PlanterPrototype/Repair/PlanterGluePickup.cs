using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>A single use glue bottle collected through the same range-limited E interaction as shards.</summary>
    [DisallowMultipleComponent]
    public sealed class PlanterGluePickup : MonoBehaviour
    {
        public PlanterRepairController repair;
        public Renderer[] bottleRenderers = new Renderer[0];
        public Collider pickupCollider;
        public string prompt = "[E] 본드 줍기";
        public bool IsAvailable { get; private set; } = true;

        public bool TryCollect()
        {
            if (!IsAvailable || !repair || repair.IsActive || repair.HasGlue) return false;
            repair.SetHasGlue(true);
            SoundManager.Play(Cue.Pickup);
            IsAvailable = false;
            if (pickupCollider) pickupCollider.enabled = false;
            foreach (Renderer part in bottleRenderers) if (part) part.enabled = false;
            return true;
        }

        /// <summary>Prototype reset replenishes the bottle as well as the planter.</summary>
        public void ResetPickup()
        {
            IsAvailable = true;
            if (pickupCollider) pickupCollider.enabled = true;
            foreach (Renderer part in bottleRenderers) if (part) part.enabled = true;
        }
    }
}
