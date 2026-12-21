using System;
using System.Linq;
using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 엄마와 대화해 보는 테스트 화면. 대답을 직접 입력하면 AI가 주장으로 나누고 판정은 MomConversation이 한다.
    /// AI를 끄거나 요청이 실패하면 선택지로 대답한다. 빈 오브젝트에 붙이고 인스펙터에서 집 상태를 정한 뒤 플레이한다.
    /// 씬의 실제 오브젝트와는 아직 연결하지 않는다.
    /// </summary>
    public sealed class MomConversationDebugView : MonoBehaviour
    {
        [Tooltip("엄마가 귀가한 순간 집의 실제 상태")]
        [SerializeField] private MomHouseState house = new MomHouseState();
        [SerializeField] private MomRules rules = new MomRules();
        [Tooltip("플레이를 시작하면 바로 엄마가 귀가한다")]
        [SerializeField] private bool startOnPlay = true;
        [Tooltip("엄마 캐릭터. 정하면 확인할 곳마다 걸어가서 본 뒤에 대화를 이어 간다. 비워 두면 바로 확인한다")]
        [SerializeField] private MomWalker walker;

        [Header("AI")]
        [Tooltip("끄면 선택지로만 대답한다")]
        [SerializeField] private bool useAI = true;
        [SerializeField] private string model = "gpt-6.2-sol";
        [Tooltip("추론 강도. 비워 두면 보내지 않는다. gpt-6.2-sol은 none을 지원하지 않아 low가 가장 빠르다")]
        [SerializeField] private string reasoningEffort = "low";
        [SerializeField, Min(1f)] private float timeoutSeconds = 15f;
        [SerializeField, Min(200)] private int maxOutputTokens = 1000;
        [Tooltip("엄마 대사를 말투 단계에 맞춰 AI가 다시 쓴다. 끄면 정해진 대사를 그대로 쓴다")]
        [SerializeField] private bool rewriteMomLines = true;

        private MomConversation conversation;
        private readonly MomAIClient client = new MomAIClient();
        private int round;
        private string apiKey = "";
        private string draft = "";
        private string status = "";
        private bool showChoices;
        // AI가 다시 쓰는 중인 첫 엄마 대사의 기록 위치. -1이면 가린 대사가 없다.
        private int hiddenFrom = -1;

        // OnGUI 도중에 대화를 바꾸면 레이아웃 단계와 그리기 단계의 컨트롤 수가 달라진다. 다음 Update에서 처리한다.
        private Answer pendingAnswer;
        private string pendingText;
        private bool pendingRestart;
        private Vector2 scroll;
        private GUIStyle label, small, button, field, big;

        private void Awake()
        {
            apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? "";
        }

        private void Start()
        {
            if (startOnPlay) Begin();
        }

        private void OnDisable() => client.Cancel();

        private void Update()
        {
            // 대화가 확인하러 갈 곳을 내면 엄마 캐릭터를 보낸다. 가는 동안은 질문이 없어 입력도 막힌다.
            if (walker != null && conversation != null && conversation.IsWaitingForVisit && !walker.IsWalking)
            {
                int sentRound = round;
                var conv = conversation;
                walker.GoTo(conv.PendingVisit.Value, () =>
                {
                    if (sentRound != round || conversation != conv || !conv.IsWaitingForVisit) return;
                    int from = conv.Log.Count;
                    conv.Arrived();
                    scroll.y = float.MaxValue;
                    RewriteMomLines(from);
                });
            }

            if (pendingRestart)
            {
                pendingRestart = false;
                Begin();
            }
            else if (pendingAnswer != null && conversation?.Current != null && !client.Busy)
            {
                ApplyAnswer(pendingAnswer, "");
            }
            else if (pendingText != null && conversation?.Current != null && !client.Busy)
            {
                SendToAI(pendingText);
            }
            pendingAnswer = null;
            pendingText = null;
        }

        /// <summary>인스펙터의 집 상태로 새 판을 시작한다.</summary>
        public void Begin()
        {
            // 이전 판의 요청은 버린다. 늦게 온 응답이 새 판에 반영되지 않게 판 번호도 올린다.
            // 코루틴은 멈추지 않는다. 중단된 요청을 코루틴이 스스로 정리하게 두기 위해서다.
            client.Cancel();
            round++;
            hiddenFrom = -1;
            // 인스펙터 값을 판 도중에 바꿔도 진행 중인 판이 흔들리지 않게 복사해서 쓴다.
            var snapshot = JsonUtility.FromJson<MomHouseState>(JsonUtility.ToJson(house));
            var rulesCopy = JsonUtility.FromJson<MomRules>(JsonUtility.ToJson(rules));
            if (walker != null) walker.Stop();
            conversation = new MomConversation(snapshot, rulesCopy) { WaitForVisits = walker != null };
            conversation.Start();
            draft = "";
            status = "";
            showChoices = !useAI;
            scroll.y = float.MaxValue;
            RewriteMomLines(0);
        }

        /// <summary>대답을 판정에 넘기고, 그 결과로 나온 엄마 대사를 말투에 맞춰 다시 쓴다.</summary>
        private void ApplyAnswer(Answer answer, string newStatus)
        {
            int from = conversation.Log.Count;
            conversation.Answer(answer);
            status = newStatus;
            draft = "";
            showChoices = !useAI;
            scroll.y = float.MaxValue;
            RewriteMomLines(from);
        }

        private void SendToAI(string text)
        {
            int sentRound = round;
            var question = conversation.Current;
            string body = MomAIProtocol.RequestBody(model, reasoningEffort, maxOutputTokens,
                MomAIProtocol.Instructions(conversation), text);
            status = "엄마가 듣는 중…";

            StartCoroutine(client.Send(apiKey, body, timeoutSeconds,
                json =>
                {
                    // 판이 바뀌었거나 질문이 바뀐 뒤 온 응답은 버린다.
                    if (sentRound != round || conversation.Current != question) return;
                    var reply = Parse<MomAIReply>(json);
                    if (reply == null)
                    {
                        Fail("응답 형식 오류");
                        return;
                    }
                    var result = MomAIProtocol.ToAnswer(reply, text);
                    ApplyAnswer(result.Answer, Describe(result, reply));
                },
                reason =>
                {
                    if (sentRound != round || conversation.Current != question) return;
                    Fail(reason);
                }));

            // 점수와 턴은 그대로 두고 같은 질문을 선택지로 이어 간다.
            void Fail(string reason)
            {
                status = $"AI 실패: {reason}. 선택지로 대답해 주세요.";
                showChoices = true;
            }
        }

        /// <summary>
        /// from 이후 엄마 대사를 말투 단계에 맞춰 AI가 다시 쓰게 한다. 뜻은 판정이 정한 그대로다.
        /// 다시 쓰는 동안은 대사를 가리고, 실패하면 원래 대사를 보여 준다.
        /// </summary>
        private void RewriteMomLines(int from)
        {
            if (!useAI || !rewriteMomLines) return;
            var indices = conversation.MomLinesSince(from);
            if (indices.Count == 0) return;
            var originals = indices.Select(conversation.MomLineAt).ToList();
            int sentRound = round;
            var conv = conversation;
            string body = MomAIProtocol.RequestBody(model, reasoningEffort, maxOutputTokens,
                MomAIProtocol.RewriteInstructions(conv), MomAIProtocol.RewriteInput(originals),
                "mom_lines", MomAIProtocol.RewriteSchema());
            hiddenFrom = indices[0];

            StartCoroutine(client.Send(apiKey, body, timeoutSeconds,
                json =>
                {
                    if (sentRound != round || conversation != conv) return;
                    hiddenFrom = -1;
                    var lines = MomAIProtocol.AcceptRewrite(originals, Parse<MomAIRewrite>(json));
                    for (int i = 0; i < indices.Count; i++) conv.ReplaceMomLine(indices[i], lines[i]);
                    scroll.y = float.MaxValue;
                },
                reason =>
                {
                    if (sentRound != round || conversation != conv) return;
                    hiddenFrom = -1;
                    status = (status.Length > 0 ? status + "\n" : "") + $"말투 바꾸기 실패: {reason}";
                }));
        }

        private static T Parse<T>(string json) where T : class
        {
            try { return JsonUtility.FromJson<T>(json); }
            catch (ArgumentException) { return null; }
        }

        private static string Describe(MomAIResult result, MomAIReply reply)
        {
            string claims = result.Answer.Claims.Count == 0
                ? "주장 없음"
                : string.Join(" / ", result.Answer.Claims.Select(c =>
                    $"{c.Subject} {c.Relation} {c.Object} {c.When} {c.Value} {c.Certainty}"));
            string dropped = result.Dropped > 0 ? $"  (버린 주장 {result.Dropped})" : "";
            string offTopic = reply.offTopic ? "  (주제 밖)" : "";
            string nonsense = !string.IsNullOrEmpty(result.Answer.MissingThing) ? $"  (집에 없는 물건: {result.Answer.MissingThing})"
                : result.Answer.Nonsense ? "  (말이 안 됨)" : "";
            string attitude = result.Answer.Attitude == Attitude.Abusive ? "  (욕설)" : result.Answer.Attitude == Attitude.Rude ? "  (버릇없음)" : "";
            return "[AI 판독] " + claims + dropped + offTopic + nonsense + attitude;
        }

        private void OnGUI()
        {
            if (label == null)
            {
                var font = Font.CreateDynamicFontFromOSFont("Malgun Gothic", 16);
                label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, wordWrap = true };
                small = new GUIStyle(label) { fontSize = 13 };
                button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 16, alignment = TextAnchor.MiddleLeft, wordWrap = true };
                field = new GUIStyle(GUI.skin.textField) { font = font, fontSize = 16 };
                big = new GUIStyle(label) { fontSize = 20, fontStyle = FontStyle.Bold };
            }

            float width = Mathf.Min(760, Screen.width - 24);
            GUILayout.BeginArea(new Rect(12, 12, width, Screen.height - 24), GUI.skin.box);

            if (conversation == null)
            {
                if (GUILayout.Button("엄마 귀가", button)) pendingRestart = true;
                GUILayout.EndArea();
                return;
            }

            GUILayout.Label($"의심도 {conversation.Total}  ·  {ToneName(conversation.Tone)}  ·  답변 {conversation.Budget.Used}/{conversation.Budget.Limit}", big);

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
            var log = conversation.Log;
            for (int i = 0; i < log.Count; i++)
            {
                // 다시 쓰는 중인 엄마 대사는 가린다. 원래 대사가 잠깐 보였다가 바뀌면 어색하다.
                if (hiddenFrom >= 0 && i >= hiddenFrom)
                {
                    GUILayout.Label("엄마: …", label);
                    break;
                }
                GUILayout.Label(log[i], label);
            }
            GUILayout.EndScrollView();

            if (status.Length > 0) GUILayout.Label(status, small);

            if (conversation.Ending != Ending.None)
            {
                GUILayout.Label("엔딩: " + EndingName(conversation.Ending), big);
                if (GUILayout.Button("다시 하기", button)) pendingRestart = true;
            }
            else if (conversation.IsWaitingForVisit)
            {
                GUILayout.Label("엄마가 확인하러 가는 중…", label);
            }
            else if (conversation.Current != null)
            {
                bool choicesOnly = conversation.Current.ChoicesOnly;
                if (choicesOnly) GUILayout.Label("엄마가 선택지로 좁혔어요. 이 중에서 골라 주세요.", small);
                else if (useAI) DrawInput();
                if (showChoices || !useAI || choicesOnly)
                {
                    foreach (var choice in conversation.Current.Choices)
                        if (GUILayout.Button(choice.Text, button) && !client.Busy) pendingAnswer = choice;
                }
                else if (GUILayout.Button("선택지 보기", small)) showChoices = true;
            }

            GUILayout.EndArea();
        }

        private void DrawInput()
        {
            GUI.enabled = !client.Busy;
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OPENAI_API_KEY")))
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("API 키", label, GUILayout.Width(60));
                apiKey = GUILayout.PasswordField(apiKey, '*', field);
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "MomInput"
                && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
            if (enter) e.Use();
            GUI.SetNextControlName("MomInput");
            draft = GUILayout.TextField(draft, MomAIProtocol.MaxInputLength, field, GUILayout.ExpandWidth(true));
            GUILayout.Label($"{draft.Length}/{MomAIProtocol.MaxInputLength}", small, GUILayout.Width(52));
            bool canSend = !client.Busy && !string.IsNullOrWhiteSpace(draft);
            if ((GUILayout.Button("말하기", button, GUILayout.Width(80)) || enter) && canSend)
                pendingText = draft.Trim();
            GUILayout.EndHorizontal();
            GUI.enabled = true;
        }

        private static string ToneName(Tone tone)
        {
            switch (tone)
            {
                case Tone.Angel: return "천사 엄마";
                case Tone.Chilly: return "싸해짐";
                case Tone.Angry: return "화남";
                case Tone.Furious: return "분노";
                case Tone.AboutToExplode: return "폭발 직전";
                default: return "폭발";
            }
        }

        private static string EndingName(Ending ending)
        {
            switch (ending)
            {
                case Ending.Caught: return "들킴";
                case Ending.HalfCaught: return "반쯤 들킴";
                case Ending.Happy: return "해피엔딩";
                case Ending.Confession: return "고백";
                default: return "";
            }
        }
    }
}
