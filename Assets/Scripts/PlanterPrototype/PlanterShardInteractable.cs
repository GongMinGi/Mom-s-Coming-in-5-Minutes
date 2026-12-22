using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>One ceramic piece, kept at its original size except while carried.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public sealed class PlanterShardInteractable : MonoBehaviour
    {
        public BreakablePlanter planter;
        [Min(0)] public int shardIndex;

        public Rigidbody Body { get { Initialize(); return body; } }
        public Vector3 OriginalWorldScale { get { Initialize(); return originalWorldScale; } }
        public bool IsHeld { get; private set; }
        public PlanterPlacementSurface PlacedSurface { get; private set; }
        public bool IsInRepair { get; private set; }
        public bool CanPickUp => !IsInRepair && planter != null && planter.IsBroken && !IsHeld && isActiveAndEnabled;

        private Rigidbody body;
        private Collider[] colliders;
        private Renderer[] renderers;
        private Vector3 originalWorldScale;
        private PhysicsMaterial[] originalPhysicsMaterials;
        private RigidbodyInterpolation originalInterpolation;
        private CollisionDetectionMode originalCollisionDetection;
        private bool initialized;
        private Bounds floorBounds;
        private Quaternion floorRotation;
        private readonly HeldItemShadows heldShadows = new();

        private void Awake() => Initialize();
        private void OnDestroy() => heldShadows.Release();

        private void Initialize()
        {
            if (initialized) return;
            initialized = true;
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>(true);
            renderers = GetComponentsInChildren<Renderer>(true);
            originalWorldScale = transform.lossyScale;
            originalPhysicsMaterials = new PhysicsMaterial[colliders.Length];
            for (int i = 0; i < colliders.Length; i++)
                originalPhysicsMaterials[i] = colliders[i].sharedMaterial;
            originalInterpolation = body.interpolation;
            originalCollisionDetection = body.collisionDetectionMode;
        }

        public Bounds WorldBounds
        {
            get
            {
                Initialize();
                Bounds bounds = new Bounds(transform.position, Vector3.zero);
                bool found = false;
                foreach (Renderer part in renderers)
                {
                    if (part == null || !part.enabled) continue;
                    if (!found) { bounds = part.bounds; found = true; }
                    else bounds.Encapsulate(part.bounds);
                }
                return bounds;
            }
        }

        internal void Carry(Transform cameraTransform, Vector3 position, Vector3 eulerAngles, float displaySize)
        {
            Initialize();
            RestoreRepairPhysics();
            MeshFilter filter = GetComponent<MeshFilter>();
            Vector3 size = filter != null ? Vector3.Scale(filter.sharedMesh.bounds.size, originalWorldScale) : WorldBounds.size;
            float largestDimension = Mathf.Max(size.x, size.y, size.z);
            ReleaseSlot();
            Freeze();
            SetColliders(false);
            body.detectCollisions = false;
            IsHeld = true;
            SetWorldScale(originalWorldScale);
            PrepareFloorPlacement(filter);
            FirstPersonInteraction.AttachToHand(transform, cameraTransform, position,
                Quaternion.Euler(eulerAngles), displaySize, largestDimension);
            heldShadows.Apply(transform);
            SoundManager.Play(Cue.Pickup);
        }

        internal void Place(PlanterPlacementSurface surface, Transform slot)
        {
            PlaceAt(surface, slot, new Pose(slot.position, slot.rotation));
        }

        internal bool TryGetFloorPosition(Ray ray, Transform playerRoot, LayerMask mask, out Vector3 position)
        {
            position = default;
            return IsHeld && FirstPersonInteraction.TryGetFloorPosition(ray, playerRoot, mask,
                transform, floorBounds, out position);
        }

        internal bool PlaceOnFloor(Vector3 position)
        {
            if (!IsHeld) return false;
            ReleaseSlot();
            PlaceAt(null, planter ? planter.debrisRoot : null, new Pose(position, floorRotation));
            return true;
        }

        private void PrepareFloorPlacement(MeshFilter filter)
        {
            if (!filter || !filter.sharedMesh)
            {
                floorRotation = transform.rotation;
                floorBounds = WorldBounds;
                floorBounds.center -= transform.position;
                return;
            }
            var pose = planter.GetOriginalShardPose(shardIndex);
            var outward = Vector3.ProjectOnPlane(pose.position, Vector3.up);
            floorRotation = shardIndex == planter.ShardCount - 1 || outward.sqrMagnitude < .001f
                ? Quaternion.identity
                : Quaternion.Euler(90, 90, 0) * Quaternion.Inverse(Quaternion.LookRotation(outward)) * pose.rotation;
            // Calculate the real resting bounds before the hand scales the piece down.
            var vertices = filter.sharedMesh.vertices;
            floorBounds = new Bounds(floorRotation * Vector3.Scale(vertices[0], originalWorldScale), Vector3.zero);
            foreach (var vertex in vertices)
                floorBounds.Encapsulate(floorRotation * Vector3.Scale(vertex, originalWorldScale));
        }

        private void PlaceAt(PlanterPlacementSurface surface, Transform parent, Pose pose)
        {
            if (IsHeld) SoundManager.Play(Cue.Drop);
            Initialize();
            heldShadows.Release();
            RestoreRepairPhysics();
            Freeze();
            SetColliders(false);
            transform.SetParent(parent, true);
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            SetWorldScale(originalWorldScale);
            IsHeld = false;
            IsInRepair = false;
            PlacedSurface = surface;
            body.detectCollisions = true;
            SetColliders(true);
            Physics.SyncTransforms();
        }

        /// <summary>수리 중 물리 충돌을 차단하고 슬롯을 해제한다.</summary>
        public void EnterRepair(Transform parent)
        {
            heldShadows.Release();
            Initialize(); RestoreRepairPhysics(); ReleaseSlot(); Freeze(); IsHeld=false; IsInRepair=true;
            SetColliders(false); body.detectCollisions=false;
            transform.SetParent(parent,true); SetWorldScale(originalWorldScale);
        }
        /// <summary>수리 실패 조각을 다시 물리 상태로 복구한다.</summary>
        public void ReleaseFromRepair(Vector3 velocity)
        {
            heldShadows.Release();
            Initialize(); RestoreRepairPhysics(); ReleaseSlot();
            transform.SetParent(planter != null ? planter.debrisRoot : null,true); IsInRepair=false; IsHeld=false;
            SetWorldScale(originalWorldScale); SetColliders(true); body.detectCollisions=true;
            body.isKinematic=false; body.useGravity=true;
            body.interpolation=originalInterpolation;
            body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity=velocity; body.angularVelocity=Vector3.zero; body.WakeUp();
        }

        /// <summary>Temporarily remove table friction while a failed assembly slides off.</summary>
        public void ApplyRepairSlideMaterial(PhysicsMaterial material)
        {
            Initialize();
            foreach (Collider part in colliders)
                if (part != null) part.sharedMaterial = material;
        }

        public void RestoreRepairPhysics()
        {
            Initialize();
            for (int i = 0; i < colliders.Length; i++)
                if (colliders[i] != null) colliders[i].sharedMaterial = originalPhysicsMaterials[i];
        }
        /// <summary>수리 취소 시 원래 인덱스 슬롯으로 돌아간다.</summary>
        public bool ReturnToSurface(PlanterPlacementSurface surface)
        {
            if(surface == null || !surface.Store(this)) return false;
            IsInRepair=false; return true;
        }
        internal void ResetInteractionState()
        {
            Initialize();
            heldShadows.Release();
            RestoreRepairPhysics();
            ReleaseSlot();
            IsInRepair = false;
            // Detach from the hand/slot before the planter restores its saved assembly pose.
            if (planter != null && planter.debrisRoot != null)
                transform.SetParent(planter.debrisRoot, true);
            SetWorldScale(originalWorldScale);
            IsHeld = false;
            Freeze();
            body.interpolation = originalInterpolation;
            body.collisionDetectionMode = originalCollisionDetection;
            body.detectCollisions = true;
            SetColliders(false);
        }

        private void ReleaseSlot()
        {
            if (PlacedSurface != null) PlacedSurface.Release(this);
            PlacedSurface = null;
        }

        private void Freeze()
        {
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.None;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
        }

        private void SetColliders(bool value)
        {
            foreach (Collider part in colliders)
                if (part != null) part.enabled = value;
        }

        private void SetWorldScale(Vector3 scale)
        {
            Vector3 parentScale = transform.parent != null ? transform.parent.lossyScale : Vector3.one;
            transform.localScale = new Vector3(
                scale.x / NonZero(parentScale.x), scale.y / NonZero(parentScale.y), scale.z / NonZero(parentScale.z));
        }

        private static float NonZero(float value) => Mathf.Abs(value) < 0.0001f ? 1f : value;
    }
}
