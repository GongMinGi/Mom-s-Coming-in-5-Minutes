using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 엄마 AI 요청 한 번을 보낸다. 스트리밍 없이 완료된 응답만 쓰고, 실패하면 이유만 알려 준다.
    /// 첫 버전은 에디터 테스트용이다. 배포할 때는 키를 빌드에 넣지 말고 서버를 거쳐 요청해야 한다.
    /// </summary>
    public sealed class MomAIClient
    {
        const string Endpoint = "https://api.openai.com/v1/responses";

#pragma warning disable CS0649
        [Serializable] class Response { public string status; public Output[] output; public Error error; }
        [Serializable] class Output { public string type; public Content[] content; }
        [Serializable] class Content { public string type, text, refusal; }
        [Serializable] class Error { public string code, type; }
#pragma warning restore CS0649

        UnityWebRequest active;

        public bool Busy => active != null;

        /// <summary>진행 중인 요청을 버린다. 판을 다시 시작할 때 부른다.</summary>
        public void Cancel()
        {
            active?.Abort();
            active = null;
        }

        /// <summary>요청을 보내고, 성공하면 모델이 돌려준 JSON 문자열을 onText로 넘긴다.</summary>
        public IEnumerator Send(string apiKey, string body, float timeoutSeconds, Action<string> onText, Action<string> onFail)
        {
            string key = (apiKey ?? "").Trim();
            if (key.Length == 0 || key.IndexOfAny(new[] { ' ', '\t', '\r', '\n' }) >= 0)
            {
                onFail("API 키 없음");
                yield break;
            }

            var request = new UnityWebRequest(Endpoint, "POST")
            {
                uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(body)),
                downloadHandler = new DownloadHandlerBuffer(),
                timeout = Mathf.Max(1, Mathf.CeilToInt(timeoutSeconds)),
                redirectLimit = 0
            };
            request.SetRequestHeader("Content-Type", "application/json");
            request.SetRequestHeader("Authorization", "Bearer " + key);
            active = request;

            yield return request.SendWebRequest();

            // 그 사이 Cancel()이 불렸으면 결과를 쓰지 않는다.
            if (active != request)
            {
                request.Dispose();
                yield break;
            }
            active = null;

            try
            {
                if (request.result == UnityWebRequest.Result.ConnectionError)
                {
                    bool timedOut = request.error != null && request.error.IndexOf("time", StringComparison.OrdinalIgnoreCase) >= 0;
                    onFail(timedOut ? "응답 시간 초과" : "연결 실패");
                    yield break;
                }

                Response response = null;
                try { response = JsonUtility.FromJson<Response>(request.downloadHandler.text); }
                catch (ArgumentException) { }

                if (request.result != UnityWebRequest.Result.Success)
                {
                    // 오류 메시지에 키 일부가 들어갈 수 있어 코드만 보여 준다.
                    string code = response?.error?.code ?? response?.error?.type ?? request.error;
                    onFail($"HTTP {request.responseCode} {code}");
                    yield break;
                }
                if (response == null || response.status != "completed")
                {
                    onFail("응답이 완료되지 않음 (" + (response?.status ?? "형식 오류") + ")");
                    yield break;
                }

                string text = null;
                foreach (var item in response.output ?? Array.Empty<Output>())
                    foreach (var part in item.content ?? Array.Empty<Content>())
                    {
                        if (part.type == "refusal")
                        {
                            onFail("AI가 거절함");
                            yield break;
                        }
                        if (part.type == "output_text") text = part.text;
                    }
                if (string.IsNullOrEmpty(text))
                {
                    onFail("응답 텍스트 없음");
                    yield break;
                }

                onText(text);
            }
            finally
            {
                request.Dispose();
            }
        }
    }
}
