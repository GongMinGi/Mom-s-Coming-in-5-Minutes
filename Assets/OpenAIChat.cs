#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

public sealed class OpenAIChat : MonoBehaviour
{
    const string Endpoint = "https://api.openai.com/v1/responses";
    const int TimeoutSeconds = 30;
    static readonly (string name, string id, bool supportsNone)[] Models =
    {
        ("6.2 Sol", "gpt-6.2-sol", false),
        ("6.3 Astra", "gpt-6.3-astra", false),
        ("6.2 Astra", "gpt-6.2-astra", false),
        ("6.1 Terra", "gpt-6.1-terra", true),
        ("6 Luna", "gpt-6-luna", true)
    };
    static readonly string[] ModelNames = Array.ConvertAll(Models, model => model.name);
    static readonly string[] Efforts = { "low", "medium", "high", "xhigh", "max" };
    static readonly string[] EffortsWithNone = { "none", "low", "medium", "high", "xhigh", "max" };

    int modelIndex = 0;
    string effort = "low";

    [Serializable] class Message { public string role, content; }
    [Serializable] class Reasoning { public string effort; }
    [Serializable] class Request
    {
        public string model;
        public Reasoning reasoning;
        public List<Message> input;
        public bool stream = true;
        public bool store = false;
        // This budget includes reasoning tokens as well as the visible answer.
        public int max_output_tokens = 4096;
    }

    // JsonUtility fills these fields from the Responses API JSON.
#pragma warning disable CS0649
    [Serializable] class Response { public string status; public Output[] output; public Error error; }
    [Serializable] class Output { public Content[] content; }
    [Serializable] class Content { public string type, text, refusal; }
    [Serializable] class Error { public string code, type; }
    [Serializable] class StreamEvent { public string type, delta, code; public Response response; }
#pragma warning restore CS0649

    sealed class ResponseStream : DownloadHandlerScript
    {
        readonly MemoryStream line = new();
        readonly StringBuilder plainJson = new();
        readonly Action<string> append;
        Response final;

        public ResponseStream(Action<string> append) => this.append = append;

        protected override bool ReceiveData(byte[] data, int length)
        {
            // Decode complete SSE lines so a chunk boundary can split a Korean character.
            int start = 0;
            for (int i = 0; i < length; i++)
            {
                if (data[i] != '\n') continue;
                line.Write(data, start, i - start);
                ReadLine();
                start = i + 1;
            }
            if (start < length) line.Write(data, start, length - start);
            return true;
        }

        void ReadLine()
        {
            string value = Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length).TrimEnd('\r');
            line.SetLength(0);
            if (!value.StartsWith("data:", StringComparison.Ordinal))
            {
                // HTTP errors come back as plain JSON, sometimes across multiple lines.
                if (plainJson.Length > 0 || value.TrimStart().StartsWith("{"))
                    plainJson.AppendLine(value);
                return;
            }

            StreamEvent item;
            try { item = JsonUtility.FromJson<StreamEvent>(value.Substring(5).TrimStart()); }
            catch (ArgumentException) { return; }
            switch (item?.type)
            {
                case "response.output_text.delta":
                case "response.refusal.delta":
                    if (!string.IsNullOrEmpty(item.delta)) append(item.delta);
                    break;
                case "response.completed":
                case "response.incomplete":
                case "response.failed":
                    final = item.response;
                    break;
                case "error":
                    final = new Response { status = "failed", error = new Error { code = item.code } };
                    break;
            }
        }

