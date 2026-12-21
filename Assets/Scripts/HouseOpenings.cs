using UnityEngine;

namespace Home
{
    /// <summary>Doors and window groups on the House scene root.</summary>
    [DisallowMultipleComponent]
    public sealed class HouseOpenings : MonoBehaviour
    {
        [Header("Doors")]
        [SerializeField] HouseOpening entrance;
        [SerializeField] HouseOpening kidsDoor;
        [SerializeField] HouseOpening balconySlider;

        [Header("Windows")]
        [SerializeField] HouseOpening livingWindow;
        [SerializeField] HouseOpening outerWindow;
        [SerializeField] HouseOpening kidsWindow;

        public HouseOpening Entrance => entrance;
        public HouseOpening KidsDoor => kidsDoor;
        public HouseOpening BalconySlider => balconySlider;
        public HouseOpening LivingWindow => livingWindow;
        public HouseOpening OuterWindow => outerWindow;
        public HouseOpening KidsWindow => kidsWindow;

        public void SetAllOpen(bool open, bool immediate = false)
        {
            entrance.SetOpen(open, immediate);
            kidsDoor.SetOpen(open, immediate);
            balconySlider.SetOpen(open, immediate);
            livingWindow.SetOpen(open, immediate);
            outerWindow.SetOpen(open, immediate);
            kidsWindow.SetOpen(open, immediate);
        }
    }
}
