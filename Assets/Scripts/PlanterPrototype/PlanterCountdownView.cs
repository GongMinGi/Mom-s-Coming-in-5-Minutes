using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Phase = MomsComing.PlanterPrototype.PlanterCountdown.Phase;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Drawn in the same immediate-mode overlay as the interaction prompts.</summary>
    internal sealed class PlanterCountdownView : IDisposable
    {
        private static readonly Color Ink = new Color32(26, 45, 47, 255);
        private static readonly Color Paper = new Color32(255, 250, 232, 255);
        private static readonly Color Mint = new Color32(154, 231, 195, 255);
        private static readonly Color Amber = new Color32(255, 193, 100, 255);
        private static readonly Color Shadow = new Color32(13, 24, 30, 95);
        private readonly Font font;
        private readonly AudioSource sound;
        private readonly AudioClip bell;
        private GUIStyle label;
        private int lastSecond = -1;
        private string digits;

        public PlanterCountdownView(GameObject owner)
        {
            font = Font.CreateDynamicFontFromOSFont(new[] {
                "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "Arial"
            }, 32);
            sound = owner.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.spatialBlend = 0f;
            bell = CreateBell();
        }

        private static AudioClip CreateBell()
        {
            const int rate = 44100;
            var samples = new float[rate * 3 / 4];
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)rate;
                samples[i] = Note(t, 784f) + Note(t - 0.13f, 1046.5f);
            }
            var clip = AudioClip.Create("Message chime", samples.Length, 1, rate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float Note(float t, float frequency)
        {
            if (t < 0) return 0;
            float a = 2f * Mathf.PI * frequency * t;
            float envelope = Mathf.Min(1f, t * 160f) * Mathf.Exp(-10f * t);
            return 0.28f * envelope * (Mathf.Sin(a) + 0.18f * Mathf.Sin(a * 2f));
        }

        public void Notify() => sound.PlayOneShot(bell);

        public void StopNotification()
        {
            if (sound != null) sound.Stop();
        }

        public void Dispose()
        {
            if (sound != null) Object.Destroy(sound);
            Object.Destroy(bell);
            Object.Destroy(font);
        }

        public void Draw(PlanterCountdown clock)
        {
            if (clock.Current == Phase.Waiting || Event.current.type != EventType.Repaint) return;
            label ??= new GUIStyle(GUI.skin.label) { font = font, padding = new RectOffset(), richText = false };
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
                    float y = height - 128f + 18f * (1f - appear);
                    Box(-333, y + 5, 666, 78, Shadow, 22);
                    Box(-333, y, 666, 78, Ink, 22);
                    Box(-310, y + 23, 6, 32, Amber, 3);
                    Text(clock.reaction, -294, y, 602, 76, 26, Paper);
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
                Box(x, 20, 188, 36, Ink, 18);
                Text("DEV  ·  F8  건너뛰기", x, 20, 188, 36, 16, Mint);
            }
#endif
            GUI.color = tint;
            GUI.matrix = previous;
        }

        private void DrawPhone(float center, string message)
        {
            float y = center - 283;
            Box(-184, y + 9, 368, 570, Shadow, 48);
            Box(-184, y + 103, 6, 46, Ink, 3);
            Box(-184, y + 157, 6, 46, Ink, 3);
            Box(178, y + 132, 6, 69, Ink, 3);
            Box(-181, y, 362, 566, Ink, 47);
            Box(-169, y + 12, 338, 542, new Color32(62, 126, 122, 255), 36);
            Box(-46, y + 22, 92, 21, Ink, 11);
            Box(24, y + 28, 9, 9, new Color32(67, 88, 94, 255), 5);
            for (int i = 0; i < 4; i++)
                Box(-137 + i * 5, y + 38 - i * 3, 3, 4 + i * 3, Paper, 1);
            Box(115, y + 30, 21, 11, Paper, 3);
            Box(137, y + 33, 3, 5, Paper, 1);

            // A small flower portrait and one incoming message.
            Box(-43, y + 95, 86, 86, Mint, 43);
            for (int i = 0; i < 6; i++)
            {
                float angle = i * Mathf.PI / 3f;
                Box(17 * Mathf.Cos(angle) - 13, y + 125 + 17 * Mathf.Sin(angle), 26, 26, Paper, 13);
            }
            Box(-12, y + 126, 24, 24, Amber, 12);
            Text("엄마", -100, y + 187, 200, 45, 29, Paper);
            Box(-151, y + 257, 302, 148, Shadow, 24);
            Box(-151, y + 251, 302, 148, Paper, 24);
            Box(-129, y + 273, 22, 17, new Color32(46, 136, 108, 255), 6);
            Box(-125, y + 285, 5, 8, new Color32(46, 136, 108, 255), 2);
            Text("메시지", -99, y + 264, 60, 33, 15, Ink, TextAnchor.MiddleLeft);
            Text("지금", 73, y + 264, 56, 33, 15, Ink, TextAnchor.MiddleRight);
            Text(message, -129, y + 298, 258, 84, 23, Ink, TextAnchor.MiddleLeft);
            Box(-57, y + 531, 114, 5, Paper, 3);
        }

        private void DrawTimer(int seconds, float y, float s)
        {
            if (lastSecond != seconds)
            {
                lastSecond = seconds;
                digits = $"{seconds / 60:00}:{seconds % 60:00}";
            }
            Box(-81*s, y - 24*s, 162*s, 56*s, Shadow, 28*s);
            Box(-81*s, y - 28*s, 162*s, 56*s, Ink, 28*s);
            Box(-62*s, y - 13*s, 26*s, 26*s, Amber, 13*s);
            Box(-59*s, y - 10*s, 20*s, 20*s, Ink, 10*s);
            Box(-50.5f*s, y - 7*s, 3*s, 9*s, Amber, s);
            Box(-50.5f*s, y - s, 8*s, 3*s, Amber, s);
            Text(digits, -33*s, y - 29*s, 103*s, 56*s, Mathf.RoundToInt(32*s), Paper);
        }

        private static float Ease(float t) => Mathf.SmoothStep(0f, 1f, t);
        private static void Fade(float alpha) => GUI.color = new Color(1f, 1f, 1f, alpha);

        private static void Box(float x, float y, float w, float h, Color color, float radius = 0f)
        {
            GUI.DrawTexture(new Rect(x, y, w, h), Texture2D.whiteTexture, ScaleMode.StretchToFill,
                true, 0f, color * GUI.color, 0f, radius);
        }

        private void Text(string text, float x, float y, float w, float h, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleCenter)
        {
            label.fontStyle = FontStyle.Bold;
            label.normal.textColor = color;
            label.fontSize = size;
            label.alignment = anchor;
            label.wordWrap = anchor == TextAnchor.MiddleLeft;
            GUI.Label(new Rect(x, y, w, h), text, label);
        }
    }
}
