using MomsComing.PlanterPrototype;
using UnityEngine;
using UnityEngine.UI;

namespace Home
{
    /// <summary>The single inventory slot reflects the repair system's actual glue ownership.</summary>
    [DisallowMultipleComponent]
    public sealed class HouseInventoryView : MonoBehaviour
    {
        public PlanterRepairController repair;
        public Image slotFrame;
        public Image glueImage;
        public Color emptyFrame = new Color32(26, 45, 47, 255);
        public Color occupiedFrame = new Color32(154, 231, 195, 255);

        public bool ShowsGlue => glueImage && glueImage.enabled;

        bool previousHasGlue;
        bool initialized;

        void OnEnable() => Refresh();

        void LateUpdate()
        {
            bool hasGlue = repair && repair.HasGlue;
            if (!initialized || hasGlue != previousHasGlue) Refresh();
        }

        /// <summary>The reusable glue stays visible until the round resets its ownership.</summary>
        public void Refresh()
        {
            previousHasGlue = repair && repair.HasGlue;
            initialized = true;
            if (glueImage) glueImage.enabled = previousHasGlue;
            if (slotFrame) slotFrame.color = previousHasGlue ? occupiedFrame : emptyFrame;
        }
    }
}
