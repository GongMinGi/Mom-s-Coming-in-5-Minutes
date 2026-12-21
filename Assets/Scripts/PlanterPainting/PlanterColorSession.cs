using System.Collections.Generic;
using MomsComing.PlanterPrototype;
using StarterAssets;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MomsComing.PlanterPainting
{
    /// <summary>
    /// 책상에서 손에 든 물감으로 도자기 표면에 색을 덧칠하는 작업을 관리하는 클래스
    /// </summary>
    public sealed class PlanterColorSession : MonoBehaviour
    {
        [SerializeField, Min(0.005f)] private float brushRadius = 0.035f;
        private PlanterPaintCoverage coverage;
        private PlanterGluePaint brush;
        private BreakablePlanter target;
        private Camera cameraView;
        private FirstPersonController player;
        private StarterAssetsInputs inputs;
        private bool wasMoving;
        private bool wasLocked;
        private bool wasLooking;
        private CursorLockMode oldLock;
        private bool oldCursorVisible;
        private Pose oldCameraPose;
        private PaintJar jar;
        private Vector3 pivot;
        private float yaw;
        /// <summary>
        /// 플레이어가 책상에서 화분을 칠하는 중인지 반환하는 프로퍼티
        /// </summary>
        public bool Active { get; private set; }

        /// <summary>
        /// 본드와 같은 붓질 도구를 준비하고 화분 초기화에 연결하는 메서드
        /// </summary>
        public void Initialize(BreakablePlanter planter, Camera camera)
        {
            target = planter;
            if (target.TryGetComponent(out coverage) == false)
            {
                coverage = target.gameObject.AddComponent<PlanterPaintCoverage>();
            }
            cameraView = camera;
            brush = gameObject.AddComponent<PlanterGluePaint>();
            player = camera.GetComponentInParent<FirstPersonController>();
            inputs = camera.GetComponentInParent<StarterAssetsInputs>();
            target.Resetting += End;
        }

        /// <summary>
        /// 현재 물감색으로 작업 시점을 열고 플레이어 이동을 멈추는 메서드
        /// </summary>
        public void Begin(PaintJar paint)
        {
            if (Active == true || target.IsBroken == true || brush.BeginColor(target, cameraView, ApplyPigment) == false)
            {
                return;
            }
            jar = paint;
            jar.gameObject.SetActive(false);
            wasMoving = player.enabled;
            player.enabled = false;
            wasLooking = inputs.cursorInputForLook;
            wasLocked = inputs.cursorLocked;
            inputs.cursorInputForLook = false;
            inputs.cursorLocked = false;
            oldLock = Cursor.lockState;
            oldCursorVisible = Cursor.visible;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            oldCameraPose = new Pose(cameraView.transform.localPosition, cameraView.transform.localRotation);
            pivot = target.intactCollider.bounds.center;
            Vector3 direction = cameraView.transform.position - pivot;
            yaw = Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
            Active = true;
            FramePot();
        }

        /// <summary>
        /// 좌클릭 드래그로 칠하고 우클릭 드래그로 화분 둘레의 작업 시점을 회전하는 메서드
        /// </summary>
        public void HandleInput()
        {
            Keyboard keys = Keyboard.current;
            bool finish = keys != null && (keys.escapeKey.wasPressedThisFrame == true ||
                keys.enterKey.wasPressedThisFrame == true || keys.numpadEnterKey.wasPressedThisFrame == true);
            if (target.IsBroken == true || finish == true)
            {
                End();
                return;
            }
            Mouse mouse = Mouse.current;
            if (Application.isFocused == false || mouse == null)
            {
                brush.BreakStroke();
                return;
            }
            if (mouse.rightButton.isPressed == true)
            {
                brush.BreakStroke();
                yaw += mouse.delta.ReadValue().x * 0.35f;
                FramePot();
            }
            else if (mouse.leftButton.isPressed == true)
            {
                brush.Paint(mouse.position.ReadValue(), brushRadius);
                coverage.Flush();
            }
            else
            {
                brush.BreakStroke();
            }
        }

        /// <summary>
        /// 붓이 닿은 조각의 겉면 색상에 현재 물감을 직접 기록하는 메서드
        /// </summary>
        private void ApplyPigment(Transform part, int a, int b, int c, List<Vector3> polygon)
        {
            coverage.Stamp(part, a, b, c, polygon, jar);
        }

        /// <summary>
        /// 책상 위 화분을 움직이지 않고 카메라를 둘레로 이동하는 메서드
        /// </summary>
        private void FramePot()
        {
            Vector3 offset = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, 0.32f, 0.93f);
            cameraView.transform.SetPositionAndRotation(pivot + offset, Quaternion.LookRotation(-offset));
        }

        /// <summary>
        /// 붓자국을 실제 조각에 남기고 탐색 시점과 손에 든 통을 복구하는 메서드
        /// </summary>
        private void End()
        {
            if (Active == false)
            {
                return;
            }
            Active = false;
            brush.Clear();
            cameraView.transform.SetLocalPositionAndRotation(oldCameraPose.position, oldCameraPose.rotation);
            inputs.look = Vector2.zero;
            inputs.cursorInputForLook = wasLooking;
            inputs.cursorLocked = wasLocked;
            player.enabled = wasMoving;
            Cursor.lockState = oldLock;
            Cursor.visible = oldCursorVisible;
            jar.gameObject.SetActive(true);
        }

        /// <summary>
        /// 컴포넌트가 중지되면 작업 시점을 닫는 메서드
        /// </summary>
        private void OnDisable()
        {
            End();
        }

        /// <summary>
        /// 씬 종료 시 화분 초기화 구독을 정리하는 메서드
        /// </summary>
        private void OnDestroy()
        {
            if (target != null)
            {
                target.Resetting -= End;
            }
        }
    }
}
