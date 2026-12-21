using UnityEngine;

namespace MomsComing
{
    /// <summary>
    /// 오브젝트가 속한 씬에서 우선 조회할 사운드 뱅크를 등록하는 클래스
    /// </summary>
    [DefaultExecutionOrder(-1000), DisallowMultipleComponent]
    public sealed class SceneSoundBank : MonoBehaviour
    {
        [SerializeField] private SoundBank bank;
        private SoundManager manager;

        public SoundBank Bank => bank;

        /// <summary>
        /// 씬이 활성화되면 로컬 뱅크를 관리자에 연결함
        /// </summary>
        private void OnEnable()
        {
            manager = SoundManager.Instance;
            if (manager != null)
            {
                manager.Register(this);
            }
        }

        /// <summary>
        /// 컴포넌트 비활성화 또는 씬 언로드 시 로컬 뱅크를 해제함
        /// </summary>
        private void OnDisable()
        {
            if (manager != null)
            {
                manager.Unregister(this);
            }
        }
    }
}
