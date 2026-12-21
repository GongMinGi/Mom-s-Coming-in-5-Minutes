using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>수리 시점으로 전환하고 기존 카메라 상태를 복원한다.</summary>
    public sealed class PlanterRepairCamera : MonoBehaviour
    {
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Transform repairCameraPose;
        [SerializeField] private float orthographicSize = 1f;
        [SerializeField] private float minimumHorizontalSize = .85f;
        private Pose original;
        private bool orthographic;
        private float size;
        private bool entered;
        public Camera ViewCamera => viewCamera;
        public bool IsReady => viewCamera && repairCameraPose;
        /// <summary>카메라 상태를 저장하고 수리 위치로 이동한다.</summary>
        public void EnterRepair()
        {
            if (entered || !IsReady) return;
            original = new Pose(viewCamera.transform.localPosition, viewCamera.transform.localRotation);
            orthographic = viewCamera.orthographic;
            size = viewCamera.orthographicSize;
            viewCamera.transform.SetPositionAndRotation(repairCameraPose.position, repairCameraPose.rotation);
            viewCamera.orthographic = true;
            viewCamera.orthographicSize = Mathf.Max(orthographicSize, minimumHorizontalSize / Mathf.Max(.1f, viewCamera.aspect));
            entered = true;
        }
        /// <summary>기존 카메라 상태를 복원한다.</summary>
        public void ExitRepair()
        {
            if (!entered) return;
            entered = false;
            if (!viewCamera) return;
            viewCamera.transform.SetLocalPositionAndRotation(original.position, original.rotation);
            viewCamera.orthographic = orthographic;
            viewCamera.orthographicSize = size;
        }

        private void OnDisable() => ExitRepair();
    }
}
