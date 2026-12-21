using UnityEngine;

namespace MomsComing.PlanterPainting
{
    /// <summary>
    /// 게임 시작 시 지정된 물감 통 여섯 개에 서로 다른 색을 배정하는 클래스
    /// </summary>
    public sealed class PaintJarPalette : MonoBehaviour
    {
        /// <summary>
        /// 통의 위치를 유지하면서 팔레트의 여섯 색을 한 번씩 사용하는 메서드
        /// </summary>
        private void Awake()
        {
            PaintJar[] jars = GetComponentsInChildren<PaintJar>();
            (PaintPigment id, string name, Color32 color)[] palette =
            {
                (PaintPigment.Red, "빨강", new Color32(220, 57, 54, 255)),
                (PaintPigment.Brown, "갈색", new Color32(115, 72, 46, 255)),
                (PaintPigment.Yellow, "노랑", new Color32(250, 213, 47, 255)),
                (PaintPigment.Green, "초록", new Color32(49, 169, 91, 255)),
                (PaintPigment.Blue, "파랑", new Color32(56, 114, 217, 255)),
                (PaintPigment.Purple, "보라", new Color32(152, 81, 198, 255))
            };
            if (jars.Length != palette.Length)
            {
                Debug.LogError("활성 물감 통을 여섯 개 배치해야 함", this);
                return;
            }

            // 선택한 통의 자리를 마지막 후보로 채워 다음 추첨에서 같은 통을 제외함
            for (int index = jars.Length - 1; index >= 0; index--)
            {
                int selected = Random.Range(0, index + 1);
                PaintJar jar = jars[selected];
                jars[selected] = jars[index];
                jar.SetColor(palette[index].id, palette[index].name, palette[index].color);
            }
        }
    }
}
