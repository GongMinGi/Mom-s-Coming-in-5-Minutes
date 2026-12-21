using System.Collections;
using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    public enum PlanterRepairState { Inactive, Assembling, Evaluating, Collapsing, Completed }

    /// <summary>Owns a repair session and always returns control and pieces to the world.</summary>
    [DisallowMultipleComponent]
    public sealed class PlanterRepairController : MonoBehaviour
    {
        [SerializeField] private BreakablePlanter planter;
        [SerializeField] private PlanterDemoController player;
        [SerializeField] private PlanterRepairCamera repairCamera;
        [SerializeField] private PlanterRepairAssembly assembly;
        [SerializeField] private PlanterRepairCollapse collapse;
        [SerializeField] private PlanterRepairView view;
        [SerializeField] private PlanterRepairVisual visual;
        [SerializeField] private bool hasGlue;
        [SerializeField, Min(0f)] private float resultDelay = 1.1f;
        [SerializeField, Min(0f)] private float successDelay = 1.2f;

        private PlanterPlacementSurface activeSurface;
        private BreakablePlanter subscribedPlanter;

        public PlanterRepairState State { get; private set; }
        public bool IsActive => State != PlanterRepairState.Inactive;
        public bool HasGlue => hasGlue;

        private void OnEnable() => SubscribeToPlanter();

        private void SubscribeToPlanter()
        {
            if (subscribedPlanter == planter) return;
            if (subscribedPlanter != null) subscribedPlanter.Resetting -= AbortRepair;
            subscribedPlanter = planter;
            if (subscribedPlanter != null) subscribedPlanter.Resetting += AbortRepair;
        }

        public bool TryBeginRepair(PlanterPlacementSurface surface)
        {
            if (!isActiveAndEnabled || IsActive || surface == null || !surface.CanRepair ||
                planter == null || !planter.IsBroken || planter.ShardCount == 0 ||
                player == null || repairCamera == null || !repairCamera.IsReady ||
                assembly == null || !assembly.IsReady || collapse == null || view == null || visual == null)
                return false;

            var shards = surface.GetStoredShards();
            if (shards.Count == 0 || shards.Exists(shard => shard == null || shard.planter != planter ||
                    shard.shardIndex < 0 || shard.shardIndex >= planter.ShardCount || shard.IsInRepair))
                return false;

            SubscribeToPlanter();
            activeSurface = surface;
            State = PlanterRepairState.Assembling;
            player.SetRepairMode(true);
            repairCamera.EnterRepair();
            assembly.Prepare(planter, shards);
            view.Show();
            RefreshCount();
            return true;
        }

        public void EvaluateRepair()
        {
            if (State != PlanterRepairState.Assembling) return;
            RefreshCount();
            if (!assembly.AreAllCollectedPiecesSnapped) return;

            visual.ClearHighlight();
            State = PlanterRepairState.Evaluating;
            bool missingPieces = assembly.SnappedCount < planter.ShardCount;
            if (missingPieces || !hasGlue)
            {
                string message = missingPieces ? "조각이 부족하다.." : string.Empty;
                if (!hasGlue) message += (missingPieces ? "\n" : string.Empty) + "본드가 없다..";
                StartCoroutine(FailRepair(message));
            }
            else StartCoroutine(CompleteRepair());
        }

        private void RefreshCount()
        {
            view.UpdatePieceCount(assembly.SnappedCount, assembly.CollectedCount, planter.ShardCount);
            view.UpdateGlue(hasGlue);
        }

        private IEnumerator FailRepair(string message)
        {
            view.ShowResult(message);
            yield return new WaitForSecondsRealtime(resultDelay);
            State = PlanterRepairState.Collapsing;
            yield return collapse.Collapse(assembly);
            ExitRepair();
        }

        private IEnumerator CompleteRepair()
        {
            assembly.ResetRotation();
            Pose repairedPose = assembly.AssembledPose;
            var restoredShards = new PlanterShardInteractable[assembly.Pieces.Count];
            for (int i = 0; i < restoredShards.Length; i++) restoredShards[i] = assembly.Pieces[i].Shard;
            // Disable temporary selection triggers before restoring the real collider hierarchy.
            assembly.Clear(true);
            if (!planter.CompleteRepair(repairedPose))
            {
                // Invalid/destroyed plant references must never strand frozen repair pieces.
                foreach (var shard in restoredShards)
                {
                    if (shard == null) continue;
                    PlanterRepairOutline.RemoveFrom(shard.transform);
                    if (!shard.ReturnToSurface(activeSurface)) shard.ReleaseFromRepair(Vector3.zero);
                }
                view.ShowResult("수리할 수 없다..");
                yield return new WaitForSecondsRealtime(resultDelay);
                ExitRepair();
                yield break;
            }

            hasGlue = false;
            State = PlanterRepairState.Completed;
            view.UpdateGlue(hasGlue);
            view.ShowResult("수리 완료!");
            yield return new WaitForSecondsRealtime(successDelay);
            ExitRepair();
        }

        public void CancelRepair()
        {
            if (State == PlanterRepairState.Assembling) AbortRepair();
        }

        /// <summary>Call before external resets; also handles disabling/unloading mid-session.</summary>
        public void AbortRepair()
        {
            if (!IsActive) return;
            StopAllCoroutines();
            if (visual != null) visual.ClearHighlight();
            if (assembly != null)
            {
                if (assembly.CollectedCount > 0) assembly.RestorePieces(activeSurface);
                assembly.Clear();
            }
            if (collapse != null) collapse.RestorePhysics();
            ExitRepair();
        }

        private void ExitRepair()
        {
            if (view != null) view.Hide();
            if (repairCamera != null) repairCamera.ExitRepair();
            if (player != null) player.SetRepairMode(false);
            activeSurface = null;
            State = PlanterRepairState.Inactive;
        }

        public void SetHasGlue(bool value)
        {
            hasGlue = value;
            if (view != null && IsActive) view.UpdateGlue(hasGlue);
        }

        private void OnDisable()
        {
            AbortRepair();
            if (subscribedPlanter != null) subscribedPlanter.Resetting -= AbortRepair;
            subscribedPlanter = null;
        }
    }
}
