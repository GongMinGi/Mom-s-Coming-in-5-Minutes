using MomsComing.Interaction;
using UnityEngine;

namespace MomsComing.PlanterPainting
{
    /// <summary>
    /// 물감 통의 색과 집기·낙하 상태를 관리하는 클래스
    /// </summary>
    public sealed class PaintJar : MonoBehaviour
    {
        [SerializeField] private Renderer label;
        [SerializeField] private BoxCollider pickupCollider;
        /// <summary>
        /// 집기 안내에 표시할 물감색 이름을 반환하는 프로퍼티
        /// </summary>
        public string ColorName { get; private set; }
        /// <summary>
        /// 화분의 색별 면적 집계에 사용할 물감 종류를 반환하는 프로퍼티
        /// </summary>
        public PaintPigment Pigment { get; private set; }
        /// <summary>
        /// 물감 통과 붓자국에 적용할 색을 반환하는 프로퍼티
        /// </summary>
        public Color PaintColor { get; private set; }
        private Transform home;
        private Vector3 homeScale;
        private Rigidbody body;
        /// <summary>
        /// 물감 통을 내려놓을 공간을 확인할 때 사용할 충돌 범위를 반환하는 프로퍼티
        /// </summary>
        public Bounds DropBounds { get; private set; }

        /// <summary>
        /// 물감 통을 내려놓을 때 복구할 크기와 충돌 범위를 기록하는 메서드
        /// </summary>
        private void Awake()
        {
            body = GetComponent<Rigidbody>();
            home = transform.parent;
            homeScale = transform.localScale;
            DropBounds = new Bounds(Vector3.Scale(pickupCollider.center, transform.lossyScale),
                Vector3.Scale(pickupCollider.size, transform.lossyScale));
        }

        /// <summary>
        /// 배정된 물감색을 도색 데이터와 통의 외형에 함께 적용하는 메서드
        /// </summary>
        public void SetColor(PaintPigment pigment, string colorName, Color color)
        {
            Pigment = pigment;
            ColorName = colorName;
            PaintColor = color;
            // 공유 머티리얼을 수정하면 모든 통의 색이 함께 바뀌므로 렌더러별로 적용함
            MaterialPropertyBlock properties = new MaterialPropertyBlock();
            label.GetPropertyBlock(properties);
            properties.SetColor("_BaseColor", color);
            label.SetPropertyBlock(properties);
        }

        /// <summary>
        /// 물감 통의 물리 이동을 멈추고 츄르와 같은 손 위치에 배치하는 메서드
        /// </summary>
        public void PickUp(Transform camera)
        {
            // 손에 든 물감은 카메라를 따라가고 내려놓은 뒤에만 중력을 받음
            body.isKinematic = true;
            pickupCollider.enabled = false;
            SmallItemHandPose.Attach(transform, camera);
        }

        /// <summary>
        /// 물감 통을 조준한 위치에 놓고 중력을 다시 적용하는 메서드
        /// </summary>
        public void DropAt(Vector3 position)
        {
            transform.SetParent(home, false);
            transform.localScale = homeScale;
            transform.SetPositionAndRotation(position, Quaternion.identity);
            pickupCollider.enabled = true;
            Physics.SyncTransforms();
            body.isKinematic = false;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
            body.WakeUp();
        }
    }
}
