using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MomsComing.PlanterPrototype
{
    /// <summary>One centre-screen ray and E handle all ceramic pickup and furniture placement.</summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(50)]
    public sealed class PlanterInteractionController : MonoBehaviour
    {
        public BreakablePlanter planter;
        public Camera viewCamera;
        public Transform playerRoot;
        public PlanterShardInteractable[] shards = new PlanterShardInteractable[0];
        public PlanterPlacementSurface[] surfaces = new PlanterPlacementSurface[0];
        public PlanterGluePickup[] gluePickups = new PlanterGluePickup[0];
        [Min(0.1f)] public float interactionDistance = 2.5f;
        public LayerMask interactionMask = ~0;
        public Vector3 holdPosition = new Vector3(0.17f, -0.16f, 0.55f);
        public Vector3 holdEulerAngles = new Vector3(12f, -20f, 8f);
        [Min(0.05f)] public float heldDisplaySize = 0.23f;

        public PlanterShardInteractable HeldShard { get; private set; }
        public PlanterShardInteractable FocusedShard { get; private set; }
        public PlanterPlacementSurface FocusedSurface { get; private set; }
        public string FocusPrompt { get; private set; } = string.Empty;
        public bool IntroActive { get; internal set; }

        public PlanterPlacementSurface FocusedRepairSurface { get; private set; }
        public PlanterGluePickup FocusedGlue { get; private set; }
        private Texture2D dotTexture;
        private GUIStyle promptStyle;
        private Font promptFont;

        private void Update()
        {
            if (IntroActive || Cursor.lockState != CursorLockMode.Locked)
            {
                ClearFocus();
                return;
            }
            RefreshFocus();
#if ENABLE_INPUT_SYSTEM
            if(Keyboard.current != null && (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame) && TryStartRepair()) return;
#else
            if((Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter)) && TryStartRepair()) return;
#endif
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
                if (HeldShard != null && target.IsChildOf(HeldShard.transform)) continue;
                if (playerRoot != null && target.IsChildOf(playerRoot)) continue;

                PlanterGluePickup glue = hitCollider.GetComponentInParent<PlanterGluePickup>();
                if (glue != null && glue.IsAvailable && glue.repair != null && !glue.repair.HasGlue)
                {
                    FocusedGlue = glue;
                    FocusPrompt = glue.prompt;
                    return true;
                }
                if (planter == null || !planter.IsBroken)
                {
                    if (!hitCollider.isTrigger) return false;
                    continue;
                }

                PlanterShardInteractable shard = hitCollider.GetComponentInParent<PlanterShardInteractable>();
                if (shard != null)
                {
                    if (shard.planter != planter) return false;
                    SetRepairFocus(shard.PlacedSurface);
                    if (HeldShard == null && shard.CanPickUp)
                    {
                        FocusedShard = shard;
                        FocusPrompt = "[E] Pick up";
                        return true;
                    }
                    if (HeldShard != null && shard.PlacedSurface != null)
                        return FocusSurface(shard.PlacedSurface);
                    return false;
                }

                PlanterPlacementTarget placementTarget = hitCollider.GetComponentInParent<PlanterPlacementTarget>();
                if (placementTarget != null && placementTarget.surface != null)
                {
                    if (!IsDesignated(placementTarget.surface)) return false;
                    SetRepairFocus(placementTarget.surface);
                    if (HeldShard != null)
                        return placementTarget.allowPlacement && FocusSurface(placementTarget.surface);
                    if (placementTarget.allowRetrieval)
                    {
                        FocusedShard = placementTarget.surface.TryGetRetrievable(hit.point);
                        if (FocusedShard != null)
                        {
                            FocusPrompt = "[E] Pick up";
                            return true;
                        }
                        if (FocusedRepairSurface != null) return false;
                        if (hitCollider.isTrigger) continue;
                    }
                    return false;
                }

                // Other triggers are not visual blockers; solid geometry always is.
                if (!hitCollider.isTrigger) return false;
            }
            return false;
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

        public bool TryInteract()
        {
            return RefreshFocus() && InteractWithFocus();
        }

        public bool TryInteract(Ray ray)
        {
            return ResolveFocus(ray) && InteractWithFocus();
        }

        public bool TryPickup(PlanterShardInteractable shard)
        {
            return RefreshFocus() && FocusedShard == shard && InteractWithFocus();
        }

        public bool TryPlace(PlanterPlacementSurface surface)
        {
            return RefreshFocus() && FocusedSurface == surface && InteractWithFocus();
        }

        private bool InteractWithFocus()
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
            if (FocusedSurface == null || !IsDesignated(FocusedSurface)) return false;
            if (!FocusedSurface.Store(HeldShard)) return false;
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

        private void ClearFocus()
        {
            FocusedGlue = null;
            FocusedRepairSurface = null;
            FocusedShard = null;
            FocusedSurface = null;
            FocusPrompt = string.Empty;
        }

        private void OnGUI()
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
                GUI.color = Color.white;
                GUI.Label(area, FocusPrompt, promptStyle);
            }
            if(FocusedRepairSurface != null) GUI.Label(new Rect(Screen.width*.5f-150,Screen.height*.5f+48,300,30),"[Enter] 수리할까?",promptStyle);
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

        private void OnDestroy()
        {
            if (dotTexture != null) Destroy(dotTexture);
            if (promptFont != null) Destroy(promptFont);
        }
    }
}
