using System.Collections.Generic;
using MomsComing.PlanterPrototype;
using UnityEngine;

namespace MomsComing.CatAI
{
    /// <summary>
    /// 도주 중 고양이의 몸에 닿은 소품을 이동 방향으로 밀어내는 클래스
    /// </summary>
    public sealed class CatMessImpact : MonoBehaviour
    {
        [SerializeField] private LayerMask propLayers;
        [SerializeField, Min(0.01f)] private float bodyRadius = 0.29f;
        [SerializeField, Min(0f)] private float pushSpeed = 3.2f;

        private Collider[] hits = new Collider[8];
        private HashSet<Rigidbody> previousContacts = new HashSet<Rigidbody>();
        private HashSet<Rigidbody> currentContacts = new HashSet<Rigidbody>();

        /// <summary>
        /// 고양이가 도약하면서 밀어낼 수 있는 소품 레이어를 반환하는 프로퍼티
        /// </summary>
        public LayerMask PropLayers => propLayers;

        /// <summary>
        /// 두 프레임 사이에 몸통이 지나간 구간에서 새로 접촉한 소품에 충격을 주는 메서드
        /// </summary>
        public void PushAlong(Vector3 from, Vector3 to)
        {
            if (from == to)
            {
                return;
            }
            Vector3 offset = Vector3.up * 0.28f;
            PhysicsScene scene = gameObject.scene.GetPhysicsScene();
            int count = scene.OverlapCapsule(from + offset, to + offset, bodyRadius, hits, propLayers, QueryTriggerInteraction.Ignore);
            while (count == hits.Length)
            {
                System.Array.Resize(ref hits, hits.Length * 2);
                count = scene.OverlapCapsule(from + offset, to + offset, bodyRadius, hits, propLayers, QueryTriggerInteraction.Ignore);
            }

            Vector3 direction = Vector3.ProjectOnPlane(to - from, Vector3.up).normalized;
            currentContacts.Clear();
            for (int index = 0; index < count; index++)
            {
                Rigidbody body = hits[index].attachedRigidbody;
                if (body == null || currentContacts.Add(body) == false || previousContacts.Contains(body) == true)
                {
                    continue;
                }
                if (body.TryGetComponent(out BreakablePlanter planter) == true && planter.IsReleased == false)
                {
                    // 화분의 기존 낙하 및 파손 처리를 활성화한 뒤 충격을 전달함
                    planter.Release();
                }
                if (body.isKinematic == false)
                {
                    Vector3 contact = hits[index].ClosestPoint(to + offset);
                    body.AddForceAtPosition(direction * pushSpeed + Vector3.up * 0.65f, contact, ForceMode.VelocityChange);
                }
            }
            // 같은 소품을 스치는 동안 프레임마다 충격이 누적되지 않도록 접촉 기록을 교대함
            HashSet<Rigidbody> swap = previousContacts;
            previousContacts = currentContacts;
            currentContacts = swap;
        }
    }
}
