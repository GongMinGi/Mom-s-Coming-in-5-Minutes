using System;
using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MomsComing.PlanterPrototype
{
    public enum PlanterGlueOutcome { Failed, Glued, Clean }

    /// <summary>The timed glue phase after all collected ceramic pieces are fitted.</summary>
    [DisallowMultipleComponent]
    public sealed class PlanterGlueMinigame : MonoBehaviour
    {
        [Header("Scene references")]
        [SerializeField] private PlanterRepairAssembly assembly;
        [SerializeField] private PlanterRepairInput assemblyInput;
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Transform tableCenter;
        [SerializeField] private PlanterGluePickup glueBottle;
        [SerializeField] private PlanterGluePaint paint;
        [SerializeField] private PlanterGlueView glueView;

        [Header("Timing (seconds)")]
        [SerializeField, Min(.1f)] private float timeLimit = 30f;
        [SerializeField, Min(0f)] private float moveDuration = .65f;
        [SerializeField, Min(0f)] private float instructionDuration = 1.2f;

        [Header("Glue thickness (world units)")]
        [SerializeField, Min(.001f), Tooltip("Radius of a fresh white glue dot. Diameter is twice this value.")]
        private float brushRadius = .026f;
        [SerializeField, Range(.05f, 1f), Tooltip("Remaining radius after holding. 0.3 means the circle becomes 70% smaller.")]
        private float heldRadiusFraction = .3f;
        [SerializeField, Min(.01f), Tooltip("Release and press again to restore the full glue radius.")]
        private float shrinkDuration = .85f;

        [Serializable]
        public sealed class ResultModel
        {
            public string label;
            [Range(0f, 100f)] public float minimumPercent;
            [Tooltip("Optional cosmetic-only prefab aligned to the original pot origin. Empty uses the existing pot.")]
            public GameObject modelPrefab;
        }

        [Header("Completion models (empty = existing pot)")]
        [SerializeField] private ResultModel[] resultModels =
        {
            new ResultModel { label = "Low coverage", minimumPercent = 0f },
            new ResultModel { label = "Half covered", minimumPercent = 50f },
            new ResultModel { label = "Mostly covered", minimumPercent = 80f },
            new ResultModel { label = "Perfect", minimumPercent = 100f }
        };

        public bool IsReady => assembly && viewCamera && tableCenter && paint && glueView;
        public bool IsRunning { get; private set; }
        public bool StoppedEarly { get; private set; }
        public bool UsedGlue => !StoppedEarly || paint.HasPaint;
        public void FinishEarly() => StoppedEarly = true;
        public float FinalCoverage01 { get; private set; }
        public bool RanOutOfGlue { get; private set; }
        public float RemainingSeconds { get; private set; }
        public PlanterGlueOutcome Outcome => ClassifyCoverage(FinalCoverage01);
        private bool holding;
        private float heldTime;

        public static PlanterGlueOutcome ClassifyCoverage(float coverage01)
        {
            if (coverage01 <= .3f) return PlanterGlueOutcome.Failed;
            return coverage01 <= .7f ? PlanterGlueOutcome.Glued : PlanterGlueOutcome.Clean;
        }

        public void SetResultMessage(string message) => glueView.SetMessage(message);
        public PlanterGluePaint.RetainedMarks TakePaintMarks() => paint.TakeMarks();

        public IEnumerator Run(PlanterRepairView repairView)
        {
            StoppedEarly = false;
            FinalCoverage01 = 0f;
            RanOutOfGlue = false;
            RemainingSeconds = Mathf.Max(.1f, timeLimit);
            holding = false;
            heldTime = 0f;
            repairView.Hide();
            glueView.Show(glueBottle, repairView);
            glueView.SetMessage(PlanterGlueView.OpeningLine);
            glueView.UpdateProgress(0f, 1f, RemainingSeconds);
            assembly.ResetRotation();
            Vector3 start = assembly.AssemblyRoot.position;
            float duration = Mathf.Max(moveDuration, instructionDuration);
            float elapsed = 0f;
            while (!StoppedEarly && elapsed < duration)
            {
                float t = moveDuration <= 0f ? 1f : Mathf.Clamp01(elapsed / moveDuration);
                assembly.SetRestingPosition(Vector3.Lerp(start, tableCenter.position, Mathf.SmoothStep(0f, 1f, t)));
                if (ReadPointer(out Vector2 pointer, out _, out _, out _))
                    glueView.UpdatePointer(pointer, false, brushRadius);
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }
            assembly.SetRestingPosition(tableCenter.position);
            paint.Begin(assembly, viewCamera);
            glueView.SetMessage(string.Empty);
            float thinHintUntil = 0f;
            // The release that snapped the final shard must never count as a fresh squeeze.
            bool requireRelease = ReadPointer(out _, out _, out bool alreadyPressed, out _) && alreadyPressed;
            IsRunning = true;
            while (!StoppedEarly && RemainingSeconds > 0f && paint.Coverage01 < 1f)
            {
                if (Application.isFocused && ReadPointer(out Vector2 pointer, out Vector2 delta, out bool pressed, out bool rotating))
                {
                    if (!pressed) requireRelease = false;
                    bool squeezing = pressed && !requireRelease && !rotating;
                    if (rotating)
                    {
                        paint.BreakStroke();
                        assembly.RotateAssembly(delta * (assemblyInput ? assemblyInput.RotationSensitivity : .3f), viewCamera);
                    }
                    if (squeezing)
                    {
                        if (!holding) heldTime = 0f;
                        float radius = brushRadius * Mathf.Lerp(1f, heldRadiusFraction, Mathf.Clamp01(heldTime / Mathf.Max(.01f, shrinkDuration)));
                        paint.Paint(pointer, radius);
                        glueView.UpdatePointer(pointer, true, radius);
                        heldTime += Time.unscaledDeltaTime;
                    }
                    else
                    {
                        paint.BreakStroke();
                        glueView.UpdatePointer(pointer, false, brushRadius);
                    }
                    // RMB is not a fresh squeeze: the left button must actually be released.
                    holding = pressed && !requireRelease;
                }
                else
                {
                    holding = false;
                    paint.BreakStroke();
                }
                // 한 번에 길게 눌러 얇게만 칠하고 있을 때 스스로 알아차리게 한다.
                if (thinHintUntil == 0f && heldTime >= shrinkDuration && RemainingSeconds < timeLimit * .7f)
                {
                    thinHintUntil = RemainingSeconds - 2.5f;
                    glueView.SetMessage("꾹 누르고 있으니까 점점 가늘어지네…");
                }
                else if (thinHintUntil > 0f && RemainingSeconds <= thinHintUntil)
                {
                    thinHintUntil = -1f;
                    glueView.SetMessage(string.Empty);
                }
                int previousSecond = Mathf.CeilToInt(RemainingSeconds);
                RemainingSeconds = Mathf.Max(0f, RemainingSeconds - Time.unscaledDeltaTime);
                int left = Mathf.CeilToInt(RemainingSeconds);
                if (left != previousSecond && left <= 3 && paint.Coverage01 < 1f)
                    SoundManager.Play(left == 0 ? Cue.LongBeep : Cue.ShortBeep);
                glueView.UpdateProgress(paint.Coverage01, RemainingSeconds / Mathf.Max(.1f, timeLimit), RemainingSeconds);
                if (RemainingSeconds > 0f && paint.Coverage01 < 1f) yield return null;
            }
            IsRunning = false;
            FinalCoverage01 = paint.Coverage01;
            RanOutOfGlue = !StoppedEarly && FinalCoverage01 < 1f;
            if (RanOutOfGlue) RemainingSeconds = 0f;
            glueView.UpdateProgress(FinalCoverage01, RemainingSeconds / Mathf.Max(.1f, timeLimit), RemainingSeconds);
            glueView.SetCursorVisible(false);
            glueView.SetMessage(RanOutOfGlue ? "벌써 다 썼어…" : StoppedEarly ? "여기까지만 하자…" : "다 발랐다!");
            paint.BreakStroke();
        }

        public GameObject GetResultModel()
        {
            GameObject chosen = null;
            float bestThreshold = float.NegativeInfinity;
            if (resultModels == null) return null;
            foreach (var tier in resultModels)
            {
                if (tier == null || tier.minimumPercent > FinalCoverage01 * 100f + .001f || tier.minimumPercent < bestThreshold) continue;
                bestThreshold = tier.minimumPercent;
                chosen = tier.modelPrefab;
            }
            return chosen;
        }

        public void Clear()
        {
            IsRunning = holding = false;
            if (paint) paint.Clear();
            if (glueView) glueView.Hide();
        }

        private static bool ReadPointer(out Vector2 pointer, out Vector2 delta, out bool pressed, out bool rotating)
        {
#if ENABLE_INPUT_SYSTEM
            var mouse = Mouse.current;
            pointer = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
            delta = mouse != null ? mouse.delta.ReadValue() : Vector2.zero;
            pressed = mouse != null && mouse.leftButton.isPressed;
            rotating = mouse != null && mouse.rightButton.isPressed;
            return mouse != null;
#else
            pointer = Input.mousePosition;
            delta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
            pressed = Input.GetMouseButton(0);
            rotating = Input.GetMouseButton(1);
            return true;
#endif
        }

        private void OnDisable() => Clear();
    }
}
