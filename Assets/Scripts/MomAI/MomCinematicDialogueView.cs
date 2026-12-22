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
        [UnityEngine.Serialization.FormerlySerializedAs("useEnvironmentKey")]
        [Tooltip("Windows 자격 증명 관리자에 저장한 키 또는 MOM_OPENAI_API_KEY 환경 변수로 자동 연결합니다.")]
        public bool autoConnect = true;
        [SerializeField] private string model = "gpt-6.2-sol";
        [SerializeField] private string reasoningEffort = "low";
        [SerializeField, Min(1f)] private float timeoutSeconds = 25f;
        [SerializeField, Min(200)] private int maxOutputTokens = 1200;
        [SerializeField] private MomRules rules = new MomRules();

        private static readonly Color Ink = GameUI.Night;
        private static readonly Color Paper = GameUI.Cream;
        private static readonly Color Mint = new Color32(154, 231, 195, 255);
        private static readonly Color Amber = GameUI.Gold;
        private const string MomSpeaker = "엄마  ·  ";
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
        [NonSerialized] private string apiKey = "";
        [NonSerialized] private string keyDraft = "";
        private bool saveOnConnect;
        private float saveWarningUntil;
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
        private bool choiceMode, requestChoices;
        private int choicePage;
        private Answer pendingChoice;
        public bool UsingChoices => choiceMode;
        private string pendingText;
        private bool focusChat;
        private bool focusKey;
        private bool endingReported;
        private readonly SuspicionBar suspicionBar = new SuspicionBar();
#if ENABLE_LEGACY_INPUT_MANAGER
        private bool ownsImeMode;
        private IMECompositionMode previousImeMode;
#elif ENABLE_INPUT_SYSTEM
        private bool ownsImeMode;
        private bool previousImeSelected;
        private bool imeEnabled;
#endif
#if ENABLE_INPUT_SYSTEM
        private Keyboard imeKeyboard;
        private string composition = "";
        private int compositionFrame = -1;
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

        /// <summary>Try the configured key once. Manual re-entry always starts with an empty field.</summary>
        public void ShowApiKeyPrompt()
        {
            if (apiReady || choiceMode || keyPrompt) return;
            keyPrompt = true;
            focusKey = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (!active && autoConnect)
            {
                string key = null;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                key = MomApiKeyStore.Read();
#endif
                if (string.IsNullOrWhiteSpace(key)) key = Environment.GetEnvironmentVariable("MOM_OPENAI_API_KEY");
                if (!string.IsNullOrWhiteSpace(key)) ConnectAI(key, false);
            }
        }

        /// <summary>Called after Mom has opened the entrance and walked inside.</summary>
        public void BeginConversation()
        {
            if (active || beginRequested) return;
            beginRequested = true;
            if (apiReady || choiceMode) StartConversation();
            else ShowApiKeyPrompt();
        }

        /// <summary>Short arrival cues can use the same subtitle treatment before chatting begins.</summary>
        public void SetSubtitle(string text)
        {
            arrivalPresentation = !string.IsNullOrEmpty(text);
            subtitle = text ?? "";
        }

