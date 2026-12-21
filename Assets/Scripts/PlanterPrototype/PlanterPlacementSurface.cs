using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Prepared, nonoverlapping poses, one per shard, on a designated piece of furniture.</summary>
    [DisallowMultipleComponent]
    public sealed class PlanterPlacementSurface : MonoBehaviour
    {
        public string actionName = "Place";
        [Tooltip("Each index matches PlanterShardInteractable.shardIndex. Positions are shard pivot positions, not surface contact points.")]
        public Transform[] slots = new Transform[0];

        public int Capacity => slots == null ? 0 : slots.Length;
        public int OccupiedCount
        {
            get
            {
                EnsureOccupants();
                int count = 0;
                foreach (PlanterShardInteractable occupant in occupants)
                    if (occupant != null) count++;
                return count;
            }
        }

        private PlanterShardInteractable[] occupants;

        public Transform GetSlot(PlanterShardInteractable shard)
        {
            int index = shard != null ? shard.shardIndex : -1;
            return index >= 0 && index < Capacity ? slots[index] : null;
        }

        public PlanterShardInteractable GetOccupant(int index)
        {
            EnsureOccupants();
            return index >= 0 && index < occupants.Length ? occupants[index] : null;
        }

        public bool CanPlace(PlanterShardInteractable shard)
        {
            if (!isActiveAndEnabled || GetSlot(shard) == null) return false;
            EnsureOccupants();
            return occupants[shard.shardIndex] == null || occupants[shard.shardIndex] == shard;
        }

        public PlanterShardInteractable TryGetRetrievable(Vector3 nearPoint)
        {
            EnsureOccupants();
            PlanterShardInteractable nearest = null;
            float nearestDistance = float.PositiveInfinity;
            foreach (PlanterShardInteractable candidate in occupants)
            {
                if (candidate == null || !candidate.CanPickUp || candidate.PlacedSurface != this) continue;
                float distance = (candidate.transform.position - nearPoint).sqrMagnitude;
                if (distance >= nearestDistance) continue;
                nearestDistance = distance;
                nearest = candidate;
            }
            return nearest;
        }

        internal bool Store(PlanterShardInteractable shard)
        {
            if (!CanPlace(shard)) return false;
            occupants[shard.shardIndex] = shard;
            shard.Place(this, slots[shard.shardIndex]);
            return true;
        }

        internal void Release(PlanterShardInteractable shard)
        {
            EnsureOccupants();
            for (int i = 0; i < occupants.Length; i++)
                if (occupants[i] == shard) occupants[i] = null;
        }

        public void ClearOccupancy()
        {
            EnsureOccupants();
            System.Array.Clear(occupants, 0, occupants.Length);
        }

        private void EnsureOccupants()
        {
            if (occupants == null || occupants.Length != Capacity)
                occupants = new PlanterShardInteractable[Capacity];
        }
    }
}
