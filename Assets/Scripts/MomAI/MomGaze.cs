using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 엄마가 아이 눈을 바라보게 머리와 목을 돌린다. 애니메이션이 자세를 정한 뒤(LateUpdate)에 덧입히므로
    /// 어떤 동작을 재생하든 시선만 따로 맞출 수 있다. 아이가 키가 작아 엄마는 살짝 내려다보게 된다.
    /// </summary>
    public sealed class MomGaze : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] private float headShare = .65f;
        [SerializeField, Min(0)] private float maxYaw = 70f;
        [SerializeField, Min(0)] private float maxPitch = 40f;
        [SerializeField, Min(.1f)] private float blendSpeed = 3f;
        [Tooltip("시선 방향이 바뀔 때 고개가 따라가는 데 걸리는 시간(초). 클수록 천천히 돌린다.")]
        [SerializeField, Min(.01f)] private float turnSmoothTime = .28f;
        [Tooltip("고개를 돌리는 최대 속도(도/초)")]
        [SerializeField, Min(1f)] private float maxTurnSpeed = 220f;

        private Transform head, neck;
        private Transform target;
        private float weight;
        // 몸 정면 기준으로 지금 고개가 향한 각도. 목표가 바뀌어도 여기서부터 부드럽게 따라간다.
        private float yaw, pitch, yawVelocity, pitchVelocity;

        /// <summary>바라볼 대상. null이면 시선을 풀고 애니메이션 그대로 둔다.</summary>
        public Transform Target
        {
            get => target;
            set => target = value;
        }

        private void Awake()
        {
            var animator = GetComponentInChildren<Animator>();
            if (animator && animator.isHuman)
            {
                head = animator.GetBoneTransform(HumanBodyBones.Head);
                neck = animator.GetBoneTransform(HumanBodyBones.Neck);
            }
            if (!head) head = FindBone(transform, "head");
            if (!neck && head) neck = head.parent;
            if (!head) Debug.LogWarning("[MomGaze] 머리 뼈를 찾지 못해 시선을 맞추지 않는다.", this);
        }

        private static Transform FindBone(Transform root, string part)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name.ToLowerInvariant().Contains(part)) return t;
            return null;
        }

        private void LateUpdate()
        {
            weight = Mathf.MoveTowards(weight, target ? 1f : 0f, blendSpeed * Time.deltaTime);
            if (!head) return;
            if (weight <= 0f)
            {
                yaw = pitch = yawVelocity = pitchVelocity = 0f;
                return;
            }

            // 목표가 있으면 그쪽 각도로, 없으면 정면(0,0)으로 부드럽게 돌아간다. 한 프레임에 튀지 않는다.
            float wantYaw = 0f, wantPitch = 0f;
            if (target)
            {
                Vector3 local = transform.InverseTransformDirection(target.position - head.position);
                wantYaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -maxYaw, maxYaw);
                wantPitch = Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -maxPitch, maxPitch);
            }
            yaw = Mathf.SmoothDampAngle(yaw, wantYaw, ref yawVelocity, turnSmoothTime, maxTurnSpeed);
            pitch = Mathf.SmoothDampAngle(pitch, wantPitch, ref pitchVelocity, turnSmoothTime, maxTurnSpeed);
            Vector3 clamped = transform.TransformDirection(Quaternion.Euler(pitch, yaw, 0) * Vector3.forward);

            // 지금 머리가 보는 방향(몸 정면 기준)에서 목표 방향까지의 회전을 목과 머리가 나눠 맡는다.
            Vector3 facing = transform.forward;
            var full = Quaternion.FromToRotation(facing, clamped);
            if (neck && neck != head)
                neck.rotation = Quaternion.Slerp(Quaternion.identity, full, weight * (1f - headShare)) * neck.rotation;
            head.rotation = Quaternion.Slerp(Quaternion.identity, full, weight * headShare) * head.rotation;
        }
    }
}
