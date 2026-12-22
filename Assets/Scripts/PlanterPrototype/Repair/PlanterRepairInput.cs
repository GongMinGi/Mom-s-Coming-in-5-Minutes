using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MomsComing.PlanterPrototype
{
    /// <summary>수리 중 선택, 드래그, 회전, 취소 입력을 처리한다.</summary>
    public sealed class PlanterRepairInput : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private PlanterRepairController repair;
        [SerializeField] private PlanterRepairAssembly assembly;
        [SerializeField] private PlanterRepairVisual visual;
        [SerializeField] private LayerMask pieceLayer;
        [SerializeField] private float rotationSensitivity=.3f;
        [SerializeField, Min(1f)] private float dragThreshold = 5f;
        private PlanterRepairPiece selectedPiece;
        private Plane dragPlane;
        private Vector2 pressPointer, grabOffset;
        private bool pointerHeld, dragging;
        public float RotationSensitivity => rotationSensitivity;
        /// <summary>수리 상태에서만 입력을 처리한다.</summary>
        private void Update()
        {
            if (!repair || !assembly || !visual || !viewCamera) return;
            if (repair.State == PlanterRepairState.Gluing)
            {
                ResetInput();
#if ENABLE_INPUT_SYSTEM
                if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) repair.CancelRepair();
#else
                if (Input.GetKeyDown(KeyCode.Escape)) repair.CancelRepair();
#endif
                return;
            }
            if(repair.State!=PlanterRepairState.Assembling) { ResetInput(); return; }
#if ENABLE_INPUT_SYSTEM
            var mouse=Mouse.current; var keyboard=Keyboard.current;
            if(keyboard!=null && keyboard.escapeKey.wasPressedThisFrame) { repair.CancelRepair(); ResetInput(); return; }
            if(mouse==null) return;
            HandlePointer(mouse.position.ReadValue(),mouse.delta.ReadValue(),mouse.leftButton.wasPressedThisFrame,mouse.leftButton.wasReleasedThisFrame,mouse.rightButton.isPressed);
#else
            if(Input.GetKeyDown(KeyCode.Escape)) { repair.CancelRepair(); ResetInput(); return; }
            HandlePointer(Input.mousePosition,new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y"))*10f,Input.GetMouseButtonDown(0),Input.GetMouseButtonUp(0),Input.GetMouseButton(1));
#endif
        }
        /// <summary>포인터 상태에 따라 선택, 이동, 회전을 실행한다.</summary>
        private void HandlePointer(Vector2 pointer,Vector2 delta,bool down,bool up,bool rotate)
        {
            if (rotate && !dragging)
            {
                assembly.RotateAssembly(delta * rotationSensitivity, viewCamera);
                if (selectedPiece) selectedPiece.AlignToTarget();
            }
            if (down)
            {
                pointerHeld = TrySelectPiece(pointer);
                dragging = false;
                pressPointer = pointer;
                if (selectedPiece)
                {
                    grabOffset = (Vector2)viewCamera.WorldToScreenPoint(selectedPiece.MeshCenterWorld) - pointer;
                    dragPlane = new Plane(viewCamera.transform.forward, selectedPiece.MeshCenterWorld);
                }
            }
            if (selectedPiece && pointerHeld)
            {
                if (Vector2.Distance(pointer, pressPointer) >= dragThreshold) dragging = true;
                if (dragging) UpdateDragging(pointer);
            }
            if (!up) return;
            pointerHeld = false;
            // A simple click keeps selection/highlighting, allowing RMB rotation
            // to locate the target before starting a separate drag.
            if (selectedPiece && dragging) ReleaseDragging(pointer);
            dragging = false;
        }
        /// <summary>마우스 레이로 가장 앞의 조각을 선택한다.</summary>
        private bool TrySelectPiece(Vector2 pointer)
        {
            Physics.SyncTransforms();
            if(!Physics.Raycast(viewCamera.ScreenPointToRay(pointer),out var hit,100f,pieceLayer,QueryTriggerInteraction.Collide)) return false;
            var piece=hit.collider.GetComponentInParent<PlanterRepairPiece>();
            if(!piece || piece.IsSnapped) return false;
            if (selectedPiece && selectedPiece != piece)
            {
                visual.ClearHighlight();
                assembly.ReturnToPile(selectedPiece);
            }
            selectedPiece=piece;
            piece.BringToFront(viewCamera, assembly.DraggingRoot, assembly.GetSelectionDepth(viewCamera));
            visual.Highlight(piece);
            return true;
        }
        /// <summary>카메라 평행 평면에서 조각을 이동한다.</summary>
        private void UpdateDragging(Vector2 pointer)
        {
            Ray ray=viewCamera.ScreenPointToRay(pointer + grabOffset);
            if(dragPlane.Raycast(ray,out float distance)) selectedPiece.SetMeshCenter(ray.GetPoint(distance));
        }
        /// <summary>스냅을 시도하고 실패하면 더미로 복귀한다.</summary>
        private void ReleaseDragging(Vector2 pointer)
        {
            var piece=selectedPiece;
            if(assembly.TrySnap(piece,pointer,viewCamera))
            {
                selectedPiece = null;
                visual.ClearHighlight();
                visual.ShowCrack(piece);
                SoundManager.Play(Cue.ShortBeep);
                repair.EvaluateRepair();
            }
            else
            {
                SoundManager.Play(Cue.Drop, .55f);
                assembly.ReturnToPile(piece);
                piece.BringToFront(viewCamera, assembly.DraggingRoot, assembly.GetSelectionDepth(viewCamera));
            }
        }

        /// <summary>Clear transient input before cancel, collapse, reset or scene shutdown.</summary>
        public void ResetInput()
        {
            if (visual) visual.ClearHighlight();
            selectedPiece = null;
            pointerHeld = dragging = false;
        }
        private void OnDisable() => ResetInput();
    }
}
