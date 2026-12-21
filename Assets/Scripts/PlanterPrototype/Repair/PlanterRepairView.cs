using TMPro;
using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Repair progress, controls and failure feedback. The panel never intercepts shard clicks.</summary>
    public sealed class PlanterRepairView : MonoBehaviour
    {
        [SerializeField] private GameObject repairPanel;
        [SerializeField] private TMP_Text pieceCountText, resultText;
        [SerializeField] private TMP_Text instructionsText, glueText;
        private TMP_FontAsset runtimeFont;
        private bool visible;
        private string countMessage = string.Empty;
        private string resultMessage = string.Empty;
        private string glueMessage = string.Empty;
        private Font fallbackFont;
        private GUIStyle fallbackStyle;

        public bool IsReady => repairPanel && pieceCountText && resultText;

        private void Awake()
        {
            if (repairPanel) repairPanel.SetActive(false);
            foreach (TMP_Text text in GetComponentsInChildren<TMP_Text>(true))
            {
                text.raycastTarget = false;
                if (text.font && text.font.HasCharacter('조')) continue;
                if (!runtimeFont)
                {
                    foreach (string family in new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR" })
                    {
                        runtimeFont = TMP_FontAsset.CreateFontAsset(family, "Regular", 48);
                        if (runtimeFont) break;
                    }
                }
                if (runtimeFont) text.font = runtimeFont;
            }
            if (instructionsText)
                instructionsText.text = "조각 클릭 · 왼쪽 윤곽으로 드래그\n마우스 오른쪽 드래그: 화분 회전   |   ESC: 취소";
        }

        public void Show()
        {
            visible = true;
            if (repairPanel) repairPanel.SetActive(true);
            ShowResult(string.Empty);
        }

        public void Hide()
        {
            visible = false;
            if (repairPanel) repairPanel.SetActive(false);
        }

        public void UpdatePieceCount(int current, int total) => UpdatePieceCount(current, total, total);

        public void UpdatePieceCount(int current, int collected, int required)
        {
            countMessage = $"조립 {current} / {collected}    모은 조각 {collected} / 전체 {required}";
            if (pieceCountText) pieceCountText.text = countMessage;
        }

        public void UpdateGlue(bool available)
        {
            glueMessage = available ? "본드 보유" : "본드 없음";
            if (glueText) glueText.text = glueMessage;
        }

        public void ShowResult(string message)
        {
            resultMessage = message;
            if (resultText) resultText.text = message;
        }

        private void OnGUI()
        {
            if (!visible || IsReady) return;
            if (fallbackStyle == null)
            {
                fallbackFont = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Arial" }, 20);
                fallbackStyle = new GUIStyle(GUI.skin.box) { font = fallbackFont, fontSize = 20, alignment = TextAnchor.MiddleCenter };
                fallbackStyle.normal.textColor = Color.white;
            }
            GUI.Box(new Rect(20, 20, Screen.width - 40, 55), countMessage + "    " + glueMessage, fallbackStyle);
            GUI.Box(new Rect(20, Screen.height - 85, Screen.width - 40, 65),
                string.IsNullOrEmpty(resultMessage) ? "조각 클릭 · 왼쪽 윤곽으로 드래그\n오른쪽 드래그: 화분 회전    ESC: 취소" : resultMessage, fallbackStyle);
        }

        private void OnDestroy()
        {
            if (runtimeFont)
            {
                if (runtimeFont.material) Destroy(runtimeFont.material);
                foreach (Texture2D atlas in runtimeFont.atlasTextures) if (atlas) Destroy(atlas);
                Destroy(runtimeFont);
            }
            if (fallbackFont) Destroy(fallbackFont);
        }
    }
}
