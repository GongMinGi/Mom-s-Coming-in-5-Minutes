using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MomsComing.PlanterPrototype
{
    /// <summary>One centre-screen ray and E handle all ceramic pickup and furniture placement.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public sealed class PlanterInteractionController : FirstPersonInteraction
    {
        public BreakablePlanter planter;
        public PlanterShardInteractable[] shards = new PlanterShardInteractable[0];
        public PlanterPlacementSurface[] surfaces = new PlanterPlacementSurface[0];
        public PlanterGluePickup[] gluePickups = new PlanterGluePickup[0];
        public PlanterShardInteractable HeldShard { get; private set; }
        public PlanterShardInteractable FocusedShard { get; private set; }
        public PlanterPlacementSurface FocusedSurface { get; private set; }
        public PlanterPlacementSurface FocusedRepairSurface { get; private set; }
        public PlanterGluePickup FocusedGlue { get; private set; }
        bool floorFocused;
        Vector3 floorPosition;
        protected override Transform HeldTransform => HeldShard != null ? HeldShard.transform : null;
        protected override string SecondaryPrompt => FocusedRepairSurface != null ? "[Enter] 수리할까?" : null;

        protected override bool HandleExtraInput()
        {
#if ENABLE_INPUT_SYSTEM
            var keyboard = Keyboard.current;
            return keyboard != null && (keyboard.enterKey.wasPressedThisFrame ||
                keyboard.numpadEnterKey.wasPressedThisFrame) && TryStartRepair();
#else
            return (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && TryStartRepair();
#endif
        }

        protected override FocusResult FocusHit(RaycastHit hit)
        {
            Collider hitCollider = hit.collider;
            var glue = hitCollider.GetComponentInParent<PlanterGluePickup>();
            if (glue != null && glue.IsAvailable && glue.repair != null && !glue.repair.HasGlue)
            {
                FocusedGlue = glue;
                FocusPrompt = glue.prompt;
                return FocusResult.Selected;
            }
            if (planter == null || !planter.IsBroken) return FocusResult.Ignore;

            var shard = hitCollider.GetComponentInParent<PlanterShardInteractable>();
            if (shard != null)
            {
                if (shard.planter != planter) return FocusResult.Blocked;
                SetRepairFocus(shard.PlacedSurface);
                if (HeldShard == null && shard.CanPickUp)
                {
                    FocusedShard = shard;
                    FocusPrompt = "[E] Pick up";
                    return FocusResult.Selected;
                }
                return HeldShard != null && shard.PlacedSurface != null && FocusSurface(shard.PlacedSurface)
                    ? FocusResult.Selected : FocusResult.Blocked;
            }

            var target = hitCollider.GetComponentInParent<PlanterPlacementTarget>();
            if (target == null || target.surface == null) return FocusResult.Ignore;
            if (!IsDesignated(target.surface)) return FocusResult.Blocked;
            SetRepairFocus(target.surface);
            if (HeldShard != null)
                return target.allowPlacement && FocusSurface(target.surface)
                    ? FocusResult.Selected : FocusResult.Blocked;
            if (!target.allowRetrieval) return FocusResult.Blocked;
            FocusedShard = target.surface.TryGetRetrievable(hit.point);
            if (FocusedShard != null)
            {
                FocusPrompt = "[E] Pick up";
                return FocusResult.Selected;
            }
            return FocusedRepairSurface != null ? FocusResult.Blocked : FocusResult.Ignore;
        }

        protected override bool FocusFallback(Ray ray)
        {
            if (!HeldShard) return false;
            floorFocused = HeldShard.TryGetFloorPosition(ray, playerRoot, interactionMask, out floorPosition);
            FocusPrompt = floorFocused ? "[E] 화분 조각 바닥에 놓기" : "바닥에 내려놓을 공간이 필요합니다";
            return floorFocused;
        }

        /// <summary>수리 가능한 표면을 별도로 기록한다.</summary>
        private void SetRepairFocus(PlanterPlacementSurface surface)
        {
            if(HeldShard==null && IsDesignated(surface) && surface.CanRepair) FocusedRepairSurface=surface;
        }
        /// <summary>현재 표면에서 수리를 시작한다.</summary>
        private bool TryStartRepair()
        {
            if(!FocusedRepairSurface || !FocusedRepairSurface.repairController) return false;
            if(!FocusedRepairSurface.repairController.TryBeginRepair(FocusedRepairSurface)) return false;
            ClearFocus(); return true;
        }
        private bool FocusSurface(PlanterPlacementSurface surface)
        {
            if (HeldShard == null || !IsDesignated(surface) || !surface.CanPlace(HeldShard)) return false;
            FocusedSurface = surface;
            FocusPrompt = "[E] " + surface.actionName;
            return true;
        }

        private bool IsDesignated(PlanterPlacementSurface surface)
        {
            if (surface == null || !surface.isActiveAndEnabled || surfaces == null) return false;
            foreach (PlanterPlacementSurface allowed in surfaces)
                if (allowed == surface) return true;
            return false;
        }

        public bool TryPickup(PlanterShardInteractable shard)
        {
            return RefreshFocus() && FocusedShard == shard && InteractWithFocus();
        }

        public bool TryPlace(PlanterPlacementSurface surface)
        {
            return RefreshFocus() && FocusedSurface == surface && InteractWithFocus();
        }

        protected override bool InteractWithFocus()
        {
            if (FocusedGlue != null)
            {
                bool collected = FocusedGlue.TryCollect();
                ClearFocus();
                return collected;
            }
            if (planter == null || !planter.IsBroken || viewCamera == null) return false;
            if (HeldShard == null)
            {
                PlanterShardInteractable shard = FocusedShard;
                if (shard == null || shard.planter != planter || !shard.CanPickUp) return false;
                shard.Carry(viewCamera.transform, holdPosition, holdEulerAngles, heldDisplaySize);
                HeldShard = shard;
                ClearFocus();
                return true;
            }
            if (floorFocused)
            {
                if (!HeldShard.PlaceOnFloor(floorPosition)) return false;
            }
            else
            {
                if (FocusedSurface == null || !IsDesignated(FocusedSurface)) return false;
                if (!FocusedSurface.Store(HeldShard)) return false;
            }
            HeldShard = null;
            ClearFocus();
            return true;
        }

        /// <summary>Call immediately before BreakablePlanter.ResetPrototype.</summary>
        public void ResetInteraction()
        {
            if (surfaces != null)
                foreach (PlanterPlacementSurface surface in surfaces)
                    if (surface != null && surface.repairController != null) surface.repairController.AbortRepair();
            if (shards != null)
                foreach (PlanterShardInteractable shard in shards)
                    if (shard != null) shard.ResetInteractionState();
            if (surfaces != null)
                foreach (PlanterPlacementSurface surface in surfaces)
                    if (surface != null) surface.ClearOccupancy();
            HeldShard = null;
            ClearFocus();
        }

        protected override void ClearFocus()
        {
            floorFocused = false;
            FocusedGlue = null;
            FocusedRepairSurface = null;
            FocusedShard = null;
            FocusedSurface = null;
            base.ClearFocus();
        }
    }
}
