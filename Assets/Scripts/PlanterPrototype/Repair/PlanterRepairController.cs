using System.Collections;
using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    public enum PlanterRepairState { Inactive, Assembling, Evaluating, Collapsing, Completed, Gluing }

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
        [SerializeField] private PlanterGlueMinigame glueMinigame;
        [SerializeField] private bool hasGlue;
        [SerializeField, Min(0f)] private float resultDelay = 1.1f;
        [SerializeField, Min(0f)] private float successDelay = 1.2f;

        [Header("Testing")]
        [SerializeField, Tooltip("Skip collecting and assembling on Play. R restarts directly at the glue stage while enabled.")]
        private bool startAtGlueStageForTesting;
        [SerializeField, Tooltip("Table used to return the prepared shards when the glue test is cancelled.")]
        private PlanterPlacementSurface glueTestSurface;
        [SerializeField] private Home.HouseRepair houseRepair;

        private PlanterPlacementSurface activeSurface;
        private BreakablePlanter subscribedPlanter;
        private Coroutine queuedGlueTest;
        private bool preparingGlueTest;

        public PlanterRepairState State { get; private set; }
        public bool IsActive => State != PlanterRepairState.Inactive;
        public bool HasGlue => hasGlue;
        private System.Action<bool> switchMode;
        private System.Func<BreakablePlanter, bool> restoreShell;

        // The house spawns its pots per round and owns the destination slot.
        public void BindHouse(BreakablePlanter shell, System.Action<bool> mode,
            System.Func<BreakablePlanter, bool> restore)
        {
            if (IsActive) throw new System.InvalidOperationException("Cannot replace a repair in progress");
            planter = shell;
            switchMode = mode;
            restoreShell = restore;
            SubscribeToPlanter();
        }

        private void OnEnable() => SubscribeToPlanter();

        private void Start()
        {
            if (startAtGlueStageForTesting) QueueGlueTest();
        }

        private void Update()
        {
            if (startAtGlueStageForTesting && houseRepair && UnityEngine.InputSystem.Keyboard.current?.rKey.wasPressedThisFrame == true)
                StartGlueStageForTesting();
        }

        private void SubscribeToPlanter()
        {
            if (subscribedPlanter == planter) return;
            if (subscribedPlanter != null) subscribedPlanter.Resetting -= OnPlanterResetting;
            subscribedPlanter = planter;
            if (subscribedPlanter != null) subscribedPlanter.Resetting += OnPlanterResetting;
        }

        private void OnPlanterResetting()
        {
            AbortRepair();
            if (startAtGlueStageForTesting && !preparingGlueTest && isActiveAndEnabled) QueueGlueTest();
        }

        private void QueueGlueTest()
        {
            if (queuedGlueTest != null) StopCoroutine(queuedGlueTest);
            queuedGlueTest = StartCoroutine(BeginGlueTestNextFrame());
        }

        private IEnumerator BeginGlueTestNextFrame()
        {
            // Let player Start and the complete R reset finish before taking over the camera/cursor.
            yield return null;
            queuedGlueTest = null;
            StartGlueStageForTesting();
        }

        [ContextMenu("Start Glue Stage For Testing (Play Mode)")]
        public void StartGlueStageForTesting()
        {
            if (!Application.isPlaying || !isActiveAndEnabled || preparingGlueTest) return;
            // House owns the runtime shell, shared controls, bottle and table slots.
            if (houseRepair)
            {
                if (!glueMinigame || !glueMinigame.IsReady || houseRepair.surface != glueTestSurface ||
                    !houseRepair.PrepareGlueTest())
                {
                    Debug.LogWarning("House glue test requires an available player, repair table and planter.", this);
                    return;
                }
                assembly.SnapAllPiecesForTesting();
                EvaluateRepair();
                return;
            }
            if (planter == null || player == null || repairCamera == null || !repairCamera.IsReady ||
                assembly == null || !assembly.IsReady || visual == null || view == null || collapse == null ||
                glueMinigame == null || !glueMinigame.IsReady || glueTestSurface == null || !glueTestSurface.isActiveAndEnabled ||
                !glueTestSurface.allowRepair || glueTestSurface.repairController != this ||
                glueTestSurface.Capacity < planter.ShardCount || planter.ShardCount == 0 || player.planter != planter)
            {
                Debug.LogWarning("Glue test requires the complete repair setup and its table surface.", this);
                return;
            }
            var shards = new System.Collections.Generic.List<PlanterShardInteractable>();
            for (int i = 0; i < planter.ShardCount; i++)
            {
                var body = planter.ceramicShards[i];
                var shard = body != null ? body.GetComponent<PlanterShardInteractable>() : null;
                if (shard == null || shard.planter != planter || shard.shardIndex != i || glueTestSurface.GetSlot(shard) == null)
                {
                    Debug.LogWarning("Glue test requires every real shard and its matching table slot.", this);
                    return;
                }
                shards.Add(shard);
            }
            if (queuedGlueTest != null) StopCoroutine(queuedGlueTest);
            queuedGlueTest = null;
            AbortRepair();
            preparingGlueTest = true;
            queuedGlueTest = StartCoroutine(PrepareGlueTestPieces(shards));
        }

        private IEnumerator PrepareGlueTestPieces(System.Collections.Generic.List<PlanterShardInteractable> shards)
        {
            try
            {
                player.ResetPlanter();
                // Reset destroys old outline/piece helpers at frame end, including a completed glued pot.
                yield return null;
                if (!planter.PrepareGlueTest()) yield break;
                foreach (var shard in shards)
                    if (!glueTestSurface.Store(shard)) yield break;
                // Collect the actual pickup too, so its bottle does not remain on the desk.
                if (player.interaction != null && player.interaction.gluePickups != null)
                    foreach (var pickup in player.interaction.gluePickups)
                        if (pickup != null && pickup.repair == this) pickup.TryCollect();
                SetHasGlue(true);
                if (!TryBeginRepair(glueTestSurface)) yield break;
                assembly.SnapAllPiecesForTesting();
                EvaluateRepair();
            }
            finally { preparingGlueTest = false; queuedGlueTest = null; }
        }

        public bool TryBeginRepair(PlanterPlacementSurface surface)
        {
            if (!isActiveAndEnabled || IsActive || surface == null || !surface.CanRepair ||
                planter == null || !planter.IsBroken || planter.ShardCount == 0 ||
                (player == null && switchMode == null) || repairCamera == null || !repairCamera.IsReady ||
                assembly == null || !assembly.IsReady || collapse == null || view == null || visual == null ||
                (glueMinigame != null && !glueMinigame.IsReady))
                return false;

            var shards = surface.GetStoredShards();
            if (shards.Count == 0 || shards.Exists(shard => shard == null || shard.planter != planter ||
                    shard.shardIndex < 0 || shard.shardIndex >= planter.ShardCount || shard.IsInRepair))
                return false;

            SubscribeToPlanter();
            activeSurface = surface;
            State = PlanterRepairState.Assembling;
            SoundManager.Play(Cue.Confirm);
            if (switchMode != null) switchMode(true);
            else player.SetRepairMode(true);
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
            else StartCoroutine(GlueAndCompleteRepair());
        }

        private IEnumerator GlueAndCompleteRepair()
        {
            if (glueMinigame != null)
            {
                State = PlanterRepairState.Gluing;
                yield return glueMinigame.Run(view);
                // The collected bottle remains available for every later repair in this round.
                State = PlanterRepairState.Evaluating;
                bool failed = glueMinigame.Outcome == PlanterGlueOutcome.Failed;
                if (failed) SoundManager.Play(Cue.Warning);
                if (failed) glueMinigame.SetResultMessage(glueMinigame.StoppedEarly
                    ? "접착이 부족해 화분이 무너졌다" : "본드 접합 시간이 끝났다\n접합에 실패했다");
                yield return new WaitForSecondsRealtime(resultDelay);
                if (failed)
                {
                    yield return CollapseAndExit();
                    yield break;
                }
            }
            yield return CompleteRepair();
        }

        private void RefreshCount()
        {
            view.UpdatePieceCount(assembly.SnappedCount, assembly.CollectedCount, planter.ShardCount);
            view.UpdateGlue(hasGlue);
        }

        private IEnumerator FailRepair(string message)
        {
            SoundManager.Play(Cue.Warning);
            view.ShowResult(message);
            yield return new WaitForSecondsRealtime(resultDelay);
            yield return CollapseAndExit();
        }

        private IEnumerator CollapseAndExit()
        {
            State = PlanterRepairState.Collapsing;
            SoundManager.Play(Cue.Scatter);
            visual.ClearHighlight();
            // A shard dragged to a screen corner is still on the camera's drag plane.
            foreach (var piece in assembly.Pieces)
                if (piece && piece.transform.parent == assembly.DraggingRoot) assembly.ReturnToPile(piece);
            // Return the view as the shards fall. Keep the session busy until friction is restored.
            RestoreFirstPerson();
            yield return StartCoroutine(collapse.Collapse(assembly));
            State = PlanterRepairState.Inactive;
        }

        private IEnumerator CompleteRepair()
        {
            assembly.ResetRotation();
            Pose repairedPose = assembly.AssembledPose;
            bool keepGlue = glueMinigame != null && glueMinigame.Outcome == PlanterGlueOutcome.Glued;
            // Only the clean result can use a future replacement appearance. Real glue stays on real ceramic.
            GameObject resultModel = glueMinigame != null && !keepGlue ? glueMinigame.GetResultModel() : null;
            PlanterGluePaint.RetainedMarks retainedGlue = keepGlue ? glueMinigame.TakePaintMarks() : null;
            if (glueMinigame != null) glueMinigame.Clear();
            var restoredShards = new PlanterShardInteractable[assembly.Pieces.Count];
            for (int i = 0; i < restoredShards.Length; i++) restoredShards[i] = assembly.Pieces[i].Shard;
            // Disable temporary selection triggers before restoring the real collider hierarchy.
            assembly.Clear(glueMinigame == null || keepGlue);
            bool restored = restoreShell != null ? restoreShell(planter) : planter.CompleteRepair(repairedPose, resultModel);
            if (!restored)
            {
                retainedGlue?.Dispose();
                // Invalid/destroyed plant references must never strand frozen repair pieces.
                foreach (var shard in restoredShards)
                {
                    if (shard == null) continue;
                    PlanterRepairOutline.RemoveFrom(shard.transform);
                    if (!shard.ReturnToSurface(activeSurface)) shard.ReleaseFromRepair(Vector3.zero);
                }
                view.Show();
                SoundManager.Play(Cue.Warning);
                view.ShowResult("수리할 수 없다..");
                yield return new WaitForSecondsRealtime(resultDelay);
                ExitRepair();
                yield break;
            }
            if (retainedGlue != null) planter.SetRepairGlue(retainedGlue);

            State = PlanterRepairState.Completed;
            SoundManager.Play(Cue.Success);
            view.Show();
            view.UpdateGlue(hasGlue);
            view.ShowResult("수리 완료!");
            yield return new WaitForSecondsRealtime(successDelay);
            ExitRepair();
        }

        public void CancelRepair()
        {
            // Esc resolves a live attempt. Scene shutdown and round reset use AbortRepair.
            if (State == PlanterRepairState.Gluing) glueMinigame.FinishEarly();
            else if (State == PlanterRepairState.Assembling) StartCoroutine(CollapseAndExit());
        }

        /// <summary>Call before external resets; also handles disabling/unloading mid-session.</summary>
        public void AbortRepair()
        {
            if (!IsActive) return;
            StopAllCoroutines();
            queuedGlueTest = null;
            if (glueMinigame != null) glueMinigame.Clear();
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
            // An external reset can interrupt the slide after control has already returned.
            if (State != PlanterRepairState.Collapsing) RestoreFirstPerson();
            State = PlanterRepairState.Inactive;
        }

        private void RestoreFirstPerson()
        {
            if (glueMinigame != null) glueMinigame.Clear();
            if (view != null) view.Hide();
            if (repairCamera != null) repairCamera.ExitRepair();
            if (switchMode != null) switchMode(false);
            else if (player != null) player.SetRepairMode(false);
            activeSurface = null;
        }

        public void SetHasGlue(bool value)
        {
            hasGlue = value;
            if (view != null && IsActive) view.UpdateGlue(hasGlue);
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            queuedGlueTest = null;
            preparingGlueTest = false;
            AbortRepair();
            if (subscribedPlanter != null) subscribedPlanter.Resetting -= OnPlanterResetting;
            subscribedPlanter = null;
        }
    }
}
