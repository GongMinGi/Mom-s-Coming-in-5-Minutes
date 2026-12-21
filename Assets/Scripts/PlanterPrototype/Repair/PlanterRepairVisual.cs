using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Boundary-only ghost, selected target and black seams of fitted ceramic.</summary>
    public sealed class PlanterRepairVisual : MonoBehaviour
    {
        [SerializeField] private Material selectedMaterial, targetMaterial;
        [SerializeField] private Color guideColor = new Color(.73f, .87f, .92f, .22f);
        [SerializeField] private Color targetColor = new Color(1f, .76f, .22f, .95f);
        [SerializeField, Min(.0001f), Tooltip("Base width of the black seams in world units.")]
        private float crackWidth = .006f;
        [SerializeField, Min(.1f), Tooltip("Black seam width multiplier. 1.5 is 50% thicker than the original.")]
        private float crackWidthMultiplier = 1.5f;
        private PlanterRepairPiece selected;
        private PlanterRepairOutline target;
        /// <summary>선택한 조각과 대응 가이드를 강조한다.</summary>
        public void Highlight(PlanterRepairPiece piece)
        {
            ClearHighlight();
            if (!piece || piece.IsSnapped) return;
            selected = piece;
            // Keep the ceramic material, and emphasize its actual fracture boundary.
            selected.SetOutline(new Color(.025f, .018f, .015f, 1f), .008f, true);
            target = PlanterRepairOutline.GetOrCreate(piece.SnapTarget);
            target.SetStyle(targetColor, .009f, true);
        }
        /// <summary>전체 화분의 가이드를 반투명한 경계선으로 표시한다.</summary>
        public void SetGuide(Transform guide)
        {
            PlanterRepairOutline.GetOrCreate(guide).SetStyle(guideColor, .002f, false);
        }
        /// <summary>강조 전 재질을 복원한다.</summary>
        public void ClearHighlight()
        {
            if (selected)
            {
                if (selected.IsSnapped) selected.SetCrackVisible(crackWidth * crackWidthMultiplier);
                else selected.HideOutline();
            }
            if (target) target.SetStyle(guideColor, .002f, false);
            selected=null; target=null;
        }
        /// <summary>맞춰진 조각의 외부 파단 경계에 검은 균열을 표시한다.</summary>
        public void ShowCrack(PlanterRepairPiece piece) { if (piece) piece.SetCrackVisible(crackWidth * crackWidthMultiplier); }
        private void OnDisable() => ClearHighlight();
    }
}
