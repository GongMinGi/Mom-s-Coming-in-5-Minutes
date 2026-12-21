using UnityEngine;

namespace MomsComing.Interaction
{
    /// <summary>
    /// 츄르와 작은 소품을 화면 오른쪽 손에 배치하는 클래스
    /// </summary>
    public static class SmallItemHandPose
    {
        /// <summary>
        /// 물체의 실제 크기를 유지하며 카메라 기준으로 손 위치와 각도를 맞추는 메서드
        /// </summary>
        public static void Attach(Transform item, Transform camera)
        {
            item.SetParent(camera, true);
            item.SetLocalPositionAndRotation(new Vector3(0.17f, -0.14f, 0.49f), Quaternion.Euler(-55f, -12f, 0f));
        }
    }
}
