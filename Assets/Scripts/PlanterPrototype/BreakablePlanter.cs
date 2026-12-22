using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>
    /// 화분의 파손과 복원을 관리하고 파손 시 도자기 조각과 식물, 흙을 분리하는 클래스
    /// </summary>
    public sealed class BreakablePlanter : MonoBehaviour
    {
        [Header("Assembled planter")]
        public Rigidbody body;
        public Collider intactCollider;
        public Rigidbody[] ceramicShards;
        public Rigidbody plantBody;
        public Transform looseSoil;
        public Transform outlet;
        public Transform debrisRoot;
        public SoilSpillEffect spill;

        [Header("Impact")]
        [Min(0.5f)] public float breakSpeed = 1.7f;
        public Vector3 releaseVelocity = new Vector3(0.18f, 0f, -1.15f);
        public Vector3 releaseSpin = new Vector3(-1.8f, 0.35f, 0.65f);
        [Range(0f, 2f)] public float shardSpread = 0.72f;

        public bool IsBroken { get; private set; }
        public bool IsReleased { get; private set; }
        public int ShardCount => ceramicShards == null ? 0 : ceramicShards.Length;
        public float BrokenAt { get; private set; }
        public event System.Action Resetting;
        public event System.Action<BreakablePlanter> Fractured;

        private Vector3 startPosition;
        private Quaternion startRotation;
        private PartPose[] shardPoses;
        private PartPose plantPose;
        private PartPose soilPose;
        private Vector3 incomingVelocity;
        private bool breakOnImpact = true;
        private bool initialized;
        private GameObject repairAppearance;
        private Renderer[] replacedRenderers;
        private bool[] replacedRendererStates;
        private PlanterGluePaint.RetainedMarks repairGlue;

        private struct PartPose
        {
            public Transform parent;
            public Vector3 position;
            public Quaternion rotation;
            public Vector3 scale;

            public PartPose(Transform part)
            {
                parent = part.parent;
                position = part.localPosition;
                rotation = part.localRotation;
                scale = part.localScale;
            }

            public void Restore(Transform part)
            {
                part.SetParent(parent, false);
                part.localPosition = position;
                part.localRotation = rotation;
                part.localScale = scale;
                part.gameObject.SetActive(true);
            }
        }

        private void Awake()
        {
            Initialize();
        }

        private void Initialize()
        {
            if (initialized) return;
            initialized = true;
            startPosition = transform.position;
            startRotation = transform.rotation;
            shardPoses = new PartPose[ceramicShards.Length];
            for (int i = 0; i < ceramicShards.Length; i++)
                shardPoses[i] = new PartPose(ceramicShards[i].transform);
            if (plantBody) plantPose = new PartPose(plantBody.transform);
            soilPose = new PartPose(looseSoil);
        }

        // The house can swap plants. A later repair must never pull a transplanted
        // root ball back out of its new pot. Call after positioning the new plant.
        public void SetPlant(Rigidbody plant, Transform soilOutlet)
        {
            plantBody = plant;
            outlet = soilOutlet;
            plantPose = plant ? new PartPose(plant.transform) : default;
        }

        /// <summary>파괴 전 조각의 로컬 위치와 회전을 반환한다.</summary>
        public Pose GetOriginalShardPose(int index) { Initialize(); return new Pose(shardPoses[index].position, shardPoses[index].rotation); }
        /// <summary>파괴 전 조각의 로컬 크기를 반환한다.</summary>
        public Vector3 GetOriginalShardScale(int index) { Initialize(); return shardPoses[index].scale; }

        /// <summary>
        /// 온전한 화분을 손에 들 수 있게 낙하와 충돌 판정을 멈추는 메서드
        /// </summary>
        public bool TryHoldIntact()
        {
            if (IsBroken == true)
            {
                return false;
            }

            // 약한 충돌로 살아남은 화분도 다시 들었다가 떨어뜨릴 수 있게 함
            MakeDormant(body);
            IsReleased = false;
            intactCollider.enabled = false;
            return true;
        }

        /// <summary>
        /// 기본 낙하에서는 충격에 의한 파손을 허용하는 메서드
        /// </summary>
        public void Release()
        {
            Release(true);
        }

        /// <summary>
        /// 손을 놓은 순간의 파손 가능 여부를 이번 낙하에 기록하는 메서드
        /// </summary>
        public void Release(bool canBreak)
        {
            Initialize();
            if (IsReleased == true || IsBroken == true)
            {
                return;
            }
            breakOnImpact = canBreak;
            IsReleased = true;
            body.isKinematic = false;
            body.useGravity = true;
            body.WakeUp();
            body.linearVelocity = releaseVelocity;
            body.angularVelocity = releaseSpin;
        }

        private void FixedUpdate()
        {
            if (IsReleased && !IsBroken)
                incomingVelocity = body.linearVelocity;
        }

        /// <summary>
        /// 낙하를 시작할 때 허용한 파손 조건과 충돌 속도를 확인해 화분을 깨뜨리는 메서드
        /// </summary>
        private void OnCollisionEnter(Collision collision)
        {
            if (IsReleased == false || IsBroken == true || breakOnImpact == false || collision.relativeVelocity.magnitude < breakSpeed)
            {
                return;
            }
            ContactPoint contact = collision.GetContact(0);
            // A new dynamic body can report the support it is lifting away from
            // on the very first step. Only count an impact into that surface.
            if (contact.normal.y > .7f && incomingVelocity.y > 0f) return;
            Fracture(contact.point, incomingVelocity);
        }

        public void Fracture(Vector3 impactPoint, Vector3 velocity)
        {
            Initialize();
            if (IsBroken) return;
            ClearRepairGlue();
            ClearRepairAppearance();
            IsBroken = true;
            IsReleased = true;
            BrokenAt = Time.time;
            intactCollider.enabled = false;
            MakeDormant(body);

            // Preserve some impact momentum. There is no radial explosion: pieces peel away and fall.
            Vector3 center = transform.TransformPoint(new Vector3(0f, 0.27f, 0f));
            for (int i = 0; i < ceramicShards.Length; i++)
            {
                Rigidbody shard = ceramicShards[i];
                shard.transform.SetParent(debrisRoot, true);
                Vector3 direction = Vector3.ProjectOnPlane(shard.worldCenterOfMass - center, Vector3.up);
                if (direction.sqrMagnitude < 0.001f)
                    direction = new Vector3(Mathf.Sin(i * 2.4f), 0f, Mathf.Cos(i * 2.4f));
                direction.Normalize();
                shard.position += direction * 0.012f + Vector3.up * 0.025f;
                Activate(shard);
                float variation = 0.78f + (i % 5) * 0.11f;
                Vector3 momentum = velocity * 0.28f;
                momentum.y = Mathf.Max(momentum.y, -0.65f);
                shard.linearVelocity = momentum + direction * (shardSpread * variation) + Vector3.up * 0.48f;
                shard.angularVelocity = new Vector3(Mathf.Cos(i * 1.7f), 0.45f, Mathf.Sin(i * 1.7f)) * 3.1f;
            }

            // Neighbouring convex hulls slightly overlap along irregular cuts. Their
            // separation impulses would launch thin pieces out of the room.
            for (int i = 0; i < ceramicShards.Length; i++)
            for (int j = i + 1; j < ceramicShards.Length; j++)
                Physics.IgnoreCollision(ceramicShards[i].GetComponent<Collider>(),
                    ceramicShards[j].GetComponent<Collider>(), true);

            if (plantBody)
            {
                plantBody.transform.SetParent(debrisRoot, true);
                plantBody.position += Vector3.up * 0.035f;
                Activate(plantBody);
                plantBody.linearVelocity = new Vector3(0.55f, 0.65f, -0.26f) + Vector3.ProjectOnPlane(velocity, Vector3.up) * 0.25f;
                plantBody.angularVelocity = new Vector3(-1.7f, 0.25f, -2.4f);
                looseSoil.SetParent(plantBody.transform, true);
                looseSoil.localPosition = new Vector3(0f, -0.11f, 0f);
                looseSoil.localRotation = Quaternion.identity;
                looseSoil.localScale = new Vector3(0.6f, 0.45f, 0.6f);
            }
            spill.Begin(outlet ? outlet : transform, looseSoil, plantBody ? plantBody.linearVelocity : velocity);
            MomsComing.MomAI.GameplaySuspicionManager.Instance?.AddSuspicion(60, "화분 파손");
            SoundManager.PlayAt(Cue.Break, impactPoint);
            SoundManager.PlayAt(Cue.Scatter, impactPoint);
            Fractured?.Invoke(this);
        }

        public void ResetPrototype()
        {
            Initialize();
            // A reset may also come from an external scene tool, not just the FPS controller.
            Resetting?.Invoke();
            RestoreIntact(new Pose(startPosition, startRotation), true);
        }

        /// <summary>Prepares the real shards for a direct glue test without impact forces or spilled soil.</summary>
        public bool PrepareGlueTest()
        {
            if (IsBroken || !body || !intactCollider || !looseSoil || !debrisRoot || !spill ||
                ceramicShards == null || ceramicShards.Length == 0) return false;
            foreach (Rigidbody shard in ceramicShards)
                if (!shard || !shard.GetComponent<MeshFilter>()?.sharedMesh) return false;

            Initialize();
            ClearRepairGlue();
            ClearRepairAppearance();
            spill.Clear();
            MakeDormant(body);
            intactCollider.enabled = false;
            foreach (Rigidbody shard in ceramicShards)
            {
                MakeDormant(shard);
                SetColliders(shard, false);
                shard.detectCollisions = false;
                shard.transform.SetParent(debrisRoot, true);
            }
            if (plantBody)
            {
                MakeDormant(plantBody);
                SetColliders(plantBody, false);
            }
            IsBroken = true;
            IsReleased = true;
            BrokenAt = Time.time;
            Physics.SyncTransforms();
            return true;
        }

        /// <summary>Restore the real planter at the assembly anchor, including plant and soil.</summary>
        public bool CompleteRepair(Pose pose, GameObject appearancePrefab = null)
        {
            Initialize();
            if (!IsBroken || body == null || intactCollider == null || looseSoil == null)
                return false;
            RestoreIntact(pose, false);
            if (appearancePrefab != null) ApplyRepairAppearance(appearancePrefab);
            MomsComing.MomAI.GameplaySuspicionManager.Instance?.ReduceSuspicion(35, "화분 수리 완료");
            return true;
        }

        /// <summary>Attach actual white glue marks after restoring the existing repaired planter.</summary>
        public void SetRepairGlue(PlanterGluePaint.RetainedMarks marks)
        {
            if (ReferenceEquals(repairGlue, marks)) return;
            ClearRepairGlue();
            repairGlue = marks;
        }

        private void ClearRepairGlue()
        {
            repairGlue?.Dispose();
            repairGlue = null;
        }

        private void ApplyRepairAppearance(GameObject prefab)
        {
            var renderers = new System.Collections.Generic.List<Renderer>();
            foreach (var shard in ceramicShards)
                renderers.AddRange(shard.GetComponentsInChildren<Renderer>());
            replacedRenderers = renderers.ToArray();
            replacedRendererStates = new bool[replacedRenderers.Length];
            for (int i = 0; i < replacedRenderers.Length; i++)
            {
                replacedRendererStates[i] = replacedRenderers[i].enabled;
                replacedRenderers[i].enabled = false;
            }
            repairAppearance = Instantiate(prefab, transform, false);
            repairAppearance.name = "Repaired pot appearance";
            repairAppearance.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            // Cosmetic prefabs never replace the working planter physics, plant or soil.
            foreach (var collider in repairAppearance.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var rigidbody in repairAppearance.GetComponentsInChildren<Rigidbody>(true))
            {
                rigidbody.isKinematic = true;
                rigidbody.detectCollisions = false;
            }
        }

        private void ClearRepairAppearance()
        {
            if (repairAppearance)
            {
                repairAppearance.SetActive(false);
                Destroy(repairAppearance);
            }
            repairAppearance = null;
            if (replacedRenderers != null)
                for (int i = 0; i < replacedRenderers.Length; i++)
                    if (replacedRenderers[i]) replacedRenderers[i].enabled = replacedRendererStates[i];
            replacedRenderers = null;
            replacedRendererStates = null;
        }

        private void RestoreIntact(Pose pose, bool removeCracks)
        {
            ClearRepairGlue();
            ClearRepairAppearance();
            spill.Clear();
            MakeDormant(body);
            for (int i = 0; i < ceramicShards.Length; i++)
            {
                var interactable = ceramicShards[i].GetComponent<PlanterShardInteractable>();
                if (interactable != null) interactable.ResetInteractionState();
                if (removeCracks) PlanterRepairOutline.RemoveFrom(ceramicShards[i].transform);
                MakeDormant(ceramicShards[i]);
                SetColliders(ceramicShards[i], false);
            }
            if (plantBody)
            {
                MakeDormant(plantBody);
                SetColliders(plantBody, false);
            }
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            for (int i = 0; i < ceramicShards.Length; i++)
                shardPoses[i].Restore(ceramicShards[i].transform);
            if (plantBody) plantPose.Restore(plantBody.transform);
            soilPose.Restore(looseSoil);
            intactCollider.enabled = true;
            body.detectCollisions = true;
            incomingVelocity = Vector3.zero;
            IsBroken = false;
            IsReleased = false;
            BrokenAt = 0f;
            Physics.SyncTransforms();
        }

        private static void Activate(Rigidbody target)
        {
            SetColliders(target, true);
            target.detectCollisions = true;
            target.isKinematic = false;
            target.useGravity = true;
            target.WakeUp();
        }

        private static void MakeDormant(Rigidbody target)
        {
            if (!target.isKinematic)
            {
                target.linearVelocity = Vector3.zero;
                target.angularVelocity = Vector3.zero;
            }
            target.isKinematic = true;
            target.useGravity = false;
        }

        private static void SetColliders(Rigidbody target, bool enabled)
        {
            foreach (Collider col in target.GetComponents<Collider>()) col.enabled = enabled;
        }

        private void OnDestroy() => ClearRepairGlue();
    }
}