#if UNITY_EDITOR
        /// <summary>Editor smoke-test seam. Allows typed scripted answers during editor validation.</summary>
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
            if (requestChoices && !client.Busy)
            {
                requestChoices = false;
                UseChoices();
            }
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
                ConnectAI(keyDraft, saveOnConnect);
                saveOnConnect = false;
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

            if (pendingChoice != null && CanChoose)
            {
                var selected = pendingChoice;
                pendingChoice = null;
                if (conversation.Current.Choices.Contains(selected)) ApplyAnswer(selected);
            }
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
                ConversationEnded?.Invoke(conversation.CutsceneEnding);
            }
        }

        private void UseChoices()
        {
            // Preserve the exact unanswered question, its visits and its budget.
            choiceMode = true;
            choicePage = 0;
            apiReady = keyPrompt = retry = submitKey = changeKey = false;
            apiKey = keyDraft = draft = status = keyError = "";
            pendingText = failedText = null;
            RestoreImeMode();
            if (beginRequested && !active) StartConversation();
        }

        private bool CanRespond => active && !keyPrompt && conversation != null
            && conversation.Current != null && conversation.Ending == Ending.None && !conversation.IsWaitingForVisit;
        private bool CanType => !choiceMode && apiReady && CanRespond;
        private bool Ready => !client.Busy && subtitles.Count == 0 && (director == null || !director.Busy);
        private bool CanSend => CanType && Ready;
        private bool CanChoose => choiceMode && CanRespond && Ready;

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

        private void ConnectAI(string key, bool save)
        {
            string candidate = key.Trim();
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
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
                    if (save && !MomApiKeyStore.Save(candidate))
                        saveWarningUntil = Time.unscaledTime + 5f;
#endif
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
                    if (reply?.claims == null || (reply.attitude != "normal" && reply.attitude != "rude" && reply.attitude != "abusive"))
                    {
                        Fail("응답 형식 오류");
                        return;
                    }
                    var parsed = MomAIProtocol.ToAnswer(reply, text);
                    if (parsed.Dropped > 0 && parsed.Answer.Claims.Count == 0 && !reply.offTopic && !parsed.Answer.Nonsense)
                    {
                        Fail("답변을 확인하지 못했어요.");
                        return;
                    }
                    ApplyAnswer(parsed.Answer);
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
            choicePage = 0;
            conversation.Answer(answer);
            draft = status = "";
            failedText = null;
            focusChat = true;
            if (answer.Attitude == Attitude.Abusive) PresentLines(from);
            else RewriteAndPresent(from);
        }

        private void RewriteAndPresent(int from)
        {
            if (choiceMode) { PresentLines(from); return; }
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
            if (!keyPrompt && !active && !arrivalPresentation && Time.unscaledTime >= saveWarningUntil)
            {
                RestoreImeMode();
                return;
            }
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
            if (active || (arrivalPresentation && !keyPrompt)) DrawCinematic(width, height);
            if (keyPrompt) DrawKeyPrompt(width, height);
            if (Time.unscaledTime < saveWarningUntil)
                GameUI.Speech(width * .5f, 160, 940, null, "키를 저장하지 못해 이번에만 연결했어요.", 28);
            if (Event.current.type == EventType.Repaint) UpdateImeForFocus();

            GUI.matrix = oldMatrix;
            GUI.color = oldColor;
            GUI.enabled = oldEnabled;
            GUI.depth = oldDepth;
        }

        private void DrawCinematic(float width, float height)
        {
            // Low letterboxing and shadowed white subtitles leave Mom and the doorway visible.
            Box(new Rect(0, 0, width, 46), new Color(0, 0, 0, 0.75f));
            Box(new Rect(0, height - 26, width, 26), new Color(0, 0, 0, 0.85f));
            float left = Mathf.Max(48, (width - 1472) * 0.5f);
            float barWidth = width - left * 2;
            float barY = height - 126;
            bool showChoices = CanChoose;
            float subtitleBottom = showChoices ? height - 306 : active ? barY - 44 : height - 60;
            if (!string.IsNullOrEmpty(subtitle))
            {
                // 대화 중의 자막은 모두 엄마 말이고, [ ]로 감싼 도착 자막은 소리 설명이다.
                bool named = subtitle.StartsWith(MomSpeaker, StringComparison.Ordinal);
                string line = named ? subtitle.Substring(MomSpeaker.Length) : subtitle;
                string speaker = named || (active && !subtitle.StartsWith("[", StringComparison.Ordinal)) ? "엄마" : null;
                GameUI.Speech(width * .5f, subtitleBottom, Mathf.Min(barWidth, 1180), speaker, line, 36);
            }
            if (!active) return;
            if (!keyPrompt && Event.current.type == EventType.Repaint)
                suspicionBar.Draw(width - 36f, 68f);

            if (showChoices)
            {
                DrawChoices(left, height - 286f, barWidth);
                return;
            }
            string hint = conversation.Ending != Ending.None ? EndingName(conversation.Ending)
                : conversation.IsWaitingForVisit ? "엄마가 확인하러 가고 있어요…"
                : status;
            if (!string.IsNullOrEmpty(hint))
            {
                var hintRect = new Rect(left + 18, barY - 36, barWidth - (failedText == null ? 36 : 510), 32);
                GameUI.Label(new Rect(hintRect.x + 1.5f, hintRect.y + 1.5f, hintRect.width, hintRect.height), hint, 24, Ink, TextAnchor.MiddleLeft);
                GameUI.Label(hintRect, hint, 24, conversation.Ending == Ending.None ? Paper : Amber, TextAnchor.MiddleLeft);
            }

            if (choiceMode) return;
            var bar = new Rect(left, barY, barWidth, 84);
            GameUI.Panel(bar, 30, 4, new Color(GameUI.Plum.r, GameUI.Plum.g, GameUI.Plum.b, .94f),
                CanType ? Amber : GameUI.Faded(Amber));

            var input = new Rect(bar.x + 34, bar.y + 13, bar.width - 144, 58);
            var e = Event.current;
            bool editing = CanType && GUI.GetNameOfFocusedControl() == ChatControl;
            string preedit = editing ? CompositionText : "";
            bool enter = e.type == EventType.KeyDown && editing
                && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                && preedit.Length == 0;
            if (enter) e.Use();
            GUI.enabled = CanType;
            GUI.SetNextControlName(ChatControl);
            draft = GameUI.TextField(input, draft, MomAIProtocol.MaxInputLength, 32, preedit: preedit);
            // IME composition (e.g. the first Hangul jamo) is not in draft yet, so hide the hint while composing.
            if (draft.Length == 0 && preedit.Length == 0)
            {
                string placeholder = conversation.Ending != Ending.None ? "대화가 끝났어요"
                    : "대화를 입력하세요…";
                GameUI.Label(input, placeholder, 32, new Color(Paper.r, Paper.g, Paper.b, 0.55f), TextAnchor.MiddleLeft);
            }
            GUI.enabled = true;
            var send = new Rect(bar.xMax - 74, bar.y + 14, 56, 56);
            bool canSend = CanSend && preedit.Length == 0 && !string.IsNullOrWhiteSpace(draft);
            if ((GameUI.Button(send, "", 30, canSend, 28) || enter) && canSend) pendingText = draft.Trim();
            DrawArrow(send.center, canSend ? Paper : GameUI.Faded(Paper));

            if (focusChat && CanType && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl(ChatControl);
                focusChat = false;
            }

            if (failedText != null && !keyPrompt)
            {
                if (GameUI.Button(new Rect(bar.xMax - 478, barY - 44, 158, 38), "선택지로 계속", 22, CanSend, 19))
                    requestChoices = true;
                var retryRect = new Rect(bar.xMax - 312, barY - 44, 146, 38);
                var keyRect = new Rect(bar.xMax - 158, barY - 44, 146, 38);
                if (GameUI.Button(retryRect, "다시 보내기", 22, CanSend, 19)) retry = true;
                if (GameUI.Button(keyRect, "키 다시 입력", 22, !client.Busy, 19)) changeKey = true;
            }
        }


        private void DrawChoices(float x, float y, float width)
        {
            var answers = conversation.Current.Choices;
            const int pageSize = 4;
            int pages = Mathf.Max(1, (answers.Count + pageSize - 1) / pageSize);
            choicePage = Mathf.Clamp(choicePage, 0, pages - 1);
            GameUI.Panel(new Rect(x, y, width, 246), 30, 4);
            GameUI.Label(new Rect(x + 20, y + 10, width - 40, 48),
                pages > 1 ? $"대답 고르기   {choicePage + 1} / {pages}" : "대답 고르기", 28, Paper);
            if (pages > 1)
            {
                if (GameUI.Button(new Rect(x + 24, y + 12, 120, 44), "이전", 25, choicePage > 0, 20)) choicePage--;
                if (GameUI.Button(new Rect(x + width - 144, y + 12, 120, 44), "다음", 25, choicePage + 1 < pages, 20)) choicePage++;
            }
            float w = (width - 64) * .5f;
            for (int slot = 0; slot < pageSize; slot++)
            {
                int index = choicePage * pageSize + slot;
                if (index >= answers.Count) break;
                var rect = new Rect(x + 24 + (slot % 2) * (w + 16), y + 70 + (slot / 2) * 82, w, 72);
                var answer = answers[index];
                if (GameUI.Button(rect, answer.Text, 23, pendingChoice == null, 22)) pendingChoice = answer;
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
            private static readonly Color Coral = GameUI.Coral;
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
                    Tone.Chilly => new Color32(173, 205, 255, 255),
                    Tone.Angry => Amber,
                    Tone.Furious => new Color32(255, 152, 86, 255),
                    Tone.AboutToExplode => Coral,
                    _ => new Color32(255, 84, 92, 255)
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

            public void Draw(float right, float top)
            {
                const float width = 500f;
                float x = right - width;
                GameUI.Panel(new Rect(x, top, width, 96), 30);
                DrawEyes(x + 48, top + 48);
                GameUI.Label(new Rect(x + 92, top + 12, 130, 38), "엄마 의심도", 27, Paper, TextAnchor.MiddleLeft);
                var mood = new Rect(x + 230, top + 16, 100, 30);
                Box(mood, accent, 15);
                GameUI.Label(mood, ToneName(tone), 22, Ink);
                GameUI.Label(new Rect(right - 134, top + 12, 112, 38), valueText, 27, Paper, TextAnchor.MiddleRight);

                var track = new Rect(x + 92, top + 57, width - 118, 18);
                Box(track, Ink, 9);
                if (fill > 0)
                    Box(new Rect(track.x, track.y, track.width * fill, track.height), accent, Mathf.Min(9, track.width * fill / 2));
                if (delta == 0) return;

                float fade = Mathf.SmoothStep(1, 0, (elapsed - 1.1f) / .35f);
                var change = new Rect(right - 92, top + 106 - 7 * (1 - fade), 76, 38);
                Color tint = GUI.color;
                GUI.color = new Color(1, 1, 1, fade);
                Box(change, delta > 0 ? GameUI.Red : Mint, 19);
                GameUI.Label(change, deltaText, 28, delta > 0 ? Paper : Ink);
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
            if (client.Busy && keyDraft.Length == 0)
            {
                GameUI.Speech(width * .5f, height - 120, 700, null, "엄마와 대화를 준비하고 있어요…", 32);
                return;
            }
            Box(new Rect(0, 0, width, height), GameUI.Dim);
            float cardHeight = 440;
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (autoConnect) cardHeight += 90;
#endif
            var card = new Rect((width - 700) * 0.5f, (height - cardHeight) * 0.5f, 700, cardHeight);
            GameUI.Panel(card, 48, 5);
            GameUI.Label(new Rect(card.x, card.y + 30, card.width, 60), "엄마와 대화 준비", 48, Paper);
            Box(new Rect(card.x + 60, card.y + 100, card.width - 120, 3), new Color(Amber.r, Amber.g, Amber.b, .43f), 1.5f);
            GameUI.Label(new Rect(card.x + 40, card.y + 114, card.width - 80, 50), "API 키를 입력하면 엄마와 대화할 준비를 시작해요.", 28, Paper);

            var keyRect = new Rect(card.x + 50, card.y + 180, card.width - 100, 66);
            Box(keyRect, Ink, 24);
            var textRect = new Rect(keyRect.x + 24, keyRect.y + 6, keyRect.width - 48, 54);
            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == KeyControl
                && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            if (enter) e.Use();
            GUI.enabled = !client.Busy;
            GUI.SetNextControlName(KeyControl);
            keyDraft = GameUI.TextField(textRect, keyDraft, 512, 30, password: true);
            if (keyDraft.Length == 0)
                GameUI.Label(textRect, "API 키 입력", 30, new Color(Paper.r, Paper.g, Paper.b, 0.5f), TextAnchor.MiddleLeft);
            GUI.enabled = true;

            string message = client.Busy ? "AI를 준비하고 있어요…" : keyError;
            GameUI.Label(new Rect(card.x + 50, card.y + 252, card.width - 100, 64), message, 24,
                keyError.Length == 0 ? Amber : GameUI.Coral, TextAnchor.MiddleCenter, true);
            var connect = new Rect(card.x + 360, card.y + 326, 290, 78);
            if (GameUI.Button(new Rect(card.x + 50, card.y + 326, 290, 78), "선택지로 진행", 32, !client.Busy, 34))
                requestChoices = true;
            bool canConnect = !client.Busy && !string.IsNullOrWhiteSpace(keyDraft);
            if ((GameUI.Button(connect, client.Busy ? "연결 중…" : "이번만 연결", 32, canConnect, 34) || enter) && canConnect)
            {
                saveOnConnect = false;
                submitKey = true;
            }
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
            if (autoConnect && GameUI.Button(new Rect(card.x + 50, card.y + 418, 600, 76),
                "이 PC에 키 저장하고 연결", 32, canConnect, 34))
            {
                saveOnConnect = true;
                submitKey = true;
            }
#endif
            if (focusKey && !client.Busy && Event.current.type == EventType.Repaint)
            {
                GUI.FocusControl(KeyControl);
                focusKey = false;
            }
        }

        /// <summary>글꼴에 기대지 않고 그리는 보내기 화살표.</summary>
        private static void DrawArrow(Vector2 center, Color color)
        {
            Box(new Rect(center.x - 2.5f, center.y - 11, 5, 24), color, 2.5f);
            Matrix4x4 matrix = GUI.matrix;
            for (int side = -1; side <= 1; side += 2)
            {
                GUI.matrix = matrix * Matrix4x4.TRS(new Vector3(center.x, center.y - 11), Quaternion.Euler(0, 0, side * 45), Vector3.one);
                Box(new Rect(-2.5f, -2.5f, 5, 17), color, 2.5f);
            }
            GUI.matrix = matrix;
        }

        private static void Box(Rect rect, Color color, float radius = 0f) => GameUI.Box(rect, color, radius);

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

        private string CompositionText
        {
            get
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                string native = Input.compositionString;
                if (!string.IsNullOrEmpty(native)) return native;
#endif
#if ENABLE_INPUT_SYSTEM
                return composition;
#else
                return "";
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
            else if (imeEnabled == chatFocused) return;
            imeEnabled = chatFocused;
            imeKeyboard.SetIMEEnabled(chatFocused);
#endif
        }

        private void RestoreImeMode()
        {
#if ENABLE_INPUT_SYSTEM
            composition = "";
#endif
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
        private void OnComposition(IMECompositionString value)
        {
            composition = value.ToString();
            compositionFrame = Time.frameCount;
        }

        private void OnCommittedCharacter(char value)
        {
            // 앞 음절의 확정 이벤트가 다음 음절의 조합 이벤트보다 늦게 오는 경우가 있다.
            if (compositionFrame != Time.frameCount || (composition.Length == 1 && composition[0] == value))
                composition = "";
        }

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
