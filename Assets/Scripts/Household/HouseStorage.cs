using MomsComing.PlanterPrototype;
using UnityEngine;

namespace Home
{
    public sealed class HouseStorage : MonoBehaviour
    {
        public enum Area { KidsRoom, LivingRoomAndEntry }

        [System.Serializable]
        public struct Spot
        {
            public HouseOpening opening;
            public Transform anchor;
            public Area area;
        }

        public HouseOpening[] panels;
        public Spot[] spots;
        public HouseShardDrawer[] drawers = new HouseShardDrawer[0];
        public PlanterGluePickup glue;
        public HouseOpening HidingPlace { get; private set; }
        public bool CanCollect => glue.IsAvailable && HidingPlace && HidingPlace.IsOpen &&
            !HidingPlace.IsMoving && !glue.repair.IsActive && !glue.repair.HasGlue;

        public void ResetRound()
        {
            foreach (var drawer in drawers) if (drawer) drawer.ResetContents();
            foreach (var panel in panels) panel.SetOpen(false, true);
            // Give each occupied area an equal chance, regardless of its drawer count.
            var kids = System.Array.FindAll(spots, s => s.area == Area.KidsRoom);
            var shared = System.Array.FindAll(spots, s => s.area == Area.LivingRoomAndEntry);
            var candidates = spots;
            if (kids.Length > 0 && shared.Length > 0)
                candidates = Random.Range(0, 2) == 0 ? kids : shared;
            var spot = candidates[Random.Range(0, candidates.Length)];
            HidingPlace = spot.opening;
            glue.transform.SetParent(spot.anchor, false);
            glue.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            glue.repair.SetHasGlue(false);
            glue.ResetPickup();
        }
    }
}
