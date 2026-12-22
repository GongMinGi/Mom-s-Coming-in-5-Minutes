using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace MomsComing
{
    /// <summary>
    /// 메뉴 디자인(남보라 바탕, 노란 테두리, 크림색 이서윤체)을 인게임 화면에 똑같이 적용하는 공용 도구.
    /// IMGUI 좌표는 현재 GUI.matrix를 따르지만 글자는 실제 픽셀 크기로 그려 확대해도 흐려지지 않는다.
    /// </summary>
    public static class GameUI
    {
        public static readonly Color Plum = new Color32(48, 35, 72, 255);
        public static readonly Color Night = new Color32(31, 18, 49, 255);
        public static readonly Color Gold = new Color32(255, 186, 36, 255);
        public static readonly Color Cream = new Color32(255, 248, 221, 255);
        public static readonly Color Red = new Color32(238, 32, 40, 255);
        public static readonly Color DeepRed = new Color32(184, 14, 34, 255);
        public static readonly Color Coral = new Color32(255, 138, 112, 255);
        public static readonly Color Dim = new Color(.07f, .04f, .12f, .55f);

        private static readonly Regex KeyName = new Regex(@"\[([^\]]+)\]");
        private static readonly Dictionary<(int, Color, TextAnchor, bool), GUIStyle> Styles = new();
        private static GameUITheme theme;

        public static GameUITheme Theme => theme ? theme : theme = Resources.Load<GameUITheme>("GameUITheme");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Styles.Clear();
            theme = null;
            field = passwordField = null;
            chatFont = null;
        }

        /// <summary>1920 x 1080 기준 좌표를 현재 화면에 맞추는 배율.</summary>
        public static float Scale => Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);

        // ───────── IMGUI ─────────

        /// <summary>GUI.color의 투명도까지 반영하는 둥근 사각형.</summary>
        public static void Box(Rect rect, Color color, float radius = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color * GUI.color, 0f, radius);
        }

        /// <summary>메뉴 패널과 같은 판. 밝은 집 안에서도 떠 보이도록 옅은 그림자를 더한다.</summary>
        public static void Panel(Rect rect, float radius, float border = 4f) => Panel(rect, radius, border, Plum, Gold);

        public static void Panel(Rect rect, float radius, float border, Color fill, Color edge)
        {
            radius = Mathf.Min(radius, Mathf.Min(rect.width, rect.height) * .5f);
            Box(new Rect(rect.x, rect.y + border, rect.width, rect.height), new Color(Night.r, Night.g, Night.b, .35f), radius);
            // 반투명한 판에 테두리 색이 비치지 않도록 바탕과 테두리를 겹치지 않게 그린다.
            float inset = border * .5f;
            Box(new Rect(rect.x + inset, rect.y + inset, rect.width - inset * 2, rect.height - inset * 2), fill, Mathf.Max(0f, radius - inset));
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, edge * GUI.color, border, radius);
        }

        /// <summary>같은 크기와 색의 글자 모양. 그리는 도중 값이 바뀌지 않도록 조합마다 따로 보관한다.</summary>
        public static GUIStyle Style(int pixels, Color color, TextAnchor anchor, bool wrap)
        {
            var key = (pixels, color, anchor, wrap);
            if (Styles.TryGetValue(key, out var style)) return style;
            style = new GUIStyle
            {
                font = Theme ? Theme.font : null, fontSize = pixels, fontStyle = FontStyle.Bold, alignment = anchor,
                wordWrap = wrap, richText = false, clipping = TextClipping.Overflow
            };
            style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = color;
            style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = style.onFocused.textColor = color;
            return Styles[key] = style;
        }

        private static float MatrixScale => Mathf.Max(.01f, GUI.matrix.m00);

        private static Rect ToPixels(Rect rect)
        {
            Matrix4x4 m = GUI.matrix;
            return new Rect(rect.x * m.m00 + m.m03, rect.y * m.m11 + m.m13, rect.width * m.m00, rect.height * m.m11);
        }

        private static int Pixels(float size) => Mathf.Max(1, Mathf.RoundToInt(size * MatrixScale));

        public static void Label(Rect rect, string text, float size, Color color,
            TextAnchor anchor = TextAnchor.MiddleCenter, bool wrap = false)
        {
            if (Event.current.type != EventType.Repaint || string.IsNullOrEmpty(text)) return;
            GUIStyle style = Style(Pixels(size), color, anchor, wrap);
            Rect area = ToPixels(rect);
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.identity;
            GUI.Label(area, text, style);
            GUI.matrix = previous;
        }

        /// <summary>입력칸의 바탕은 부르는 쪽이 그리고, 여기서는 글자와 커서만 다룬다.</summary>
        public static string TextField(Rect rect, string text, int maxLength, float size, bool password = false,
            string preedit = "")
        {
            GUIStyle style = FieldStyle(Pixels(size), password);
            Rect area = ToPixels(rect);
            Matrix4x4 previous = GUI.matrix;
            Color cursor = GUI.skin.settings.cursorColor;
            GUI.skin.settings.cursorColor = Gold;
            GUI.matrix = Matrix4x4.identity;
            // IMGUI가 조합 중인 한글을 빠뜨리는 프레임에도 확정된 입력과 조합 문자를 함께 그린다.
            // 입력 처리와 선택 영역은 TextField가 계속 소유한다. 조합 문자는 전송할 문자열에 넣지 않는다.
            bool preview = !password && preedit.Length != 0 && Event.current.type == EventType.Repaint
                && GUIUtility.keyboardControl != 0;
            var color = GUI.color;
            if (preview) GUI.color = Color.clear;
            text = password ? GUI.PasswordField(area, text, '●', maxLength, style) : GUI.TextField(area, text, maxLength, style);
            GUI.color = color;
            if (preview)
            {
                var editor = (TextEditor)GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl);
                DrawComposition(area, style, text, preedit, editor);
            }
            GUI.matrix = previous;
            GUI.skin.settings.cursorColor = cursor;
            return text;
        }

        private static string CompositionPreview(string text, string preedit, int cursor, int anchor, out int start)
        {
            start = Mathf.Clamp(Mathf.Min(cursor, anchor), 0, text.Length);
            int end = Mathf.Clamp(Mathf.Max(cursor, anchor), start, text.Length);
            return text.Substring(0, start) + preedit + text.Substring(end);
        }

        private static void DrawComposition(Rect area, GUIStyle style, string text, string preedit, TextEditor editor)
        {
            string visible = CompositionPreview(text, preedit, editor.cursorIndex, editor.selectIndex, out int start);
            var content = new GUIContent(visible);
            if (style.font && style.font.dynamic)
                style.font.RequestCharactersInTexture(visible, style.fontSize, style.fontStyle);
            float x = style.CalcSize(new GUIContent(visible.Substring(0, start))).x;
            float caret = style.CalcSize(new GUIContent(visible.Substring(0, start + preedit.Length))).x;
            float scroll = Mathf.Clamp(editor.scrollOffset.x, Mathf.Max(0, caret + 3 - area.width), x);
            GUI.BeginClip(area);
            style.Draw(new Rect(-scroll, 0, Mathf.Max(area.width, style.CalcSize(content).x + 3), area.height),
                content, false, false, false, false);
            float top = (area.height - style.fontSize) * .5f;
            Box(new Rect(x - scroll, top + style.fontSize, caret - x, 2), Gold);
            Box(new Rect(caret - scroll, top, 2, style.fontSize), Gold);
            GUI.EndClip();
        }

        private static GUIStyle field, passwordField;
        private static Font chatFont;
        private static GUIStyle FieldStyle(int pixels, bool password)
        {
            var cached = password ? passwordField : field;
            if (cached != null && cached.fontSize == pixels && cached.font) return cached;
            var style = new GUIStyle(Style(pixels, Cream, TextAnchor.MiddleLeft, false)) { clipping = TextClipping.Clip };
            if (password) return passwordField = style;

            // 이서윤체는 한글 2,350자만 윤곽이 있고 나머지도 빈 글리프로 등록돼 자동 대체가 안 된다.
            if (!chatFont)
                chatFont = Font.CreateDynamicFontFromOSFont(new[] {
                    "Malgun Gothic", "맑은 고딕", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "NanumGothic"
                }, 32);
            if (chatFont)
            {
                style.font = chatFont;
                style.fontStyle = FontStyle.Normal;
            }
            return field = style;
        }

        public static float Width(string text, float size) =>
            Style(Pixels(size), Color.white, TextAnchor.MiddleLeft, false).CalcSize(new GUIContent(text)).x / MatrixScale;

        public static float Height(string text, float size, float width) =>
            Style(Pixels(size), Color.white, TextAnchor.MiddleLeft, true)
                .CalcHeight(new GUIContent(text), width * MatrixScale) / MatrixScale;

        /// <summary>메뉴 버튼과 같은 색으로 평상시, 가리킴, 누름을 보여 준다.</summary>
        public static bool Button(Rect rect, string text, float size, bool enabled = true, float radius = 30f)
        {
            bool wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && enabled;
            bool clicked = GUI.Button(rect, GUIContent.none, GUIStyle.none);
            bool hover = GUI.enabled && rect.Contains(Event.current.mousePosition);
            bool pressed = hover && GUIUtility.hotControl != 0;
            Panel(rect, radius, 4f, pressed ? DeepRed : hover ? Red : Plum, !GUI.enabled ? Faded(Gold) : hover ? Cream : Gold);
            Label(rect, text, size, GUI.enabled ? Cream : Faded(Cream));
            GUI.enabled = wasEnabled;
            return clicked;
        }

        /// <summary>지금은 쓸 수 없는 것을 나타내는, 바탕색에 가까운 색.</summary>
        public static Color Faded(Color color) => Color.Lerp(Plum, color, .45f);

        /// <summary>
        /// "[E] 열기"처럼 대괄호로 쓴 키를 노란 키캡으로 바꿔 알약 모양 안내로 그린다. 그린 영역을 돌려준다.
        /// </summary>
        public static Rect KeyHint(float centerX, float top, string text, float size, bool highlight = false)
        {
            const float gap = 10f;
            float height = size * 1.9f, padding = size * .8f;
            float width = padding * 2 - gap;
            foreach (var (part, key, apart) in Parts(text))
                width += (apart ? size * .6f : 0f) + (key ? KeyCapWidth(part, size) : Width(part, size)) + gap;
            var area = new Rect(centerX - width * .5f, top, width, height);
            if (Event.current.type != EventType.Repaint) return area;

            Panel(area, height * .5f, 3f, highlight ? Red : new Color(Plum.r, Plum.g, Plum.b, .94f), highlight ? Cream : Gold);
            float x = area.x + padding;
            foreach (var (part, key, apart) in Parts(text))
            {
                if (apart) x += size * .6f;
                float w = key ? KeyCapWidth(part, size) : Width(part, size);
                if (key) KeyCap(x, area.center.y, part, size, highlight);
                else Label(new Rect(x, area.y, w, height), part, size, Cream, TextAnchor.MiddleLeft);
                x += w + gap;
            }
            return area;
        }

        public static float KeyCapWidth(string key, float size) => Mathf.Max(size * 1.35f, Width(key, size * .85f) + size * .7f);

        /// <summary>노란 키캡 하나를 왼쪽 끝과 세로 가운데를 맞춰 그린다.</summary>
        public static void KeyCap(float left, float centerY, string key, float size, bool highlight = false)
        {
            float cap = size * 1.35f;
            var face = new Rect(left, centerY - cap * .5f - 1f, KeyCapWidth(key, size), cap);
            Box(new Rect(face.x, face.y + 3f, face.width, face.height), highlight ? DeepRed : new Color32(190, 120, 14, 255), 8f);
            Box(face, highlight ? Cream : Gold, 8f);
            Label(face, key, size * .85f, Night);
        }

        private static readonly Dictionary<string, (string text, bool key, bool apart)[]> PartCache = new();

        // apart는 원래 문구에서 두 칸 이상 띄운 곳, 즉 서로 다른 안내가 시작되는 자리다.
        private static (string text, bool key, bool apart)[] Parts(string text)
        {
            if (PartCache.TryGetValue(text, out var found)) return found;
            var parts = new List<(string, bool, bool)>();
            int from = 0;
            foreach (Match match in KeyName.Matches(text))
            {
                Add(text.Substring(from, match.Index - from));
                parts.Add((match.Groups[1].Value, true, text.Substring(0, match.Index).EndsWith("  ")));
                from = match.Index + match.Length;
            }
            Add(text.Substring(from));
            // 남은 시간처럼 계속 바뀌는 문구가 쌓이지 않게 한다.
            if (PartCache.Count > 256) PartCache.Clear();
            return PartCache[text] = parts.ToArray();

            void Add(string part)
            {
                part = part.Trim();
                if (part.Length > 0) parts.Add((part, false, false));
            }
        }

        /// <summary>말하는 사람의 이름표가 달린 대사 상자. 아래쪽 위치를 고정하고 줄 수에 맞춰 위로 늘어난다.</summary>
        public static Rect Speech(float centerX, float bottom, float maxWidth, string speaker, string text, float size)
        {
            float side = size * 1.1f;
            float inner = Mathf.Min(maxWidth - side * 2, Width(text, size) + 4f);
            bool named = !string.IsNullOrEmpty(speaker);
            // 마지막 줄에 한두 글자만 남지 않도록 줄 수가 늘지 않는 선까지 폭을 줄인다.
            float lines = Height(text, size, inner);
            if (lines > size * 1.6f)
            {
                float narrow = inner * .5f, wide = inner;
                for (int i = 0; i < 6; i++)
                {
                    float middle = (narrow + wide) * .5f;
                    if (Height(text, size, middle) > lines + 1f) narrow = middle;
                    else wide = middle;
                }
                inner = wide;
            }
            float height = Height(text, size, inner) + size * (named ? 1.15f : .8f);
            float width = Mathf.Max(inner + side * 2, named ? size * 8f : 0f);
            var area = new Rect(centerX - width * .5f, bottom - height, width, height);
            if (Event.current.type != EventType.Repaint) return area;

            Panel(area, size * .85f, 4f, new Color(Plum.r, Plum.g, Plum.b, .93f), Gold);
            Label(new Rect(area.x + side, area.y + (named ? size * .3f : 0f), area.width - side * 2, area.height - (named ? size * .3f : 0f)),
                text, size, Cream, TextAnchor.MiddleCenter, true);
            if (named)
            {
                float tag = size * .8f;
                var name = new Rect(area.x + size * .9f, area.y - tag * .85f, Width(speaker, tag) + tag * 1.5f, tag * 1.6f);
                Box(name, Gold, name.height * .5f);
                Label(name, speaker, tag, Night);
            }
            return area;
        }

        /// <summary>타이틀 로고의 빨간 자명종.</summary>
        public static void AlarmClock(float x, float y, float r, Color body, float swing = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = previous * Matrix4x4.TRS(new Vector3(x, y), Quaternion.Euler(0, 0, swing), Vector3.one);
            for (int side = -1; side <= 1; side += 2)
            {
                Box(new Rect(side * r * .72f - r * .36f, -r * 1.22f, r * .72f, r * .72f), Gold, r * .36f);
                Box(new Rect(side * r * .62f - r * .13f, r * .72f, r * .26f, r * .42f), body, r * .13f);
            }
            Box(new Rect(-r, -r, r * 2, r * 2), body, r);
            Box(new Rect(-r * .74f, -r * .74f, r * 1.48f, r * 1.48f), Cream, r * .74f);
            Matrix4x4 center = GUI.matrix;
            // 정각 5분 전을 가리킨다.
            GUI.matrix = center * Matrix4x4.Rotate(Quaternion.Euler(0, 0, -30));
            Box(new Rect(-r * .07f, -r * .58f, r * .14f, r * .6f), Night, r * .07f);
            GUI.matrix = center * Matrix4x4.Rotate(Quaternion.Euler(0, 0, 90));
            Box(new Rect(-r * .08f, -r * .42f, r * .16f, r * .44f), Night, r * .08f);
            GUI.matrix = center;
            Box(new Rect(-r * .12f, -r * .12f, r * .24f, r * .24f), Red, r * .12f);
            GUI.matrix = previous;
        }

        // ───────── 캔버스 ─────────

        /// <summary>메뉴 그림을 그대로 쓰는 판. detail이 클수록 모서리와 테두리가 얇아진다.</summary>
        public static Image Frame(string name, Transform parent, float detail = 1.6f)
        {
            Image image = Picture(name, parent, Theme ? Theme.panel : null);
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = detail;
            if (!image.sprite) image.color = Plum;
            return image;
        }

        public static Image Picture(string name, Transform parent, Sprite sprite)
        {
            var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
            image.gameObject.layer = parent.gameObject.layer;
            image.transform.SetParent(parent, false);
            image.sprite = sprite;
            image.raycastTarget = false;
            return image;
        }

        public static void Place(RectTransform rect, Vector2 anchor, Vector2 position, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        public static void Fill(RectTransform rect, float horizontal = 0f, float vertical = 0f)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(horizontal, vertical);
            rect.offsetMax = new Vector2(-horizontal, -vertical);
        }

        public static void Write(TMP_Text text, float size, TextAlignmentOptions alignment = TextAlignmentOptions.Center)
        {
            if (Theme && Theme.textFont) text.font = Theme.textFont;
            text.fontSize = size;
            text.fontStyle = FontStyles.Bold;
            text.color = Cream;
            text.alignment = alignment;
            text.raycastTarget = false;
        }

        /// <summary>조작 안내에서 "[ESC]"처럼 쓴 키를 노란 글자로 강조한다.</summary>
        public static string Keys(string text) => KeyName.Replace(text, "<color=#FFBA24>$1</color>");
    }
}
