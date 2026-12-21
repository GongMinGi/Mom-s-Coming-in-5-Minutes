using MomsComing.PlanterPrototype;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MomsComing.PlanterPainting
{
    /// <summary>
    /// 방 끝의 대체 화분을 들어 아이 책상에 놓거나 바닥에 떨어뜨리는 입력을 처리하는 클래스
    /// </summary>
    public sealed class ReplacementPlanterCarry : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private BreakablePlanter planter;
        [SerializeField] private Collider desktop;
        [SerializeField] private Transform deskSlot;
        [SerializeField] private LayerMask roomLayers;
        [SerializeField, Min(0.1f)] private float reach = 2.5f;
        [SerializeField, Min(0f)] private float dropHeightAboveSurface = 0.35f;

        [Header("손에 든 화분")]
        [SerializeField, InspectorName("카메라 기준 위치"), Tooltip("X는 오른쪽, Y는 위쪽, Z는 카메라 앞쪽 거리")]
        private Vector3 heldPosition = new Vector3(0.18f, -0.17f, 0.42f);
        [SerializeField, Min(0.01f), InspectorName("크기 배율"), Tooltip("1이면 원래 화분 크기로 표시함")]
        private float heldScale = 0.34f;

        private Transform originalParent;
        private Vector3 originalScale;
        private Bounds shellBounds;
        private Rigidbody[] planterBodies;
        private RigidbodyInterpolation[] previousInterpolation;
        private bool held;
        private bool onDesk;
        private PlanterColorSession painting;
        /// <summary>
        /// 플레이어가 현재 손에 든 물감 통을 반환하는 프로퍼티
        /// </summary>
        public PaintJar HeldPaint { get; private set; }
        private string prompt;
        private GUIStyle hintStyle;
        private Font hintFont;

        /// <summary>
        /// 화분을 내려놓을 때 복원할 부모와 크기를 기록하고 도색 기능을 연결하는 메서드
        /// </summary>
        private void Awake()
        {
            originalParent = planter.transform.parent;
            originalScale = planter.transform.localScale;
            planterBodies = planter.GetComponentsInChildren<Rigidbody>(true);
            previousInterpolation = new RigidbodyInterpolation[planterBodies.Length];
            // 씬 시작 시 화분이 똑바로 서 있을 때의 실물 충돌 범위를 보관함
            shellBounds = planter.intactCollider.bounds;
            shellBounds.center -= planter.transform.position;
            painting = GetComponent<PlanterColorSession>();
            painting.Initialize(planter, viewCamera);
            planter.intactCollider.gameObject.AddComponent<MomsComing.CatAI.CatCarryObstacle>();
        }

        /// <summary>
        /// 화면 중앙에서 가장 먼저 닿은 물체에 맞춰 운반 입력과 안내를 갱신하는 메서드
        /// </summary>
        private void Update()
        {
            prompt = string.Empty;
            // 작업 중에는 한 프레임의 입력을 색칠에만 전달함
            if (painting.Active == true)
            {
                painting.HandleInput();
                return;
            }
            Keyboard keys = Keyboard.current;
            if (keys == null || Application.isFocused == false || Cursor.lockState != CursorLockMode.Locked)
            {
                return;
            }

            if (planter.IsBroken == true && keys.rKey.wasPressedThisFrame == true)
            {
                onDesk = false;
                planter.ResetPrototype();
                return;
            }

            Ray ray = viewCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            Physics.Raycast(ray, out RaycastHit hit, reach, roomLayers, QueryTriggerInteraction.Ignore);
            // 하나의 조준 판정과 E 입력을 공유하여 같은 프레임에 두 물건을 집지 않게 함
            if (onDesk == true && planter.IsBroken == false && HeldPaint != null && hit.collider == planter.intactCollider)
            {
                prompt = "[Enter] " + HeldPaint.ColorName + "으로 칠할까?   [E] 물감 놓기";
                if (keys.enterKey.wasPressedThisFrame == true || keys.numpadEnterKey.wasPressedThisFrame == true)
                {
                    painting.Begin(HeldPaint);
                    return;
                }
                if (keys.eKey.wasPressedThisFrame == false)
                {
                    return;
                }
            }
            if (HandlePaint(ray, hit, keys.eKey.wasPressedThisFrame) == true)
            {
                return;
            }
            if (planter.IsBroken == true)
            {
                prompt = "화분이 깨졌다   [R] 다시 시도";
                return;
            }

            if (held == false)
            {
                if (hit.collider == planter.intactCollider)
                {
                    prompt = "[E] 대체 화분 들기";
                    if (keys.eKey.wasPressedThisFrame == true && planter.TryHoldIntact() == true)
                    {
                        AttachToHand();
                    }
                }
                return;
            }

            if (hit.collider == desktop && Vector3.Dot(hit.normal, deskSlot.up) > 0.9f)
            {
                prompt = "[E] 책상에 놓기";
                if (keys.eKey.wasPressedThisFrame == true)
                {
                    PutAt(deskSlot.position, deskSlot.rotation);
                    onDesk = true;
                }
                return;
            }
            prompt = "내려놓을 공간이 필요해요";

            if (TryGetDropPosition(ray, hit, shellBounds, out Vector3 dropPosition) == true)
            {
                prompt = "[E] 손에서 떨어뜨리기";
                if (keys.eKey.wasPressedThisFrame == true)
                {
                    PutAt(dropPosition, Quaternion.identity);
                    // 수평선 아래를 보며 놓은 화분은 이번 낙하에서 충격을 받아도 보호함
                    planter.Release(Vector3.Dot(ray.direction, Vector3.up) >= 0f);
                }
            }
        }

        /// <summary>
        /// 조준한 물감을 집거나 교체하고 든 물감은 조준한 위치에서 놓는 메서드
        /// </summary>
        private bool HandlePaint(Ray ray, RaycastHit hit, bool pressed)
        {
            PaintJar focused = hit.collider != null ? hit.collider.GetComponentInParent<PaintJar>() : null;
            if (focused == null && HeldPaint == null)
            {
                return false;
            }
            if (held == true)
            {
                prompt = "화분을 먼저 내려놓으세요";
                return true;
            }
            Vector3 dropPosition = Vector3.zero;
            if (HeldPaint != null && TryGetDropPosition(ray, hit, HeldPaint.DropBounds, out dropPosition) == false)
            {
                prompt = "물감을 내려놓을 공간이 필요해요";
                return true;
            }
            if (focused == null)
            {
                prompt = "[E] " + HeldPaint.ColorName + " 물감 놓기";
            }
            else
            {
                prompt = "[E] " + focused.ColorName + (HeldPaint == null ? " 물감 들기" : " 물감으로 교체");
            }
            if (pressed == true)
            {
                if (HeldPaint != null)
                {
                    HeldPaint.DropAt(dropPosition);
                }
                HeldPaint = focused;
                if (HeldPaint != null)
                {
                    HeldPaint.PickUp(viewCamera.transform);
                }
            }
            return true;
        }

        /// <summary>
        /// 화면 중앙의 표면이나 빈 공간을 기준으로 실제 크기의 화분을 놓을 위치를 구하는 메서드
        /// </summary>
        private bool TryGetDropPosition(Ray ray, RaycastHit hit, Bounds bounds, out Vector3 position)
        {
            const float clearance = 0.02f;
            position = Vector3.zero;
            Vector3 extents = bounds.extents;
            Vector3 center = ray.GetPoint(reach);
            if (hit.collider != null)
            {
                Vector3 normal = hit.normal;
                float shellClearance = Mathf.Abs(normal.x) * extents.x + Mathf.Abs(normal.y) * extents.y
                    + Mathf.Abs(normal.z) * extents.z + clearance;
                if (normal.y >= 0.7f)
                {
                    // 바닥을 조준하면 조준점 바로 위에서 중력 방향으로 떨어지게 함
                    center = hit.point + Vector3.up * (shellClearance / normal.y + dropHeightAboveSurface);
                }
                else
                {
                    // 벽이나 천장을 조준하면 표면에 파묻히지 않도록 같은 조준선에서 뒤로 물림
                    float incidence = -Vector3.Dot(ray.direction, normal);
                    if (incidence <= 0f || hit.distance * incidence <= shellClearance)
                    {
                        return false;
                    }
                    center = ray.GetPoint(hit.distance - shellClearance / incidence);
                }
            }

            // 손에서 목표까지 벽을 통과하거나 목표에서 플레이어와 겹치는 배치를 막음
            Vector3 travel = center - ray.origin;
            if (Physics.CheckBox(center, extents, Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore) == true
                || Physics.CheckBox(ray.origin, extents, Quaternion.identity, roomLayers, QueryTriggerInteraction.Ignore) == true
                || Physics.BoxCast(ray.origin, extents, travel.normalized, out _, Quaternion.identity, travel.magnitude,
                    roomLayers, QueryTriggerInteraction.Ignore) == true)
            {
                return false;
            }

            position = center - bounds.center;
            return true;
        }

        /// <summary>
        /// 본체와 흙, 도자기 조각이 같은 손 위치를 따라가도록 설정하는 메서드
        /// </summary>
        private void AttachToHand()
        {
            onDesk = false;
            // 흙과 도자기가 이전 위치에 남지 않도록 카메라 아래로 옮기기 전에 각 강체의 보간을 끔
            for (int index = 0; index < planterBodies.Length; index++)
            {
                Rigidbody part = planterBodies[index];
                previousInterpolation[index] = part.interpolation;
                part.interpolation = RigidbodyInterpolation.None;
            }

            planter.transform.SetParent(viewCamera.transform, false);
            planter.transform.localRotation = Quaternion.identity;
            ApplyHeldSettings();
            held = true;
        }

        /// <summary>
        /// 카메라 기준 위치와 크기 배율을 들고 있는 화분에 적용하는 메서드
        /// </summary>
        private void ApplyHeldSettings()
        {
            planter.transform.localPosition = heldPosition;
            planter.transform.localScale = originalScale * heldScale;
            Physics.SyncTransforms();
        }

#if UNITY_EDITOR
        /// <summary>
        /// 플레이 중 Inspector에서 바꾼 위치와 크기를 손에 든 화분에 반영하는 메서드
        /// </summary>
        private void LateUpdate()
        {
            // Inspector에 포커스가 있어도 게임 입력과 별개로 변경된 값을 미리 봄
            if (held == true && (planter.transform.localPosition != heldPosition
                || planter.transform.localScale != originalScale * heldScale))
            {
                ApplyHeldSettings();
            }
        }
#endif

        /// <summary>
        /// 화분의 실제 크기와 충돌을 복원하고 지정 위치에 내려놓는 메서드
        /// </summary>
        private void PutAt(Vector3 position, Quaternion rotation)
        {
            planter.transform.SetParent(originalParent, false);
            planter.transform.localScale = originalScale;
            planter.transform.SetPositionAndRotation(position, rotation);
            planter.intactCollider.enabled = true;
            // 보간을 다시 켰을 때 손 위치로 튀지 않도록 내려놓은 좌표를 먼저 물리에 반영함
            Physics.SyncTransforms();
            for (int index = 0; index < planterBodies.Length; index++)
            {
                planterBodies[index].interpolation = previousInterpolation[index];
            }
            held = false;
        }

        /// <summary>
        /// 화면 중앙에 조준점과 현재 가능한 상호작용을 표시하는 메서드
        /// </summary>
        private void OnGUI()
        {
            if (painting != null && painting.Active == true)
            {
                GUI.Box(new Rect(Screen.width * 0.5f - 210f, 16f, 420f, 34f),
                    HeldPaint.ColorName + "   좌클릭 드래그 · 칠하기   우클릭 · 회전   Enter · 끝내기", hintStyle ?? GUI.skin.box);
                return;
            }
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                return;
            }
            if (hintStyle == null)
            {
                hintFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Arial" }, 16);
                hintStyle = new GUIStyle(GUI.skin.box) { font = hintFont, fontSize = 16, alignment = TextAnchor.MiddleCenter };
            }
            Vector2 center = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            GUI.DrawTexture(new Rect(center.x - 2f, center.y - 2f, 4f, 4f), Texture2D.whiteTexture);
            if (string.IsNullOrEmpty(prompt) == false)
            {
                GUI.Box(new Rect(center.x - 150f, center.y + 18f, 300f, 32f), prompt, hintStyle);
            }
        }

        /// <summary>
        /// 씬을 닫을 때 안내용 글꼴을 정리하는 메서드
        /// </summary>
        private void OnDestroy()
        {
            if (hintFont != null)
            {
                Destroy(hintFont);
            }
        }
    }
}
