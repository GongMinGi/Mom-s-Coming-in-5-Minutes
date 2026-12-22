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
        protected virtual string SecondaryPrompt => null;
        protected virtual Color PromptColor => Color.white;
        protected abstract Transform HeldTransform { get; }
        protected virtual Transform OtherHand => null;
        readonly HeldItemView heldView = new();
        protected enum FocusResult { Ignore, Blocked, Selected }
        protected abstract FocusResult FocusHit(RaycastHit hit);
        protected abstract bool InteractWithFocus();
        protected virtual void ClearFocus() => FocusPrompt = string.Empty;
        protected virtual bool HandleExtraInput() => false;
        protected virtual bool FocusFallback(Ray ray) => false;

        private Texture2D dotTexture;
        private GUIStyle promptStyle;
        private Font promptFont;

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
            if (IntroActive || Cursor.lockState != CursorLockMode.Locked || viewCamera == null) return;
            if (dotTexture == null) CreateDot();
            if (promptStyle == null)
            {
                promptFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Arial" }, 18);
                promptStyle = new GUIStyle(GUI.skin.label) { font = promptFont, fontSize = 18, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            }
            Color previous = GUI.color;
            GUI.color = string.IsNullOrEmpty(FocusPrompt) ? Color.white : new Color(0.67f, 1f, 0.77f);
            GUI.DrawTexture(new Rect(Screen.width * 0.5f - 3f, Screen.height * 0.5f - 3f, 6f, 6f), dotTexture);
            if (!string.IsNullOrEmpty(FocusPrompt))
            {
                Rect area = new Rect(Screen.width * 0.5f - 150f, Screen.height * 0.5f + 18f, 300f, 30f);
                GUI.color = new Color(0f, 0f, 0f, 0.85f);
                GUI.Label(new Rect(area.x + 1f, area.y + 1f, area.width, area.height), FocusPrompt, promptStyle);
                GUI.color = PromptColor;
                GUI.Label(area, FocusPrompt, promptStyle);
            }
            string secondary = SecondaryPrompt;
            if (!string.IsNullOrEmpty(secondary))
            {
                var area = new Rect(Screen.width * .5f - 220, Screen.height * .5f + 48, 440, 30);
                GUI.color = new Color(0f, 0f, 0f, .85f);
                GUI.Label(new Rect(area.x + 1, area.y + 1, area.width, area.height), secondary, promptStyle);
                GUI.color = Color.white;
                GUI.Label(area, secondary, promptStyle);
            }
            GUI.color = previous;
        }

        private void CreateDot()
        {
            dotTexture = new Texture2D(16, 16, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), new Vector2(7.5f, 7.5f));
                dotTexture.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(7.5f - distance)));
            }
            dotTexture.Apply();
        }

        protected virtual void OnDestroy()
        {
            if (dotTexture != null) Destroy(dotTexture);
            if (promptFont != null) Destroy(promptFont);
        }
    }
}
