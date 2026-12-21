using MomsComing.PlanterPrototype;
using UnityEngine;

namespace Home
{
    public sealed class HouseStorage : MonoBehaviour
    {
        [System.Serializable]
        public struct Spot
        {
            public HouseOpening opening;
            public Transform anchor;
        }

        public HouseOpening[] panels;
        public Spot[] spots;
        public PlanterGluePickup glue;
        public HouseOpening HidingPlace { get; private set; }
        public bool CanCollect => glue.IsAvailable && HidingPlace && HidingPlace.IsOpen &&
            !HidingPlace.IsMoving && !glue.repair.IsActive && !glue.repair.HasGlue;

        public void ResetRound()
        {
            foreach (var panel in panels) panel.SetOpen(false, true);
            var spot = spots[Random.Range(0, spots.Length)];
            HidingPlace = spot.opening;
            glue.transform.SetParent(spot.anchor, false);
            glue.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            glue.repair.SetHasGlue(false);
            glue.ResetPickup();
        }
    }
}
