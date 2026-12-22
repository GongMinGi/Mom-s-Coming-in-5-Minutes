using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
#endif

namespace MomsComing.MomAI
{
    /// <summary>
    /// House scene dialogue presentation. Reuses the test scene's authoritative conversation and AI
    /// protocol for the suspicion meter, cinematic subtitles and chat input.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class MomCinematicDialogueView : MonoBehaviour
    {
        [Header("AI (same protocol as MomConversationTest)")]
        [SerializeField] private string model = "gpt-6.2-sol";
        [SerializeField] private string reasoningEffort = "low";
        [SerializeField, Min(1f)] private float timeoutSeconds = 25f;
        [SerializeField, Min(200)] private int maxOutputTokens = 1200;
        [SerializeField] private MomRules rules = new MomRules();

        private static readonly Color Ink = new Color32(26, 45, 47, 255);
        private static readonly Color Paper = new Color32(255, 250, 232, 255);
        private static readonly Color Mint = new Color32(154, 231, 195, 255);
        private static readonly Color Amber = new Color32(255, 193, 100, 255);
        private const string ChatControl = "MomCinematicChat";
        private const string KeyControl = "MomCinematicApiKey";

        private readonly MomAIClient client = new MomAIClient();
        private readonly Queue<string> subtitles = new Queue<string>();
        private MomConversation conversation;
        private MomHouseState house;
        private MomActionDirector director;
        private Question gesturedQuestion;
        private bool finishPlayed;
        private int initialSuspicion;
        private int generation;
        private int lastQueuedLog;
        private string apiKey = "";
        private string keyDraft = "";
        private string draft = "";
        private string subtitle = "";
        private string status = "";
        private string keyError = "";
        private string failedText;
        private float subtitleUntil;
        private bool keyPrompt;
        private bool apiReady;
        private bool active;
        private bool arrivalPresentation;
        private bool beginRequested;
        private bool submitKey;
        private bool changeKey;
        private bool retry;
        private string pendingText;
        private bool focusChat;
        private bool focusKey;
        private bool endingReported;
        private Font font;
        private GUIStyle label, small, title, subtitleStyle, subtitleShadowStyle, field, button;
        private readonly SuspicionBar suspicionBar = new SuspicionBar();
#if ENABLE_LEGACY_INPUT_MANAGER
        private bool ownsImeMode;
        private IMECompositionMode previousImeMode;
#elif ENABLE_INPUT_SYSTEM
        private bool ownsImeMode;
        private bool previousImeSelected;
#endif
#if ENABLE_INPUT_SYSTEM
        private Keyboard imeKeyboard;
        private string composition = "";
#endif
#if UNITY_EDITOR
        private bool previewWithoutNetwork;
#endif

        public bool HasApiKey => apiReady;
        public bool IsLoading => client.Busy;
        public bool IsKeyPromptVisible => keyPrompt;
        public bool BlocksGameplay => keyPrompt || active || arrivalPresentation;
        public bool IsConversationActive => active;
        public MomConversation Conversation => conversation;
        public string CurrentSubtitle => subtitle;
        public event Action<Ending> ConversationEnded;

        private void Awake()
        {
            font = Font.CreateDynamicFontFromOSFont(new[] {
                "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR", "Arial"
            }, 32);
        }

        /// <summary>Set the immutable arrival snapshot. Calling this does not start or reload the AI.</summary>
        public void Configure(MomHouseState snapshot, int suspicion)
        {
            if (active) throw new InvalidOperationException("The conversation has already started.");
            house = JsonUtility.FromJson<MomHouseState>(JsonUtility.ToJson(snapshot ?? new MomHouseState()));
            initialSuspicion = Mathf.Max(0, suspicion);
        }

        /// <summary>
        /// 엄마 캐릭터의 행동 재생기. 대화 시작 전에 넣으면 엄마가 확인 방문과 루틴을 직접 걸어가서 한다.
        /// 넣지 않으면 확인 결과가 바로 반영된다.
        /// </summary>
        public void SetDirector(MomActionDirector momDirector)
        {
            if (active) throw new InvalidOperationException("The conversation has already started.");
            director = momDirector;
        }

        /// <summary>Ask for a runtime-only key. No key is serialized, saved, or written to the log.</summary>
        public void ShowApiKeyPrompt()
        {
            if (apiReady) return;
            keyPrompt = true;
            focusKey = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        /// <summary>Called after Mom has opened the entrance and walked inside.</summary>
        public void BeginConversation()
        {
            if (active || beginRequested) return;
            beginRequested = true;
            if (apiReady) StartConversation();
            else ShowApiKeyPrompt();
        }

        /// <summary>Short arrival cues can use the same subtitle treatment before chatting begins.</summary>
        public void SetSubtitle(string text)
        {
            arrivalPresentation = !string.IsNullOrEmpty(text);
            subtitle = text ?? "";
        }

#if UNITY_EDITOR
        /// <summary>Editor smoke-test seam. The production entry point always requires a loaded AI.</summary>
        public void BeginPreviewForTesting()
        {
            if (active) return;
            client.Cancel();
            previewWithoutNetwork = true;
            apiReady = true;
            keyPrompt = false;
            StartConversation();
        }
#endif

        private void OnDisable()
        {
            RestoreImeMode();
            generation++;
            client.Cancel();
            apiKey = keyDraft = "";
            apiReady = false;
#if ENABLE_INPUT_SYSTEM
            UnbindKeyboard();
#endif
        }

        private void OnDestroy()
        {
            RestoreImeMode();
            client.Cancel();
            if (font != null) Destroy(font);
        }

        private void StartConversation()
        {
            generation++;
            var ruleCopy = JsonUtility.FromJson<MomRules>(JsonUtility.ToJson(rules));
            conversation = new MomConversation(house ?? new MomHouseState(), ruleCopy)
            {
                WaitForVisits = director != null,
                GreetedAtDoor = director != null
            };
            conversation.Suspicion.SetInitialSuspicion(initialSuspicion);
            active = true;
            arrivalPresentation = false;
            beginRequested = false;
            keyPrompt = false;
            endingReported = false;
            finishPlayed = false;
            gesturedQuestion = null;
            subtitles.Clear();
            lastQueuedLog = 0;
            draft = status = subtitle = "";
            failedText = null;
            conversation.Start();
            suspicionBar.Reset(conversation.Suspicion);
            RewriteAndPresent(0);
            focusChat = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void Update()
        {
            if (AudioListener.pause) return;
#if ENABLE_INPUT_SYSTEM
            if (imeKeyboard != Keyboard.current)
            {
                UnbindKeyboard();
                imeKeyboard = Keyboard.current;
                if (imeKeyboard != null)
                {
                    imeKeyboard.onIMECompositionChange += OnComposition;
                    imeKeyboard.onTextInput += OnCommittedCharacter;
                }
            }
#endif
            if (changeKey)
            {
                changeKey = false;
                apiReady = false;
                apiKey = keyDraft = "";
                keyError = "";
                ShowApiKeyPrompt();
            }
            if (submitKey && !client.Busy)
            {
                submitKey = false;
                LoadAI();
            }
            if (beginRequested && apiReady && !active) StartConversation();

            if (!active) return;
            if (!keyPrompt) suspicionBar.Tick(conversation.Suspicion, Time.unscaledDeltaTime);

            if (subtitles.Count > 0 && Time.unscaledTime >= subtitleUntil)
            {
                subtitle = subtitles.Dequeue();
                subtitleUntil = Time.unscaledTime + Mathf.Clamp(subtitle.Length * 0.065f, 2.2f, 6.5f);
            }

            DirectMom();

            if (retry && !client.Busy && CanSend)
            {
                retry = false;
                if (!string.IsNullOrEmpty(failedText)) SendToAI(failedText);
            }
            if (pendingText != null && CanSend)
            {
                string text = pendingText;
                pendingText = null;
                SendToAI(text);
            }

            if (!endingReported && conversation.Ending != Ending.None && !client.Busy
                && (!director || (finishPlayed && !director.Busy))
                && subtitles.Count == 0 && Time.unscaledTime >= subtitleUntil)
            {
                endingReported = true;
                ConversationEnded?.Invoke(conversation.Ending);
            }
        }

        private bool CanType => active && apiReady && !keyPrompt && conversation != null
            && conversation.Current != null && conversation.Ending == Ending.None && !conversation.IsWaitingForVisit;
        private bool CanSend => CanType && !client.Busy && subtitles.Count == 0 && (director == null || !director.Busy);

        /// <summary>판정이 정한 엄마 행동을 캐릭터에게 맡긴다. 한 번에 하나씩, 앞선 대사가 다 나온 뒤에 움직인다.</summary>
        private void DirectMom()
        {
            if (director == null || director.Busy || keyPrompt || client.Busy) return;
            var conv = conversation;
            if (conv.Ending != Ending.None)
            {
                if (!finishPlayed && subtitles.Count == 0)
                {
                    finishPlayed = true;
                    director.Finish(conv.Ending, conv.Tone);
                }
                return;
            }
            if (conv.Current != null && conv.Current != gesturedQuestion)
            {
                gesturedQuestion = conv.Current;
                director.Ask(conv.Current.Issue, conv.Tone, conv.Warned);
                return;
            }
            // 확인하러 간다는 대사가 다 나온 뒤에 출발한다.
            if (!(conv.PendingAction is MomAction action) || subtitles.Count > 0 || Time.unscaledTime < subtitleUntil) return;
            int sentGeneration = generation;
            director.Perform(action, () =>
            {
                if (sentGeneration != generation || conversation != conv || !conv.IsWaitingForVisit) return Array.Empty<Obs>();
                int from = conv.Log.Count;
                var seen = conv.Arrived();
                RewriteAndPresent(from);
                return seen;
            });
        }

        private void LoadAI()
        {
            string candidate = keyDraft.Trim();
            if (candidate.Length == 0 || candidate.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) >= 0)
            {
                keyError = "공백 없는 API 키를 입력해 주세요.";
                return;
            }
            keyError = "";
            int sentGeneration = generation;
            // The probe uses the same persona/schema as the test scene, without advancing the real round.
            var probe = new MomConversation(new MomHouseState(), rules);
            string body = MomAIProtocol.RequestBody(model, reasoningEffort, maxOutputTokens,
                MomAIProtocol.RewriteInstructions(probe), MomAIProtocol.RewriteInput(new[] { "엄마 왔다~" }),
                "mom_lines", MomAIProtocol.RewriteSchema());
            StartCoroutine(client.Send(candidate, body, timeoutSeconds,
                json =>
                {
                    if (generation != sentGeneration) return;
                    var loaded = Parse<MomAIRewrite>(json);
                    if (loaded?.lines == null || loaded.lines.Length != 1 || string.IsNullOrWhiteSpace(loaded.lines[0]))
                    {
                        keyError = "AI 응답을 확인하지 못했어요. 다시 연결해 주세요.";
                        return;
                    }
                    apiKey = candidate;
                    keyDraft = "";
                    apiReady = true;
                    keyPrompt = false;
                    if (active)
                    {
                        if (failedText != null) status = "연결됐어요. 대화를 다시 보내 주세요.";
                        focusChat = true;
                    }
                },
                reason =>
                {
                    if (generation != sentGeneration) return;
                    keyError = "연결하지 못했어요: " + reason;
                }));
        }

        private void SendToAI(string text)
        {
#if UNITY_EDITOR
            if (previewWithoutNetwork)
            {
                // Only available to editor validation, never used by the in-game key dialog.
                var scripted = conversation.Current.Choices.FirstOrDefault(c => c.Text == text);
                ApplyAnswer(scripted ?? new Answer(text));
                return;
            }
#endif
            var conv = conversation;
            var question = conv.Current;
            int sentGeneration = generation;
            string body = MomAIProtocol.RequestBody(model, reasoningEffort, maxOutputTokens,
                MomAIProtocol.Instructions(conv), text);
            status = "엄마가 듣고 있어요…";
            failedText = null;
            StartCoroutine(client.Send(apiKey, body, timeoutSeconds,
                json =>
                {
                    if (sentGeneration != generation || conversation != conv || conv.Current != question) return;
                    var reply = Parse<MomAIReply>(json);
                    if (reply == null) { Fail("응답 형식 오류"); return; }
                    ApplyAnswer(MomAIProtocol.ToAnswer(reply, text).Answer);
                },
                reason =>
                {
                    if (sentGeneration == generation && conversation == conv && conv.Current == question) Fail(reason);
                }));

            void Fail(string reason)
            {
                // A failed request consumes neither the question nor the answer budget.
                status = "대화를 보내지 못했어요: " + reason;
                failedText = text;
                focusChat = true;
            }
        }

        private void ApplyAnswer(Answer answer)
        {
            int from = conversation.Log.Count;
            conversation.Answer(answer);
            draft = status = "";
            failedText = null;
            focusChat = true;
            RewriteAndPresent(from);
        }

        private void RewriteAndPresent(int from)
        {
#if UNITY_EDITOR
            if (previewWithoutNetwork) { PresentLines(from); return; }
#endif
            var conv = conversation;
            var indices = conv.MomLinesSince(from);
            if (indices.Count == 0) { PresentLines(from); return; }
            var originals = indices.Select(conv.MomLineAt).ToList();
            int sentGeneration = generation;
            bool merge = conv.CanMergeMomLines(indices);
            string body = MomAIProtocol.RequestBody(model, reasoningEffort, maxOutputTokens,
                MomAIProtocol.RewriteInstructions(conv, from, merge), MomAIProtocol.RewriteInput(originals),
                "mom_lines", MomAIProtocol.RewriteSchema());
            status = "엄마가 생각하고 있어요…";
            StartCoroutine(client.Send(apiKey, body, timeoutSeconds,
                json =>
                {
                    if (generation != sentGeneration || conversation != conv) return;
                    var lines = MomAIProtocol.AcceptRewrite(originals, Parse<MomAIRewrite>(json), merge);
                    conv.ApplyMomResponse(indices, lines);
                    status = "";
                    PresentLines(from);
                },
                reason =>
                {
                    if (generation != sentGeneration || conversation != conv) return;
                    // Keep the authoritative scripted lines if only the optional wording request fails.
                    status = "연결이 잠시 끊겨 엄마의 대사를 그대로 보여 드려요.";
                    PresentLines(from);
                }));
        }

        private void PresentLines(int from)
        {
            from = Mathf.Max(from, lastQueuedLog);
            for (int i = from; i < conversation.Log.Count; i++)
            {
                string line = conversation.Log[i];
                if (line.StartsWith("엄마: ", StringComparison.Ordinal)) line = line.Substring(4);
                else if (line.StartsWith("나: ", StringComparison.Ordinal)) continue;
                subtitles.Enqueue(line);
            }
            lastQueuedLog = conversation.Log.Count;
            if (subtitle.Length == 0) subtitleUntil = 0f;
        }

        private static T Parse<T>(string json) where T : class
        {
            try { return JsonUtility.FromJson<T>(json); }
            catch (ArgumentException) { return null; }
        }

        private void OnGUI()
        {
            if (AudioListener.pause) return;
            if (!keyPrompt && !active && !arrivalPresentation)
            {
                RestoreImeMode();
                return;
            }
            EnsureStyles();
            int oldDepth = GUI.depth;
            Matrix4x4 oldMatrix = GUI.matrix;
            Color oldColor = GUI.color;
            bool oldEnabled = GUI.enabled;
            GUI.depth = -100;
            GUI.color = Color.white;
            GUI.enabled = true;
            float scale = Mathf.Min(Screen.width / 1600f, Screen.height / 900f);
            if (scale <= 0f)
            {
                GUI.depth = oldDepth;
                GUI.color = oldColor;
                GUI.enabled = oldEnabled;
                return;
            }
            float width = Screen.width / scale;
            float height = Screen.height / scale;
            GUI.matrix = Matrix4x4.Scale(Vector3.one * scale);

            // Take ownership before a native text control can alter the IME mode on focus.
            if (Event.current.type == EventType.Repaint) UpdateImeForFocus();
            if (active || arrivalPresentation) DrawCinematic(width, height);
            if (keyPrompt) DrawKeyPrompt(width, height);
            if (Event.current.type == EventType.Repaint) UpdateImeForFocus();

            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
            GUI.enabled = oldEnabled;
            GUI.depth = oldDepth;
        }

        private void EnsureStyles()
        {
            if (label != null) return;
            label = new GUIStyle(GUI.skin.label) {
                font = font, fontSize = 24, wordWrap = true, richText = false,
                alignment = TextAnchor.MiddleLeft, padding = new RectOffset()
            };
            label.normal.textColor = Paper;
            small = new GUIStyle(label) { fontSize = 19 };
            title = new GUIStyle(label) { fontSize = 34, fontStyle = FontStyle.Bold };
            subtitleStyle = new GUIStyle(label) {
                fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter
            };
            SetControlTextColor(subtitleStyle, Color.white);
            // IMGUI may defer style evaluation; keep the outline's style immutable and separate.
            subtitleShadowStyle = new GUIStyle(subtitleStyle);
            SetControlTextColor(subtitleShadowStyle, Color.white);
            // The editable controls draw text only; the custom rounded plates own the fill.
            field = new GUIStyle {
                font = font, fontSize = 26, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0), margin = new RectOffset(), border = new RectOffset(),
                richText = false, clipping = TextClipping.Clip, fixedWidth = 0, fixedHeight = 0
            };
            SetControlTextColor(field, Paper);
            button = new GUIStyle {
                font = font, fontSize = 23, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(), padding = new RectOffset(), margin = new RectOffset(),
                fixedWidth = 0, fixedHeight = 0
            };
            SetControlTextColor(button, Ink);
        }

        private static void SetControlTextColor(GUIStyle style, Color color)
        {
            style.normal.textColor = style.hover.textColor = style.active.textColor = style.focused.textColor = color;
            style.onNormal.textColor = style.onHover.textColor = style.onActive.textColor = style.onFocused.textColor = color;
        }

        private void DrawCinematic(float width, float height)
        {
            // Low letterboxing and shadowed white subtitles leave Mom and the doorway visible.
            Box(new Rect(0, 0, width, 46), new Color(0, 0, 0, 0.75f));
            Box(new Rect(0, height - 26, width, 26), new Color(0, 0, 0, 0.85f));
            float left = Mathf.Max(48, (width - 1472) * 0.5f);
            float barWidth = width - left * 2;
            float barY = height - 126;
            float subtitleBottom = active ? barY - 32 : height - 96;
            var subtitleRect = new Rect(left + 20, subtitleBottom - 156, barWidth - 40, 156);
            if (!string.IsNullOrEmpty(subtitle))
            {
                Color subtitleTint = GUI.color;
                GUI.color = new Color(0, 0, 0, .92f);
                GUI.Label(new Rect(subtitleRect.x - 2, subtitleRect.y, subtitleRect.width, subtitleRect.height), subtitle, subtitleShadowStyle);
                GUI.Label(new Rect(subtitleRect.x + 2, subtitleRect.y, subtitleRect.width, subtitleRect.height), subtitle, subtitleShadowStyle);
                GUI.Label(new Rect(subtitleRect.x, subtitleRect.y + 3, subtitleRect.width, subtitleRect.height), subtitle, subtitleShadowStyle);
                GUI.color = subtitleTint;
                GUI.Label(subtitleRect, subtitle, subtitleStyle);
            }
            if (!active) return;
            if (!keyPrompt && Event.current.type == EventType.Repaint)
                suspicionBar.Draw(width - 36f, 68f, label);

            string hint = conversation.Ending != Ending.None ? EndingName(conversation.Ending)
                : conversation.IsWaitingForVisit ? "엄마가 확인하러 가고 있어요…"
                : status;
            if (!string.IsNullOrEmpty(hint))
                Text(new Rect(left + 12, barY - 30, barWidth - (failedText == null ? 24 : 322), 26), hint, small,
                    conversation.Ending == Ending.None ? new Color(1, 1, 1, 0.72f) : Mint);


            var bar = new Rect(left, barY, barWidth, 84);
            Box(bar, new Color(Paper.r, Paper.g, Paper.b, 0.52f), 26);
            Box(new Rect(bar.x + 1.5f, bar.y + 1.5f, bar.width - 3, bar.height - 3),
                new Color(Ink.r, Ink.g, Ink.b, 0.8f), 25);
            Box(new Rect(bar.x + 24, bar.y + 24, 4, 36), CanType ? Mint : new Color(Mint.r, Mint.g, Mint.b, 0.35f), 2);

            var input = new Rect(bar.x + 42, bar.y + 13, bar.width - 152, 58);
            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == ChatControl
                && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                && !IsComposing;
            if (enter) e.Use();
            GUI.enabled = CanType;
            GUI.SetNextControlName(ChatControl);
            draft = GUI.TextField(input, draft, MomAIProtocol.MaxInputLength, field);
            // IME composition (e.g. the first Hangul jamo) is not in draft yet, so hide the hint while composing.
            if (draft.Length == 0 && !(IsComposing && GUI.GetNameOfFocusedControl() == ChatControl))
            {
                string placeholder = conversation.Ending != Ending.None ? "대화가 끝났어요"
                    : "대화를 입력하세요…";
                Text(input, placeholder, field, new Color(Paper.r, Paper.g, Paper.b, 0.55f));
            }
            GUI.enabled = true;
            var send = new Rect(bar.xMax - 74, bar.y + 14, 56, 56);
            bool canSend = CanSend && !string.IsNullOrWhiteSpace(draft);
            Box(new Rect(send.x - 5, send.y - 5, 66, 66), new Color(Paper.r, Paper.g, Paper.b, 0.28f), 33);
            Box(send, canSend ? Mint : Paper, 28);
            GUI.enabled = canSend;
            if ((GUI.Button(send, "↑", button) || enter) && canSend) pendingText = draft.Trim();
            GUI.enabled = true;

            if (focusChat && CanType && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl(ChatControl);
                focusChat = false;
            }

            if (failedText != null && !keyPrompt)
            {
                var retryRect = new Rect(bar.xMax - 280, barY - 38, 118, 30);
                var keyRect = new Rect(bar.xMax - 146, barY - 38, 134, 30);
                if (PillButton(retryRect, "다시 보내기", Mint, CanSend)) retry = true;
                if (PillButton(keyRect, "키 다시 입력", Paper, !client.Busy)) changeKey = true;
            }
        }


        internal static string ToneName(Tone tone) => tone switch
        {
            Tone.Angel => "천사 엄마",
            Tone.Chilly => "싸해짐",
            Tone.Angry => "화남",
            Tone.Furious => "분노",
            Tone.AboutToExplode => "폭발 직전",
            _ => "폭발"
        };

        // Read the conversation's total once per update. Repaints never advance the animation.
        private sealed class SuspicionBar
        {
            private static readonly Color Coral = new Color32(255, 120, 109, 255);
            private GUIStyle heading, number, badge;
            private int score, limit, delta;
            private float from, fill, elapsed;
            private string valueText, deltaText;
            private Tone tone;
            private Color accent;

            public void Reset(MomSuspicion suspicion)
            {
                limit = Mathf.Max(1, suspicion.Limit);
                SetScore(suspicion.Total);
                fill = from = Mathf.Clamp01((float)score / limit);
                delta = 0;
            }

            private void SetScore(int value)
            {
                score = value;
                valueText = $"{score} / {limit}";
                tone = MomSuspicion.ToneOf(score);
                accent = tone switch
                {
                    Tone.Angel => Mint,
                    Tone.Chilly => new Color32(153, 218, 255, 255),
                    Tone.Angry => Amber,
                    Tone.Furious => new Color32(255, 152, 86, 255),
                    Tone.AboutToExplode => Coral,
                    _ => new Color32(255, 94, 125, 255)
                };
            }

            public void Tick(MomSuspicion suspicion, float dt)
            {
                int next = suspicion.Total;
                if (score != next)
                {
                    delta = next - score;
                    deltaText = delta.ToString("+0;-0;0");
                    from = fill;
                    elapsed = 0;
                    SetScore(next);
                }
                if (delta == 0) return;
                elapsed += dt;
                fill = Mathf.SmoothStep(from, Mathf.Clamp01((float)score / limit), elapsed / .38f);
                if (elapsed >= 1.45f) delta = 0;
            }

            public void Draw(float right, float top, GUIStyle label)
            {
                heading ??= new GUIStyle(label) { fontSize = 21, fontStyle = FontStyle.Bold, wordWrap = false };
                number ??= new GUIStyle(heading) { alignment = TextAnchor.MiddleRight };
                badge ??= new GUIStyle(heading) { fontSize = 18, alignment = TextAnchor.MiddleCenter };

                float x = right - 444f;
                Box(new Rect(x, top + 5, 444, 96), new Color(0, 0, 0, .24f), 26);
                Box(new Rect(x, top, 444, 96), new Color(Paper.r, Paper.g, Paper.b, .65f), 26);
                Box(new Rect(x + 2, top + 2, 440, 92), Ink, 24);
                DrawEyes(x + 48, top + 48);
                Text(new Rect(x + 91, top + 12, 130, 36), "엄마 의심도", heading, Paper);
                var mood = new Rect(x + 222, top + 16, 88, 30);
                Box(mood, accent, 15);
                Text(mood, ToneName(tone), badge, Ink);
                Text(new Rect(right - 134, top + 12, 112, 36), valueText, number, Paper);

                var track = new Rect(x + 92, top + 57, 330, 18);
                Box(track, new Color32(72, 94, 93, 255), 9);
                if (fill > 0)
                    Box(new Rect(track.x, track.y, track.width * fill, track.height), accent, Mathf.Min(9, track.width * fill / 2));
                if (delta == 0) return;

                float fade = Mathf.SmoothStep(1, 0, (elapsed - 1.1f) / .35f);
                var change = new Rect(right - 84, top + 104 - 7 * (1 - fade), 68, 33);
                Color tint = GUI.color;
                GUI.color = new Color(1, 1, 1, fade);
                Box(change, delta > 0 ? Coral : Mint, 16);
                Text(change, deltaText, badge, Ink);
                GUI.color = tint;
            }

            private void DrawEyes(float x, float y)
            {
                Box(new Rect(x - 31, y - 31, 62, 62), accent, 31);
                float slant = tone switch
                {
                    Tone.Angel => -9, Tone.Chilly => 0, Tone.Angry => 12,
                    Tone.Furious => 21, _ => 31
                };
                var matrix = GUI.matrix;
                for (int side = -1; side <= 1; side += 2)
                {
                    float eye = x + side * 11;
                    Box(new Rect(eye - 8, y - 5, 16, 20), Paper, 8);
                    Box(new Rect(eye - 5 - side * 2, y - 4, 10, 15), Ink, 5);
                    Box(new Rect(eye - 3 - side * 2, y - 2, 4, 4), Paper, 2);
                    // Apply rotation in the same reference space as the scaled HUD.
                    GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(eye, y - 10, 0),
                        Quaternion.Euler(0, 0, -side * slant), Vector3.one);
                    Box(new Rect(-10, -3, 20, 6), Ink, 3);
                    GUI.matrix = matrix;
                }
            }
        }

