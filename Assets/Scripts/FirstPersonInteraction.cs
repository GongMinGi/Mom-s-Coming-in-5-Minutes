using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MomsComing
{
    /// <summary>Shared crosshair, visibility query, input and held-item pose for first-person scenes.</summary>
    [DisallowMultipleComponent]
    public abstract class FirstPersonInteraction : MonoBehaviour
    {
        public Camera viewCamera;
        public Transform playerRoot;
        [Min(0.1f)] public float interactionDistance = 2.5f;
        public LayerMask interactionMask = ~0;
        [Tooltip("조준한 위치에 물건을 내려놓을 수 있는 바닥")]
        [SerializeField] Collider placementFloor;
        public Vector3 holdPosition = new Vector3(0.17f, -0.16f, 0.55f);
        public Vector3 holdEulerAngles = new Vector3(12f, -20f, 8f);
        [Min(0.05f)] public float heldDisplaySize = 0.23f;

        public string FocusPrompt { get; protected set; } = string.Empty;
        public bool IntroActive { get; internal set; }
        /// <summary>화면에 보이는 안내. FocusPrompt는 조준한 상호작용의 이름이다.</summary>
        protected virtual string ShownPrompt => FocusPrompt;
        protected virtual string SecondaryPrompt => null;
        /// <summary>지금 눌러야 하는 순간을 빨간 안내로 강조한다.</summary>
        protected virtual bool PromptUrgent => false;
        protected abstract Transform HeldTransform { get; }
        protected virtual Transform OtherHand => null;
        readonly HeldItemView heldView = new();
        protected enum FocusResult { Ignore, Blocked, Selected }
        protected abstract FocusResult FocusHit(RaycastHit hit);
        protected abstract bool InteractWithFocus();
        protected virtual void ClearFocus() => FocusPrompt = string.Empty;
        protected virtual bool HandleExtraInput() => false;
        protected virtual bool FocusFallback(Ray ray) => false;
        protected virtual void OnFocusUpdated() { }
        protected virtual void DrawOverlay(float centerX, float height) { }

        protected void OnEnable()
        {
            RenderPipelineManager.beginContextRendering += BeginView;
            RenderPipelineManager.endContextRendering += EndView;
        }

        protected void OnDisable()
        {
            RenderPipelineManager.beginContextRendering -= BeginView;
            RenderPipelineManager.endContextRendering -= EndView;
            heldView.Dispose();
        }

        void BeginView(ScriptableRenderContext context, List<Camera> cameras)
        {
            if (viewCamera && cameras.Contains(viewCamera))
                heldView.Begin(viewCamera, HeldTransform, OtherHand);
        }

        void EndView(ScriptableRenderContext context, List<Camera> cameras) => heldView.End();

        protected void Update()
        {
            if (IntroActive || Cursor.lockState != CursorLockMode.Locked)
            {
                ClearFocus();
                return;
            }
            RefreshFocus();
            OnFocusUpdated();
            if (HandleExtraInput()) return;
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                InteractWithFocus();
#else
            if (Input.GetKeyDown(KeyCode.E)) InteractWithFocus();
#endif
        }

        public bool RefreshFocus()
        {
            if (viewCamera == null) { ClearFocus(); return false; }
            return ResolveFocus(viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)));
        }

        /// <summary>The same occluded/range-limited query used by gameplay, exposed for scene validation.</summary>
        public bool ResolveFocus(Ray ray)
        {
            ClearFocus();
            if (IntroActive) return false;
            RaycastHit[] hits = Physics.RaycastAll(ray, interactionDistance, interactionMask, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                Collider hitCollider = hit.collider;
                if (hitCollider == null) continue;
                Transform target = hitCollider.transform;
                if (HeldTransform != null && target.IsChildOf(HeldTransform)) continue;
                if (playerRoot != null && target.IsChildOf(playerRoot)) continue;

                var result = FocusHit(hit);
                if (result == FocusResult.Selected) return true;
                if (result == FocusResult.Blocked || !hitCollider.isTrigger) break;
            }
            return FocusFallback(ray);
        }

        public bool TryInteract()
        {
            return RefreshFocus() && InteractWithFocus();
        }

        public bool TryInteract(Ray ray)
        {
            return ResolveFocus(ray) && InteractWithFocus();
        }

        static readonly float[] DropDistances = { .9f, .65f, 1.15f };

        protected bool TryGetFloorPosition(Ray ray, Bounds bounds, out Vector3 position)
        {
            position = default;
            var held = HeldTransform;
            if (!held) return false;
            var forward = Vector3.ProjectOnPlane(ray.direction, Vector3.up).normalized;
            if (forward.sqrMagnitude < .001f)
                forward = Vector3.ProjectOnPlane(playerRoot ? playerRoot.forward : Vector3.forward, Vector3.up).normalized;
            float floorLimit = placementFloor ? placementFloor.bounds.max.y + .005f :
                playerRoot ? playerRoot.position.y + .35f : ray.origin.y - .5f;
            // Prefer the crosshair on the House floor. Looking straight ahead still drops nearby.
            RaycastHit aim = default;
            bool aimed = placementFloor && placementFloor.Raycast(ray, out aim, interactionDistance);
            for (int i = aimed ? -1 : 0; i < DropDistances.Length; i++)
            {
                var origin = i < 0 ? new Vector3(aim.point.x, ray.origin.y, aim.point.z)
                    : ray.origin + forward * DropDistances[i];
                var hits = Physics.RaycastAll(origin, Vector3.down, 3f, interactionMask, QueryTriggerInteraction.Ignore);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                foreach (var hit in hits)
                {
                    if (hit.transform.IsChildOf(held) || (playerRoot && hit.transform.IsChildOf(playerRoot))) continue;
                    // Furniture tops and steep surfaces do not count as the floor.
                    if (hit.normal.y < .95f || hit.point.y > floorLimit) break;
                    var candidate = hit.point - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z)
                        + Vector3.up * .015f;
                    var center = candidate + bounds.center;
                    bool blocked = false;
                    foreach (var obstacle in Physics.OverlapBox(center, bounds.extents + Vector3.one * .005f,
                        Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                        if (!obstacle.transform.IsChildOf(held)) { blocked = true; break; }
                    if (!blocked)
                        foreach (var obstacle in Physics.RaycastAll(ray.origin, center - ray.origin,
                            Vector3.Distance(ray.origin, center), interactionMask, QueryTriggerInteraction.Ignore))
                            if (!obstacle.transform.IsChildOf(held) &&
                                !(playerRoot && obstacle.transform.IsChildOf(playerRoot))) { blocked = true; break; }
                    if (!blocked) { position = candidate; return true; }
                    break;
                }
            }
            return false;
        }

        internal static void AttachToHand(Transform item, Transform cameraTransform, Vector3 position,
            Quaternion rotation, float displaySize, float largestDimension)
        {
            item.SetParent(cameraTransform, true);
            item.SetLocalPositionAndRotation(position, rotation);
            if (largestDimension > .001f)
                item.localScale *= Mathf.Min(1f, displaySize / largestDimension);
        }

        protected void OnGUI()
        {
            if (IntroActive || Cursor.lockState != CursorLockMode.Locked || viewCamera == null ||
                Event.current.type != EventType.Repaint) return;
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * GameUI.Scale);
            float x = Screen.width * .5f / GameUI.Scale, y = Screen.height * .5f / GameUI.Scale;
            string prompt = ShownPrompt;
            bool focused = !string.IsNullOrEmpty(prompt);
            float dot = focused ? 7f : 5f;
            GameUI.Box(new Rect(x - dot - 2f, y - dot - 2f, dot * 2 + 4f, dot * 2 + 4f), GameUI.Night, dot + 2f);
            GameUI.Box(new Rect(x - dot, y - dot, dot * 2, dot * 2), focused ? GameUI.Gold : GameUI.Cream, dot);
            float row = y + 36f;
            if (focused) row = GameUI.KeyHint(x, row, prompt, 32f, PromptUrgent).yMax + 12f;
            string secondary = SecondaryPrompt;
            if (!string.IsNullOrEmpty(secondary)) GameUI.KeyHint(x, row, secondary, 26f);
            DrawOverlay(x, y * 2f);
            GUI.matrix = previous;
        }

        protected virtual void OnDestroy() { }
    }
}
