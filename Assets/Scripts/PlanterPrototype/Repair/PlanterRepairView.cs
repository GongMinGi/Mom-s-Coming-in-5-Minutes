using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Repair progress, controls and failure feedback. The panel never intercepts shard clicks.</summary>
    public sealed class PlanterRepairView : MonoBehaviour
    {
        [SerializeField] private GameObject repairPanel;
        [SerializeField] private TMP_Text pieceCountText, resultText;
        [SerializeField] private TMP_Text instructionsText, glueText;
        private Image resultFrame;

        public bool IsReady => repairPanel && pieceCountText && resultText;

        private void Awake()
        {
            if (repairPanel) repairPanel.SetActive(false);
            if (IsReady) ApplyStyle();
        }

        /// <summary>씬마다 저장된 수리 화면을 메뉴와 같은 판과 글꼴로 바꾼다.</summary>
        private void ApplyStyle()
        {
            // 판을 새로 끼우는 동안 자식 순서가 바뀌므로 목록을 먼저 떠 둔다.
            var children = new Transform[repairPanel.transform.childCount];
            for (int i = 0; i < children.Length; i++) children[i] = repairPanel.transform.GetChild(i);
            foreach (Transform child in children)
            {
                if (child.TryGetComponent<Image>(out var bar)) bar.enabled = false;
                else if (child.name == "LeftTitle") Frame(child, new Vector2(.26f, 1f), new Vector2(0f, -30f), new Vector2(330f, 84f), 46f);
                else if (child.name == "RightTitle") Frame(child, new Vector2(.74f, 1f), new Vector2(0f, -30f), new Vector2(330f, 84f), 46f);
            }
            Frame(pieceCountText.transform, Vector2.zero, new Vector2(40f, 34f), new Vector2(390f, 124f), 42f);
            if (glueText) Frame(glueText.transform, Vector2.right, new Vector2(-40f, 34f), new Vector2(300f, 124f), 42f);
            if (instructionsText)
            {
                Frame(instructionsText.transform, new Vector2(.5f, 0f), new Vector2(0f, 34f), new Vector2(860f, 124f), 34f);
                instructionsText.text = GameUI.Keys("조각을 [클릭]해 왼쪽 윤곽으로 [드래그]\n[오른쪽 드래그] 화분 회전      [ESC] 취소");
            }
            resultFrame = Frame(resultText.transform, new Vector2(.5f, .5f), Vector2.zero, new Vector2(760f, 200f), 64f);
        }

        private static Image Frame(Transform text, Vector2 anchor, Vector2 position, Vector2 size, float fontSize)
        {
            Image frame = GameUI.Frame(text.name + " frame", text.parent);
            GameUI.Place(frame.rectTransform, anchor, position, size);
            text.SetParent(frame.transform, false);
            GameUI.Fill((RectTransform)text, 24f, 8f);
            GameUI.Write(text.GetComponent<TMP_Text>(), fontSize);
            return frame;
        }

        public void Show()
        {
            if (repairPanel) repairPanel.SetActive(true);
            ShowResult(string.Empty);
        }

        public void Hide()
        {
            if (repairPanel) repairPanel.SetActive(false);
        }

        public void UpdatePieceCount(int current, int total) => UpdatePieceCount(current, total, total);

        public void UpdatePieceCount(int current, int collected, int required)
        {
            if (pieceCountText) pieceCountText.text = $"조립 <color=#FFBA24>{current}</color> / {collected}\n<size=75%>모은 조각 {collected} / 전체 {required}</size>";
        }

        public void UpdateGlue(bool available)
        {
            if (!glueText) return;
            glueText.text = available ? "본드 보유" : "본드 없음";
            glueText.color = available ? GameUI.Gold : GameUI.Coral;
        }

        public void ShowResult(string message)
        {
            if (resultText) resultText.text = message;
            if (resultFrame) resultFrame.gameObject.SetActive(!string.IsNullOrEmpty(message));
        }
    }
}
