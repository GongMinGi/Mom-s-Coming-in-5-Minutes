using UnityEngine;
using UnityEngine.InputSystem;

namespace Home
{
    // The FBX stores the fully open pose. Only the panels move, leaving their frames in place.
    public sealed class HouseOpening : MonoBehaviour
    {
        [System.Serializable]
        public struct Panel
        {
            public Transform part;
            public Vector3 closedPosition, openPosition;
            public Quaternion closedRotation, openRotation;
        }

        public Panel[] panels;
        public Key shortcut;
        [SerializeField] bool blockPlayerInteraction;
        [SerializeField] bool open = true;
        [SerializeField, Min(0.05f)] float duration = 0.55f;
        float progress;

        /// <summary>The requested state, including while the panels are moving.</summary>
        public bool IsOpen => open;
        public bool CanPlayerInteract => isActiveAndEnabled && !blockPlayerInteraction;
        public bool IsMoving => progress != Target;
        float Target => open ? 1f : 0f;

        void Awake() => SetOpen(open, true);

        public void Open() => SetOpen(true);
        public void Close() => SetOpen(false);

        [ContextMenu("Toggle opening")]
        public void Toggle() => SetOpen(!open, !Application.isPlaying);

        public void SetOpen(bool value, bool immediate = false)
        {
            open = value;
            if (!immediate) return;
            progress = Target;
            ApplyPose(progress);
        }

        void Update()
        {
            if (CanPlayerInteract && shortcut != Key.None && Keyboard.current != null && Keyboard.current[shortcut].wasPressedThisFrame)
                Toggle();

            if (!IsMoving) return;
            progress = Mathf.MoveTowards(progress, Target, Time.deltaTime / duration);
            ApplyPose(Mathf.SmoothStep(0f, 1f, progress));
        }

        void ApplyPose(float t)
        {
            foreach (var panel in panels)
                panel.part.SetLocalPositionAndRotation(
                    Vector3.Lerp(panel.closedPosition, panel.openPosition, t),
                    Quaternion.Slerp(panel.closedRotation, panel.openRotation, t));
        }
    }
}
