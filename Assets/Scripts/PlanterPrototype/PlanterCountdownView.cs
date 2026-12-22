using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Phase = MomsComing.PlanterPrototype.PlanterCountdown.Phase;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Drawn in the same immediate-mode overlay as the interaction prompts.</summary>
    internal sealed class PlanterCountdownView : IDisposable
    {
        private const int LastMinute = 60;
        private static readonly Color Ink = GameUI.Night;
        private static readonly Color Paper = GameUI.Cream;
        private static readonly Color Amber = GameUI.Gold;
        private static readonly Color Shadow = GameUI.Dim;
        private readonly AudioSource sound;
        private int lastSecond = -1;
        private string digits;

        public PlanterCountdownView(GameObject owner)
        {
            sound = owner.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0f;
        }

        public void Notify()
        {
            if (SoundManager.Instance.TryGet(Cue.Phone, out var entry))
                sound.PlayOneShot(entry.clip, entry.volume * SoundManager.Instance.EffectsLevel);
        }

        public void StopNotification()
        {
            if (sound != null) sound.Stop();
        }

        public void Dispose()
        {
            if (sound != null) Object.Destroy(sound);
        }

        public void Draw(PlanterCountdown clock)
        {
            if (clock.Current == Phase.Waiting || Event.current.type != EventType.Repaint) return;
            Matrix4x4 previous = GUI.matrix;
            Color tint = GUI.color;
            float scale = Mathf.Min(Screen.width / 900f, Screen.height / 720f);
            if (scale <= 0f) return;
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * 0.5f, 0f, 0f), Quaternion.identity, Vector3.one * scale);
            float p = clock.Progress;
            switch (clock.Current)
            {
                case Phase.Reaction:
                    float appear = Ease(p / 0.1f);
                    Fade(appear * (1f - Ease((p - 0.9f) / 0.1f)));
                    GameUI.Speech(0, height - 50f + 18f * (1f - appear), 760, "아이", clock.reaction, 30);
                    break;
                case Phase.Message:
                    float rise = Ease(p / 0.13f);
                    Fade(rise);
                    Box(-width / 2, 0, width, height, Shadow);
                    DrawPhone(height * 0.5f + (1f - rise) * (height * 0.5f + 300), clock.message);
                    break;
                case Phase.Reveal:
                    float exit = Ease(p / 0.42f);
                    if (exit < 1f)
                    {
                        Fade(1f - exit);
                        Box(-width / 2, 0, width, height, Shadow);
                        DrawPhone(height * 0.5f + exit * (height * 0.5f + 300), clock.message);
                    }
                    float pop = Ease((p - 0.14f) / 0.36f);
                    Fade(pop);
                    DrawTimer(clock.Remaining, height * 0.5f, Mathf.Lerp(1.5f, 2.65f, pop));
                    break;
                default:
                    float dock = Ease(p);
                    DrawTimer(clock.Remaining, Mathf.Lerp(height * 0.5f, 49, dock), Mathf.Lerp(2.65f, 1f, dock));
                    break;
            }
#if (UNITY_EDITOR || DEBUG) && ENABLE_INPUT_SYSTEM
            if (clock.InIntro && (Application.isEditor || Debug.isDebugBuild))
            {
                GUI.color = Color.white;
                float x = width * 0.5f - 208f;
                GameUI.KeyHint(x + 94, 20, "[F8] 건너뛰기", 17);
            }
#endif
            GUI.color = tint;
            GUI.matrix = previous;
        }

        private void DrawPhone(float center, string message)
        {
            float y = center - 283;
            Box(-184, y + 9, 368, 570, Shadow, 48);
            Box(-187, y + 103, 9, 46, Amber, 4);
            Box(-187, y + 157, 9, 46, Amber, 4);
            Box(178, y + 132, 9, 69, Amber, 4);
            Box(-184, y - 3, 368, 572, Amber, 50);
            Box(-180, y + 1, 360, 564, Ink, 46);
            Box(-169, y + 12, 338, 542, new Color32(116, 86, 138, 255), 36);
            Box(-46, y + 22, 92, 21, Ink, 11);
            Box(24, y + 28, 9, 9, new Color32(92, 72, 122, 255), 5);
            for (int i = 0; i < 4; i++)
                Box(-137 + i * 5, y + 38 - i * 3, 3, 4 + i * 3, Paper, 1);
            Box(115, y + 30, 21, 11, Paper, 3);
            Box(137, y + 33, 3, 5, Paper, 1);

            // A small flower portrait and one incoming message.
            Box(-47, y + 87, 94, 94, Amber, 47);
            Box(-43, y + 91, 86, 86, GameUI.Coral, 43);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI / 3f;
                Box(17 * Mathf.Cos(angle) - 13, y + 121 + 17 * Mathf.Sin(angle), 26, 26, Paper, 13);
            }
            Box(-12, y + 122, 24, 24, Amber, 12);
            Text("엄마", -100, y + 185, 200, 48, 36, Paper);
            Box(-151, y + 257, 302, 148, Shadow, 24);
            Box(-151, y + 251, 302, 148, Paper, 24);
            Box(-131, y + 272, 24, 18, GameUI.Red, 6);
            Box(-126, y + 285, 5, 9, GameUI.Red, 2);
            Text("메시지", -99, y + 264, 80, 33, 20, Ink, TextAnchor.MiddleLeft);
            Text("지금", 69, y + 264, 60, 33, 20, Ink, TextAnchor.MiddleRight);
            Text(message, -129, y + 298, 258, 84, 30, Ink, TextAnchor.MiddleLeft);
            Box(-57, y + 531, 114, 5, Paper, 3);
        }

        private void DrawTimer(int seconds, float y, float s)
        {
            if (lastSecond != seconds)
            {
                lastSecond = seconds;
                digits = $"{seconds / 60:00}:{seconds % 60:00}";
            }
            // 마지막 1분은 메뉴의 강조색으로 바뀌고, 10초부터는 자명종이 떨린다.
            bool hurry = seconds <= LastMinute;
            GameUI.Panel(new Rect(-88 * s, y - 29 * s, 176 * s, 58 * s), 24 * s, 3.4f * s,
                hurry ? GameUI.Red : GameUI.Plum, hurry ? GameUI.Cream : GameUI.Gold);
            float swing = seconds <= 10 && seconds > 0 ? 9f * Mathf.Sin(Time.unscaledTime * 40f) : 0f;
            GameUI.AlarmClock(-55 * s, y, 18 * s, hurry ? GameUI.Night : GameUI.Red, swing);
            // 숫자마다 너비가 달라 초가 바뀔 때 흔들리지 않도록 자리를 고정한다.
            float x = -27 * s;
            foreach (char c in digits)
            {
                float w = (c == ':' ? 11 : 22) * s;
                Text(CharText(c), x, y - 29 * s, w, 57 * s, 41 * s, Paper);
                x += w;
            }
        }

        private static readonly string[] Digits = { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9", ":" };
        private static string CharText(char c) => Digits[c - '0'];

        private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);
        private static void Fade(float alpha) => GUI.color = new Color(1f, 1f, 1f, alpha);

        private static void Box(float x, float y, float w, float h, Color color, float radius = 0f) =>
            GameUI.Box(new Rect(x, y, w, h), color, radius);

        private static void Text(string text, float x, float y, float w, float h, float size, Color color,
            TextAnchor anchor = TextAnchor.MiddleCenter) =>
            GameUI.Label(new Rect(x, y, w, h), text, size, color, anchor, anchor == TextAnchor.MiddleLeft);
    }
}
