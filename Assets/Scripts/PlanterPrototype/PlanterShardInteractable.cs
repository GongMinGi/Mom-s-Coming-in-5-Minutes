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
        public bool CanPickUp => planter != null && planter.IsBroken && !IsHeld && isActiveAndEnabled;

        private Rigidbody body;
        private Collider[] colliders;
        private Renderer[] renderers;
        private Vector3 originalWorldScale;
        private bool initialized;

        private void Awake() => Initialize();

        private void Initialize()
        {
            if (initialized) return;
            initialized = true;
            body = GetComponent<Rigidbody>();
            colliders = GetComponentsInChildren<Collider>(true);
            renderers = GetComponentsInChildren<Renderer>(true);
            originalWorldScale = transform.lossyScale;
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
            MeshFilter filter = GetComponent<MeshFilter>();
            Vector3 size = filter != null ? Vector3.Scale(filter.sharedMesh.bounds.size, originalWorldScale) : WorldBounds.size;
            float largestDimension = Mathf.Max(size.x, size.y, size.z);
            float scale = largestDimension > 0.001f ? Mathf.Min(1f, displaySize / largestDimension) : 1f;
            ReleaseSlot();
            Freeze();
            SetColliders(false);
            body.detectCollisions = false;
            IsHeld = true;
            transform.SetParent(cameraTransform, true);
            transform.localPosition = position;
            transform.localRotation = Quaternion.Euler(eulerAngles);
            SetWorldScale(originalWorldScale * scale);
        }

        internal void Place(PlanterPlacementSurface surface, Transform slot)
        {
            Initialize();
            Freeze();
            SetColliders(false);
            transform.SetParent(slot, true);
            transform.SetPositionAndRotation(slot.position, slot.rotation);
            SetWorldScale(originalWorldScale);
            IsHeld = false;
            PlacedSurface = surface;
            body.detectCollisions = true;
            SetColliders(true);
            Physics.SyncTransforms();
        }

        internal void ResetInteractionState()
        {
            Initialize();
            ReleaseSlot();
            // Detach from the hand/slot before the planter restores its saved assembly pose.
            if (planter != null && planter.debrisRoot != null)
                transform.SetParent(planter.debrisRoot, true);
            SetWorldScale(originalWorldScale);
            IsHeld = false;
            Freeze();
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