        private void DrawKeyPrompt(float width, float height)
        {
            Box(new Rect(0, 0, width, height), new Color(0.025f, 0.07f, 0.075f, 0.68f));
            var card = new Rect((width - 650) * 0.5f, (height - 406) * 0.5f, 650, 406);
            Box(new Rect(card.x, card.y + 10, card.width, card.height), new Color(0, 0, 0, 0.28f), 30);
            Box(card, Ink, 30);
            Box(new Rect(card.x + 30, card.y + 34, 7, 34), Amber, 3);
            Text(new Rect(card.x + 53, card.y + 28, 550, 48), "엄마와 대화 준비", title, Paper);
            Text(new Rect(card.x + 35, card.y + 94, 580, 58), "API 키를 입력하면 엄마와 대화할 준비를 시작해요.", label, Paper);

            var keyRect = new Rect(card.x + 34, card.y + 173, 582, 62);
            Box(keyRect, new Color(Paper.r, Paper.g, Paper.b, 0.25f), 15);
            Box(new Rect(keyRect.x + 1, keyRect.y + 1, keyRect.width - 2, keyRect.height - 2),
                new Color(0.065f, 0.115f, 0.12f), 14);
            var textRect = new Rect(keyRect.x + 18, keyRect.y + 5, keyRect.width - 36, 52);
            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == KeyControl
                && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            if (enter) e.Use();
            GUI.enabled = !client.Busy;
            GUI.SetNextControlName(KeyControl);
            keyDraft = GUI.PasswordField(textRect, keyDraft, '●', 512, field);
            if (keyDraft.Length == 0) Text(textRect, "API 키 입력", field, new Color(Paper.r, Paper.g, Paper.b, 0.5f));
            GUI.enabled = true;

            string message = client.Busy ? "AI를 준비하고 있어요…" : keyError;
            Text(new Rect(card.x + 35, card.y + 246, 580, 46), message, small,
                keyError.Length == 0 ? Mint : Amber);
            var connect = new Rect(card.x + 34, card.y + 310, 582, 58);
            bool canConnect = !client.Busy && !string.IsNullOrWhiteSpace(keyDraft);
            if ((PillButton(connect, client.Busy ? "연결 중…" : "연결하기", Mint, canConnect) || enter) && canConnect)
                submitKey = true;
            if (focusKey && !client.Busy && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl(KeyControl);
                focusKey = false;
            }
        }

