using TMPro;
using UnityEngine;

namespace MomsComing
{
    /// <summary>메뉴에서 확정한 그림과 이서윤체를 코드로 그리는 화면도 함께 쓰도록 묶은 설정.</summary>
    public sealed class GameUITheme : ScriptableObject
    {
        [Tooltip("IMGUI 화면이 쓰는 이서윤체 원본. 대화 입력처럼 어떤 글자가 나올지 모르는 곳도 처리한다.")]
        public Font font;
        [Tooltip("캔버스 화면이 쓰는 이서윤체 SDF. 새 문구를 추가하면 Tools/Mom's Coming/Rebuild UI Font로 다시 만든다.")]
        public TMP_FontAsset textFont;
        public Sprite panel;
        public Sprite button;
        public Sprite barTrack;
        public Sprite barFill;
    }
}
