using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Glue progress, a bottle-shaped timer, and a cursor pivoted exactly on its outlet.</summary>
    [DisallowMultipleComponent]
    public sealed class PlanterGlueView : MonoBehaviour
    {
        [Header("Bottle cursor")]
        [SerializeField, Min(32f)] private float cursorHeight = 180f;
        [Tooltip("Counterclockwise rotation from an upright bottle. 120 degrees points to 8 o'clock.")]
        [SerializeField] private float restingAngle = 120f;
        [Tooltip("Counterclockwise rotation from an upright bottle. 150 degrees points to 7 o'clock.")]
        [SerializeField] private float squeezingAngle = 150f;
        [Header("HUD")]
        [SerializeField, Min(100f)] private float timerBottleHeight = 260f;
        [SerializeField, Min(24f)] private float progressFontSize = 88f;

        private const string RequiredGlyphs = "0123456789% .!·:|/ESCs이제 본드를 칠하자 금이 간 부분에 본드 칠하기 마우스 왼쪽 누르기 오른쪽 드래그 화분 회전 주기적으로 다시 클릭하면 굵어집니다 남은 시간 초 다 떨어졌다 수리 완료 취소 접합에 실패했다";
        private RectTransform canvasRect, pointerRoot;
        private GameObject hud;
        private Image cursorImage;
        private Slider timeSlider;
        private TMP_Text progressText, timerText, messageText;
        private Sprite bottleSprite;
        private Texture2D bottleTexture;
        private TMP_FontAsset runtimeFont;
        private bool cursorCaptured, wasCursorVisible;
        private CursorLockMode previousLock;

        public void Show(PlanterGluePickup source, PlanterRepairView repairView)
        {
            if (!hud) Build(source, repairView);
            hud.SetActive(true);
            UpdateProgress(0f, 1f, 0f);
            SetMessage("이제 본드를 칠하자");
            SetCursorVisible(true);
        }

        public void UpdateProgress(float coverage01, float remaining01, float remainingSeconds)
        {
            if (!hud) return;
            // Keep 100% exclusive to an actually completed repair.
            int percent = coverage01 >= 1f ? 100 : Mathf.FloorToInt(Mathf.Clamp01(coverage01) * 100f);
            progressText.text = percent + "%";
            timeSlider.SetValueWithoutNotify(1f - Mathf.Clamp01(remaining01));
            timerText.text = Mathf.CeilToInt(Mathf.Max(0f, remainingSeconds)) + "초";
        }

        public void UpdatePointer(Vector2 screenPointer, bool squeezing, float brushRadius)
        {
            if (!hud || !hud.activeSelf || !pointerRoot) return;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, screenPointer, null, out Vector2 position))
                pointerRoot.anchoredPosition = position;
            // Rotation is around the outlet, so neither pressing nor changing angle moves the contact point.
            pointerRoot.localRotation = Quaternion.Euler(0f, 0f, squeezing ? squeezingAngle : restingAngle);
            cursorImage.color = squeezing ? new Color(1f, 1f, 1f, 1f) : new Color(1f, 1f, 1f, .96f);
        }

        public void SetMessage(string message)
        {
            if (messageText) messageText.text = message ?? string.Empty;
        }

        /// <summary>Leaves progress and the empty bottle visible while the result is displayed.</summary>
        public void SetCursorVisible(bool visible)
        {
            if (pointerRoot) pointerRoot.gameObject.SetActive(visible);
            if (visible)
            {
                if (!cursorCaptured)
                {
                    previousLock = Cursor.lockState;
                    wasCursorVisible = Cursor.visible;
                    cursorCaptured = true;
                }
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = false;
            }
            else RestoreCursor();
        }

        public void Hide()
        {
            if (hud) hud.SetActive(false);
            RestoreCursor();
        }

        private void RestoreCursor()
        {
            if (!cursorCaptured) return;
            Cursor.lockState = previousLock;
            Cursor.visible = wasCursorVisible;
            cursorCaptured = false;
        }

        private void Build(PlanterGluePickup source, PlanterRepairView repairView)
        {
            TMP_FontAsset font = FindFont(repairView);
            bottleSprite = CreateBottleSprite(source);
            hud = new GameObject("PlanterGlueHUD (runtime)", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            hud.transform.SetParent(transform, false);
            var canvas = hud.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            var scaler = hud.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;
            var group = hud.GetComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            group.interactable = false;
            canvasRect = (RectTransform)hud.transform;

            progressText = Text("Coverage", canvasRect, font, progressFontSize, TextAlignmentOptions.TopLeft);
            Place(progressText.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -35f), new Vector2(360f, 125f));
            progressText.fontStyle = FontStyles.Bold;
            progressText.outlineWidth = .16f;
            progressText.outlineColor = new Color32(28, 24, 20, 255);
            var caption = Text("Coverage label", canvasRect, font, 26f, TextAlignmentOptions.TopLeft);
            Place(caption.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(54f, -151f), new Vector2(480f, 44f));
            caption.text = "금이 간 부분에 본드 칠하기";

            messageText = Text("Message", canvasRect, font, 42f, TextAlignmentOptions.Center);
            Place(messageText.rectTransform, new Vector2(.5f, 1f), new Vector2(.5f, 1f), new Vector2(0f, -42f), new Vector2(860f, 94f));
            messageText.color = new Color(1f, .9f, .68f);
            messageText.outlineWidth = .12f;
            var controls = Text("Controls", canvasRect, font, 25f, TextAlignmentOptions.BottomLeft);
            Place(controls.rectTransform, Vector2.zero, Vector2.zero, new Vector2(48f, 35f), new Vector2(1420f, 90f));
            controls.text = "마우스 왼쪽 누르기: 본드 칠하기   |   오른쪽 드래그: 화분 회전   |   ESC: 취소\n주기적으로 다시 클릭하면 본드가 굵어집니다";
            controls.outlineWidth = .1f;

            BuildTimer(font);
            pointerRoot = Rect("Bottle cursor", canvasRect);
            pointerRoot.anchorMin = pointerRoot.anchorMax = new Vector2(.5f, .5f);
            // Image uses RectTransform's pivot; copy the measured outlet pivot from the sprite.
            pointerRoot.pivot = new Vector2(bottleSprite.pivot.x / bottleSprite.rect.width, bottleSprite.pivot.y / bottleSprite.rect.height);
            pointerRoot.sizeDelta = new Vector2(cursorHeight * bottleSprite.rect.width / bottleSprite.rect.height, cursorHeight);
            cursorImage = pointerRoot.gameObject.AddComponent<Image>();
            cursorImage.sprite = bottleSprite;
            cursorImage.raycastTarget = false;
        }

        private void BuildTimer(TMP_FontAsset font)
        {
            float width = timerBottleHeight * bottleSprite.rect.width / bottleSprite.rect.height;
            RectTransform timer = Rect("Glue timer (Top to Bottom Slider)", canvasRect);
            Place(timer, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-44f, 88f), new Vector2(width, timerBottleHeight));
            var bottle = FillImage("Remaining bottle", timer, bottleSprite, Color.white);
            bottle.transform.SetAsFirstSibling();
            RectTransform fillArea = Rect("Fill area", timer);
            Stretch(fillArea);
            RectTransform clip = Rect("Black depletion mask", fillArea);
            Stretch(clip);
            clip.gameObject.AddComponent<RectMask2D>();
            // Slider changes the clipping rectangle's anchors. The black image stays full size,
            // anchored to the top, so the silhouette is never squeezed or stretched by time.
            Image black = FillImage("Used glue", clip, bottleSprite, Color.black);
            RectTransform blackRect = black.rectTransform;
            blackRect.anchorMin = new Vector2(0f, 1f);
            blackRect.anchorMax = new Vector2(1f, 1f);
            blackRect.pivot = new Vector2(.5f, 1f);
            blackRect.sizeDelta = new Vector2(0f, timerBottleHeight);
            blackRect.anchoredPosition = Vector2.zero;
            timeSlider = timer.gameObject.AddComponent<Slider>();
            timeSlider.transition = Selectable.Transition.None;
            timeSlider.navigation = new Navigation { mode = Navigation.Mode.None };
            timeSlider.interactable = false;
            timeSlider.minValue = 0f;
            timeSlider.maxValue = 1f;
            timeSlider.direction = Slider.Direction.TopToBottom;
            timeSlider.fillRect = clip;
            timeSlider.SetValueWithoutNotify(0f);
            timerText = Text("Remaining seconds", canvasRect, font, 32f, TextAlignmentOptions.Center);
            Place(timerText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28f, 35f), new Vector2(width + 32f, 48f));
        }

        private TMP_FontAsset FindFont(PlanterRepairView repairView)
        {
            TMP_FontAsset existing = null;
            if (repairView)
                foreach (TMP_Text text in repairView.GetComponentsInChildren<TMP_Text>(true))
                    if (text.font) { existing = text.font; break; }
            if (existing && existing.HasCharacters(RequiredGlyphs)) return existing;
            foreach (string family in new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" })
            {
                runtimeFont = TMP_FontAsset.CreateFontAsset(family, "Regular", 48);
                if (!runtimeFont) continue;
                runtimeFont.TryAddCharacters(RequiredGlyphs);
                return runtimeFont;
            }
            return existing ? existing : TMP_Settings.defaultFontAsset;
        }

        private static TMP_Text Text(string name, Transform parent, TMP_FontAsset font, float size, TextAlignmentOptions alignment)
        {
            RectTransform rect = Rect(name, parent);
            var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
            if (font) text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private static RectTransform Rect(string name, Transform parent)
        {
            var obj = new GameObject(name, typeof(RectTransform));
            obj.transform.SetParent(parent, false);
            return (RectTransform)obj.transform;
        }

        private static void Place(RectTransform rect, Vector2 anchor, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
        }

        private static Image FillImage(string name, Transform parent, Sprite sprite, Color color)
        {
            RectTransform rect = Rect(name, parent);
            Stretch(rect);
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private readonly struct BottleTriangle
        {
            public readonly Vector3 a, b, c;
            public readonly Color color;
            public BottleTriangle(Vector3 a, Vector3 b, Vector3 c, Color color)
            { this.a = a; this.b = b; this.c = c; this.color = color; }
        }

        /// <summary>Uses the pickup's actual meshes and material colors; one image is shared by both UI bottles.</summary>
        private Sprite CreateBottleSprite(PlanterGluePickup source)
        {
            const int width = 256, height = 512;
            var triangles = new List<BottleTriangle>();
            Bounds bounds = default;
            bool first = true;
            if (source)
            {
                Renderer[] renderers = source.bottleRenderers;
                if (renderers == null || renderers.Length == 0) renderers = source.GetComponentsInChildren<Renderer>(true);
                foreach (Renderer renderer in renderers)
                {
                    if (!renderer) continue;
                    var filter = renderer.GetComponent<MeshFilter>();
                    Mesh mesh = filter ? filter.sharedMesh : null;
                    if (!mesh || !mesh.isReadable) continue;
                    Matrix4x4 matrix = source.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
                    Vector3[] vertices = mesh.vertices;
                    for (int i = 0; i < vertices.Length; i++)
                    {
                        vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                        if (first) { bounds = new Bounds(vertices[i], Vector3.zero); first = false; }
                        else bounds.Encapsulate(vertices[i]);
                    }
                    Material[] materials = renderer.sharedMaterials;
                    for (int sub = 0; sub < mesh.subMeshCount; sub++)
                    {
                        Material material = materials.Length > 0 ? materials[Mathf.Min(sub, materials.Length - 1)] : null;
                        Color color = material && material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") :
                            material && material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
                        int[] indices = mesh.GetTriangles(sub);
                        for (int i = 0; i + 2 < indices.Length; i += 3)
                        {
                            Vector3 a = vertices[indices[i]], b = vertices[indices[i + 1]], c = vertices[indices[i + 2]];
                            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                            float shade = .74f + .26f * Mathf.Max(0f, Vector3.Dot(normal, new Vector3(-.4f, .6f, -1f).normalized));
                            triangles.Add(new BottleTriangle(a, b, c, new Color(color.r * shade, color.g * shade, color.b * shade, color.a)));
                        }
                    }
                }
            }
            // A missing pickup reference still gives the prototype a recognizable bottle and timer.
            if (first)
            {
                bounds = new Bounds(new Vector3(0f, .13f, 0f), new Vector3(.11f, .26f, .06f));
                AddRectangle(triangles, -.055f, 0f, .055f, .20f, new Color(.91f, .94f, .91f));
                AddRectangle(triangles, -.03f, .20f, .03f, .26f, new Color(.08f, .34f, .63f));
                AddRectangle(triangles, -.045f, .075f, .045f, .145f, new Color(.93f, .65f, .16f), -.01f);
            }
            var pixels = new Color32[width * height];
            var depth = new float[pixels.Length];
            for (int i = 0; i < depth.Length; i++) depth[i] = float.PositiveInfinity;
            float scale = Mathf.Min((width - 16f) / Mathf.Max(.001f, bounds.size.x), (height - 16f) / Mathf.Max(.001f, bounds.size.y));
            Vector2 offset = new Vector2(width * .5f - bounds.center.x * scale, (height - bounds.size.y * scale) * .5f - bounds.min.y * scale);
            foreach (BottleTriangle triangle in triangles)
                Rasterize(triangle, pixels, depth, width, height, scale, offset);
            bottleTexture = new Texture2D(width, height, TextureFormat.RGBA32, false) { name = "Existing glue bottle UI (runtime)", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            bottleTexture.SetPixels32(pixels);
            bottleTexture.Apply(false, true);
            Vector2 outletPivot = new Vector2((bounds.center.x * scale + offset.x) / width, (bounds.max.y * scale + offset.y) / height);
            return Sprite.Create(bottleTexture, new Rect(0f, 0f, width, height), outletPivot, 100f, 0, SpriteMeshType.FullRect);
        }

        private static void AddRectangle(List<BottleTriangle> triangles, float left, float bottom, float right, float top, Color color, float z = 0f)
        {
            Vector3 a = new Vector3(left, bottom, z), b = new Vector3(right, bottom, z), c = new Vector3(right, top, z), d = new Vector3(left, top, z);
            triangles.Add(new BottleTriangle(a, b, c, color));
            triangles.Add(new BottleTriangle(a, c, d, color));
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static void Rasterize(BottleTriangle triangle, Color32[] pixels, float[] depth, int width, int height, float scale, Vector2 offset)
        {
            Vector2 a = (Vector2)triangle.a * scale + offset, b = (Vector2)triangle.b * scale + offset, c = (Vector2)triangle.c * scale + offset;
            float area = Cross(b - a, c - a);
            if (Mathf.Abs(area) < .0001f) return;
            int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))), 0, width - 1);
            int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))), 0, width - 1);
            int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))), 0, height - 1);
            int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))), 0, height - 1);
            Color32 color = triangle.color;
            for (int y = minY; y <= maxY; y++)
            for (int x = minX; x <= maxX; x++)
            {
                Vector2 p = new Vector2(x + .5f, y + .5f);
                float wa = Cross(b - p, c - p) / area, wb = Cross(c - p, a - p) / area, wc = 1f - wa - wb;
                if (wa < -.0001f || wb < -.0001f || wc < -.0001f) continue;
                float z = triangle.a.z * wa + triangle.b.z * wb + triangle.c.z * wc;
                int index = y * width + x;
                if (z > depth[index]) continue;
                depth[index] = z;
                pixels[index] = color;
            }
        }

        private void OnDisable() => Hide();

        private void OnDestroy()
        {
            RestoreCursor();
            if (hud) Destroy(hud);
            if (bottleSprite) Destroy(bottleSprite);
            if (bottleTexture) Destroy(bottleTexture);
            if (!runtimeFont) return;
            if (runtimeFont.material) Destroy(runtimeFont.material);
            foreach (Texture2D atlas in runtimeFont.atlasTextures) if (atlas) Destroy(atlas);
            Destroy(runtimeFont);
        }
    }
}
