using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Explicit ray target. A low sofa access trigger permits retrieval without selecting through the sofa body.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Collider))]
    public sealed class PlanterPlacementTarget : MonoBehaviour
    {
        public PlanterPlacementSurface surface;
        public bool allowPlacement = true;
        public bool allowRetrieval;
    }
}