        // Also flush the last line for HTTP errors, which can skip CompleteContent.
        public Response Finish()
        {
            if (line.Length > 0) ReadLine();
            if (plainJson.Length == 0) return final;
            try { return JsonUtility.FromJson<Response>(plainJson.ToString()); }
            catch (ArgumentException) { return null; }
        }
    }

    readonly List<Message> history = new();
    string preview = "";
    string apiKey = "";
    string draft = "";
    string status = "메시지를 입력하고 Enter 또는 전송을 누르세요.";
    bool sending;
    Vector2 scroll;
    GUIStyle label, field, button;

    // API 연결을 시험할 때만 빈 오브젝트에 이 컴포넌트를 직접 붙여 쓴다. 모든 씬에서 자동으로 띄우지 않는다.

    void Awake()
    {
        // Keep the Game view active even when Unity starts with an empty scene.
        if (Camera.main == null) gameObject.AddComponent<Camera>();
        apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY") ?? "";
    }

    void OnGUI()
    {
        if (label == null)
        {
            var font = Font.CreateDynamicFontFromOSFont("Malgun Gothic", 16);
            label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, wordWrap = true, richText = false };
            field = new GUIStyle(GUI.skin.textField) { font = font, fontSize = 16 };
            button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 16 };
        }

        var tint = GUI.color;
        GUI.color = new Color(0.10f, 0.12f, 0.15f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = tint;
        float width = Mathf.Min(720, Screen.width - 24);
        GUILayout.BeginArea(new Rect((Screen.width - width) / 2, 12, width, Screen.height - 24), GUI.skin.box);
        GUI.enabled = !sending;
        GUILayout.BeginHorizontal();
        GUILayout.Label("API Key", label, GUILayout.Width(72));
        apiKey = GUILayout.PasswordField(apiKey, '*', field, GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();

        SelectModel(Choose("GPT", modelIndex, ModelNames, width));
        var options = Models[modelIndex].supportsNone ? EffortsWithNone : Efforts;
        effort = options[Choose("추론", Array.IndexOf(options, effort), options, width)];
        GUI.enabled = true;

        scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
        foreach (var message in history)
            GUILayout.Label((message.role == "user" ? "나  " : "AI  ") + message.content, label);
        if (preview.Length > 0) GUILayout.Label("AI  " + preview, label);
        GUILayout.EndScrollView();

        GUILayout.Label(string.IsNullOrWhiteSpace(apiKey) ? "API 키를 입력하세요." : status, label);
        GUILayout.BeginHorizontal();
        GUI.enabled = !sending;
        GUI.SetNextControlName("Message");
        var e = Event.current;
        bool enter = e.type == EventType.KeyDown && GUI.GetNameOfFocusedControl() == "Message"
            && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter);
        if (enter) e.Use();
        draft = GUILayout.TextField(draft, field, GUILayout.ExpandWidth(true));
        GUI.enabled = !sending && !string.IsNullOrWhiteSpace(apiKey) && !string.IsNullOrWhiteSpace(draft);
        if ((GUILayout.Button("전송", button, GUILayout.Width(70)) || enter) && GUI.enabled)
            StartCoroutine(Send(draft.Trim()));
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    int Choose(string title, int selected, string[] options, float width)
    {
        int columns = width < 560 ? 3 : options.Length;
        GUILayout.BeginHorizontal();
        GUILayout.Label(title, label, GUILayout.Width(72));
        int choice = GUILayout.SelectionGrid(selected, options, columns, button, GUILayout.ExpandWidth(true));
        GUILayout.EndHorizontal();
        return choice;
    }

    void SelectModel(int index)
    {
        modelIndex = index;
        if (!Models[index].supportsNone && effort == "none") effort = "low";
    }

    IEnumerator Send(string text)
    {
        var key = apiKey.Trim();
        if (key.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) >= 0)
        {
            status = "공백 없이 API 키만 입력하세요.";
            yield break;
        }
        var user = new Message { role = "user", content = text };
        var input = new List<Message>(history) { user };
        string json = JsonUtility.ToJson(new Request
        {
            model = Models[modelIndex].id,
            reasoning = new Reasoning { effort = effort },
            input = input
        });
        using var request = new UnityWebRequest(Endpoint, "POST");
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
        preview = "";
        double started = Time.realtimeSinceStartupAsDouble;
        string firstText = "";
        var stream = new ResponseStream(delta =>
        {
            if (preview.Length == 0)
            {
                firstText = $"  첫 글자 {Time.realtimeSinceStartupAsDouble - started:F2}초";
                status = "수신 중…" + firstText;
            }
            preview += delta;
            scroll.y = float.MaxValue;
        });
        request.downloadHandler = stream;
        request.timeout = TimeoutSeconds;
        request.redirectLimit = 0;
        request.SetRequestHeader("Accept", "text/event-stream");
        request.SetRequestHeader("Content-Type", "application/json");
        request.SetRequestHeader("Authorization", "Bearer " + key);
        var operation = request.SendWebRequest();
        sending = true;
        status = "응답 대기 중…";
        yield return operation;
        sending = false;

        if (request.responseCode == 0 || request.result == UnityWebRequest.Result.ConnectionError)
        {
            status = Time.realtimeSinceStartupAsDouble - started >= TimeoutSeconds
                ? $"응답 시간 초과 ({TimeoutSeconds}초)" : "연결 실패  " + request.error;
            yield break;
        }

        Response response = stream.Finish();
        // API error messages can include parts of the key. Show only the error code.
        status = $"HTTP {request.responseCode}" + firstText;
        if (request.result != UnityWebRequest.Result.Success || response?.status == "failed")
        {
            var code = response?.error?.code;
            if (string.IsNullOrEmpty(code)) code = response?.error?.type;
            status += "  " + (string.IsNullOrEmpty(code) ? request.error ?? "응답 실패" : code);
            yield break;
        }
        if (response == null)
        {
            status += "  응답을 끝까지 받지 못했습니다.";
            yield break;
        }

        var reply = new StringBuilder();
        foreach (var item in response.output ?? Array.Empty<Output>())
        foreach (var part in item.content ?? Array.Empty<Content>())
        {
            if (part.type == "output_text") reply.Append(part.text);
            if (part.type == "refusal") reply.Append(part.refusal);
        }
        if (reply.Length == 0) reply.Append(preview);
        if (response.status == "incomplete") status += "  응답이 중간에 종료됐습니다.";
        if (reply.Length == 0)
        {
            status += "  응답 텍스트가 없습니다.";
            yield break;
        }

        history.Add(user);
        history.Add(new Message { role = "assistant", content = reply.ToString() });
        preview = "";
        draft = "";
        scroll.y = float.MaxValue;
    }
}
#endif
