using System;
using MomsComing;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Home
{
    /// <summary>왼쪽 아래의 조작키 목록. 처음에 잠깐 펼쳐 두었다가 접고, Tab으로 다시 여닫는다.</summary>
    [Serializable]
    public sealed class ControlsGuide
    {
        [Min(0f), Tooltip("플레이를 시작할 때 목록을 펼쳐 두는 시간(초).")]
        public float openingSeconds = 10f;

        static readonly (string key, string action)[] Rows =
        {
            ("WASD", "걷기"), ("Shift", "뛰기"), ("Ctrl", "살금살금"), ("Space", "점프"), ("E", "상호작용"),
            ("F9", "엄마 긴급 호출"), ("ESC", "메뉴")
        };
        const float Margin = 40f, Size = 28f, RowHeight = 50f;

        float closeAt = -1f;
        public bool IsOpen { get; private set; }

        /// <summary>플레이어가 움직일 수 있는 동안 매 프레임 부른다.</summary>
        internal void Tick()
        {
            if (closeAt < 0f)
            {
                closeAt = Time.time + openingSeconds;
                IsOpen = openingSeconds > 0f;
            }
            if (Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame) Toggle();
            else if (IsOpen && Time.time >= closeAt) IsOpen = false;
        }

        // 직접 펼친 목록은 다시 누를 때까지 닫지 않는다.
        internal void Toggle()
        {
            IsOpen = !IsOpen;
            closeAt = float.PositiveInfinity;
        }

        internal void Draw(float height)
        {
            if (closeAt < 0f) return;
            if (!IsOpen)
            {
                var pill = new Rect(Margin, height - Margin - 50f, 0f, 50f);
                float cap = GameUI.KeyCapWidth("Tab", 24f);
                pill.width = cap + GameUI.Width("조작키", 24f) + 50f;
                GameUI.Panel(pill, 25f, 3f);
                GameUI.KeyCap(pill.x + 18f, pill.center.y, "Tab", 24f);
                GameUI.Label(new Rect(pill.x + cap + 28f, pill.y, pill.width, pill.height), "조작키", 24f, GameUI.Cream, TextAnchor.MiddleLeft);
                return;
            }
            // 위에는 키 목록, 맨 아래에는 접는 키를 둔다.
            float tall = (Rows.Length + 1) * RowHeight + 40f;
            float wide = Mathf.Max(310f, 176f + GameUI.Width("엄마 긴급 호출", Size));
            var card = new Rect(Margin, height - Margin - tall, wide, tall);
            GameUI.Panel(card, 30f, 4f);
            for (int i = 0; i < Rows.Length; i++) Row(card, i, Rows[i].key, Rows[i].action, GameUI.Cream);
            Row(card, Rows.Length, "Tab", "접기", GameUI.Faded(GameUI.Cream));
        }

        static void Row(Rect card, int index, string key, string action, Color color)
        {
            float middle = card.y + 20f + RowHeight * (index + .5f);
            GameUI.KeyCap(card.x + 24f, middle, key, Size);
            GameUI.Label(new Rect(card.x + 150f, middle - RowHeight * .5f, card.width - 160f, RowHeight), action, Size, color, TextAnchor.MiddleLeft);
        }
    }
}
