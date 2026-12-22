using UnityEngine;

namespace MomsComing
{
    /// <summary>타이틀 그림을 변형 없이 위아래로만 둥둥 띄운다.</summary>
    [RequireComponent(typeof(RectTransform)), DisallowMultipleComponent]
    public sealed class FloatingTitle : MonoBehaviour
    {
        [SerializeField, Min(0f), Tooltip("가운데에서 위아래로 움직이는 거리. 1920 x 1080 화면 기준 픽셀이다.")]
        private float distance = 16f;
        [SerializeField, Min(0.1f), Tooltip("한 번 올라갔다 내려오는 데 걸리는 시간(초).")]
        private float period = 3.6f;

        private RectTransform rect;
        private Vector2 origin;

        private void Awake()
        {
            rect = (RectTransform)transform;
            origin = rect.anchoredPosition;
        }

        private void Update()
        {
            float phase = Time.unscaledTime / period * Mathf.PI * 2f;
            rect.anchoredPosition = origin + Vector2.up * (Mathf.Sin(phase) * distance);
        }
    }
}