        private bool PillButton(Rect rect, string text, Color color, bool enabled)
        {
            Box(rect, enabled ? color : new Color(color.r, color.g, color.b, 0.4f), Mathf.Min(18, rect.height * 0.5f));
            bool oldEnabled = GUI.enabled;
            GUI.enabled = enabled;
            bool clicked = GUI.Button(rect, text, button);
            GUI.enabled = oldEnabled;
            return clicked;
        }

        private static void Box(Rect rect, Color color, float radius = 0f)
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.DrawTexture(rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, color, 0f, radius);
        }

        private static void Text(Rect rect, string text, GUIStyle style, Color color)
        {
            Color old = style.normal.textColor;
            style.normal.textColor = color;
            GUI.Label(rect, text, style);
            style.normal.textColor = old;
        }

        private static string EndingName(Ending ending)
        {
            switch (ending)
            {
                case Ending.Caught: return "엄마에게 들켰다";
                case Ending.HalfCaught: return "엄마의 의심이 남았다";
                case Ending.Happy: return "무사히 넘어갔다";
                case Ending.Confession: return "엄마에게 솔직히 말했다";
                default: return "";
            }
        }

        private bool IsComposing
        {
            get
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                return !string.IsNullOrEmpty(Input.compositionString);
#elif ENABLE_INPUT_SYSTEM
                return !string.IsNullOrEmpty(composition);
#else
                return false;
#endif
            }
        }

        private void UpdateImeForFocus()
        {
            string focused = GUI.GetNameOfFocusedControl();
            bool chatFocused = !keyPrompt && CanType
                && (focused == ChatControl || focusChat);
            bool keyFocused = keyPrompt && !client.Busy && (focused == KeyControl || focusKey);
            if (!Application.isFocused || (!chatFocused && !keyFocused))
            {
                RestoreImeMode();
                return;
            }
#if ENABLE_LEGACY_INPUT_MANAGER
            // Runtime IMGUI uses legacy text events (the project enables Both input handlers).
            // Capture the exact mode and restore it when focus leaves our editable controls.
            if (!ownsImeMode)
            {
                previousImeMode = Input.imeCompositionMode;
                ownsImeMode = true;
            }
            var desired = chatFocused ? IMECompositionMode.On : IMECompositionMode.Off;
            if (Input.imeCompositionMode != desired) Input.imeCompositionMode = desired;
#elif ENABLE_INPUT_SYSTEM
            if (imeKeyboard == null) return;
            if (!ownsImeMode)
            {
                previousImeSelected = imeKeyboard.imeSelected.isPressed;
                ownsImeMode = true;
            }
            imeKeyboard.SetIMEEnabled(chatFocused);
#endif
        }

        private void RestoreImeMode()
        {
#if ENABLE_LEGACY_INPUT_MANAGER
            if (!ownsImeMode) return;
            Input.imeCompositionMode = previousImeMode;
            ownsImeMode = false;
#elif ENABLE_INPUT_SYSTEM
            if (!ownsImeMode) return;
            imeKeyboard?.SetIMEEnabled(previousImeSelected);
            ownsImeMode = false;
#endif
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) RestoreImeMode();
        }

#if ENABLE_INPUT_SYSTEM
        private void OnComposition(IMECompositionString value) => composition = value.ToString();
        private void OnCommittedCharacter(char value) => composition = "";

        private void UnbindKeyboard()
        {
#if !ENABLE_LEGACY_INPUT_MANAGER
            RestoreImeMode();
#endif
            if (imeKeyboard != null)
            {
                imeKeyboard.onIMECompositionChange -= OnComposition;
                imeKeyboard.onTextInput -= OnCommittedCharacter;
                imeKeyboard = null;
            }
            composition = "";
        }
#endif
    }
}
