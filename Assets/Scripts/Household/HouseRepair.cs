using MomsComing.PlanterPrototype;
using StarterAssets;
using UnityEngine;

namespace Home
{
    /// <summary>Connects the current round's physical pieces to the shared repair minigame.</summary>
    public sealed class HouseRepair : MonoBehaviour
    {
        public HouseInteractionController house;
        public HouseStorage storage;
        public PlanterPlacementSurface surface;
        public Collider tabletop;
        public Behaviour cameraBrain;
        public FirstPersonController movement;
        public StarterAssetsInputs inputs;
        public PlanterShardInteractable Held { get; private set; }
        public PlanterRepairController Controller => surface.repairController;
        public bool CanStart { get; private set; }
        public string Hint => CanStart ? $"[Enter] 화분 조립  {surface.OccupiedCount} / {surface.Capacity}   ·   {GlueStatus}" :
            Held ? "거실 원형 탁자에 조각 놓기" : Controller.HasGlue ? GlueStatus : null;
        string GlueStatus => Controller.HasGlue ? "본드 보유" : "본드 없음";

        PlanterShardInteractable focused;
        BreakablePlanter batch;
        bool takeGlue, place;
        bool wasMoving, wasTracking, wasLocked, wasLooking, wasVisible;
        CursorLockMode previousLock;

        internal void ResetRound()
        {
            Controller.AbortRepair();
            Controller.BindHouse(null, SetMode, Restore);
            // Detached pieces must leave the camera and persistent slots with the old round.
            if (Held) Held.ResetInteractionState();
            foreach (var shard in surface.GetStoredShards()) shard.ResetInteractionState();
            surface.ClearOccupancy();
            Held = null;
            batch = null;
            ClearFocus();
            storage.ResetRound();
        }

        internal void ClearFocus()
        {
            CanStart = takeGlue = place = false;
            focused = null;
        }

        internal string Focus(Collider hit)
        {
            if (Controller.IsActive) return null;
            if (hit == storage.glue.pickupCollider)
            {
                takeGlue = !Held && storage.CanCollect;
                return takeGlue ? storage.glue.prompt : null;
            }

            var shard = hit.GetComponentInParent<PlanterShardInteractable>();
            bool onTable = hit == tabletop || (shard && shard.PlacedSurface == surface);
            if (Held)
            {
                place = onTable && !house.planters.At(0) && surface.CanPlace(Held);
                return place ? "[E] 화분 조각 놓기" : null;
            }

            CanStart = onTable && surface.CanRepair && batch && !house.planters.At(0);
            if (shard && shard.CanPickUp && shard.planter.transform.IsChildOf(house.planters.transform))
            {
                if (house.planters.At(0)) return "먼저 거실 탁자의 화분을 옮기세요";
                if (surface.OccupiedCount > 0 && shard.planter != batch) return "탁자에 다른 화분의 조각이 있습니다";
                focused = shard;
                return "[E] 화분 조각 줍기";
            }
            return CanStart ? "[E] 화분 조립" : null;
        }

        internal bool Use()
        {
            if (takeGlue) return storage.CanCollect && storage.glue.TryCollect();
            if (place && Held && surface.CanPlace(Held))
            {
                RestOnTable(Held);
                if (!surface.Store(Held)) return false;
                batch = Held.planter;
                Held = null;
                return true;
            }
            if (!Held && focused && focused.CanPickUp)
            {
                Held = focused;
                Held.Carry(house.viewCamera.transform, new Vector3(.20f, -.145f, .49f),
                    house.holdEulerAngles, .21f);
                return true;
            }
            return TryStart();
        }

        void RestOnTable(PlanterShardInteractable shard)
        {
            var slot = surface.GetSlot(shard);
            var pose = shard.planter.GetOriginalShardPose(shard.shardIndex);
            var outward = Vector3.ProjectOnPlane(pose.position, Vector3.up);
            // The base occupies the centre. Lay the four rim and four wall pieces
            // around it with their long edges pointing across the table radius.
            var radial = Quaternion.Euler(0, shard.shardIndex * 45, 0);
            bool isBase = shard.shardIndex == surface.Capacity - 1;
            var rotation = isBase ? Quaternion.identity :
                radial * Quaternion.Euler(90, 90, 0) * Quaternion.Inverse(Quaternion.LookRotation(outward));
            rotation *= pose.rotation;
            var mesh = shard.GetComponent<MeshFilter>().sharedMesh;
            float bottom = float.PositiveInfinity;
            foreach (var vertex in mesh.vertices)
                bottom = Mathf.Min(bottom, (rotation * Vector3.Scale(vertex, shard.OriginalWorldScale)).y);
            var center = tabletop.bounds.center;
            if (!isBase) center += radial * Vector3.forward * .35f;
            center.y = tabletop.bounds.max.y + .002f - bottom;
            slot.SetPositionAndRotation(center, rotation);
        }

        public bool TryStart()
        {
            if (!CanStart || Held || !batch || Controller.IsActive || house.planters.At(0) ||
                batch.spill.IsPouring || !surface.CanRepair) return false;
            Controller.BindHouse(batch, SetMode, Restore);
            return Controller.TryBeginRepair(surface);
        }

        bool Restore(BreakablePlanter shell) => house.planters.TryRepairAt(shell, 0);

        void SetMode(bool active)
        {
            if (active)
            {
                wasMoving = movement.enabled;
                wasTracking = cameraBrain.enabled;
                wasLocked = inputs.cursorLocked;
                wasLooking = inputs.cursorInputForLook;
                wasVisible = Cursor.visible;
                previousLock = Cursor.lockState;
            }
            house.IntroActive = active;
            movement.enabled = !active && wasMoving;
            cameraBrain.enabled = !active && wasTracking;
            inputs.cursorLocked = !active && wasLocked;
            inputs.cursorInputForLook = !active && wasLooking;
            inputs.look = Vector2.zero;
            inputs.jump = false;
            Cursor.lockState = active ? CursorLockMode.None : previousLock;
            Cursor.visible = active || wasVisible;
            ClearFocus();
        }
    }
}
