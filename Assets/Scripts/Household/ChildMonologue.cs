using System;
using System.Collections.Generic;
using MomsComing;
using UnityEngine;

namespace Home
{
    public enum HintLevel
    {
        [InspectorName("힌트 없음")] None,
        [InspectorName("운만 떼기")] Vague,
        [InspectorName("막히면 조금 더")] Full
    }

    internal enum Thought
    {
        HoldShard, AssembleLoose, TwinPot, HoldFur,
        UnderSofa, MissingShards, HoldTreat, HoldPlant, HoldLaundry, EmptyDustpan
    }

    /// <summary>
    /// House의 안내 문구를 한곳에서 정한다. 화면에는 조작 키와 짧은 동작만 남기고,
    /// 무엇에 쓰는 물건인지는 아이의 독백으로 넌지시 알려 준다.
    /// </summary>
    [Serializable]
    public sealed class ChildMonologue
    {
        [Tooltip("운만 떼기는 오래 바라본 대상만, 막히면 조금 더는 손에 든 단서까지 알려 준다.")]
        public HintLevel level = HintLevel.Full;
        [Min(1f)] public float noticeSeconds = 2.5f;
        [Min(1f)] public float heldSeconds = 6f;
        [Min(1f)] public float lineSeconds = 5f;

        static readonly Dictionary<Thought, string> Lines = new()
        {
            [Thought.HoldShard] = "탁자에 맞춰 볼까?",
            [Thought.AssembleLoose] = "붙일 게 필요한데…",
            [Thought.TwinPot] = "거실 화분이랑 똑같네?",
            [Thought.HoldFur] = "털이 있으면 믿어 줄까?",
            [Thought.UnderSofa] = "여기 밀어 넣으면 엄마한텐 안 보이겠지?",
            [Thought.MissingShards] = "아직 빈 데가 있네. 조각이 어디까지 튀었지?",
            [Thought.HoldTreat] = "살금살금 가서 츄르를 내밀어 볼까?",
            [Thought.HoldPlant] = "뿌리가 다 보이네. 빈 화분 없나?",
            [Thought.HoldLaundry] = "다 말랐네! 빨래통이 어디 있더라?",
            [Thought.EmptyDustpan] = "쓰레기통에 비워야 진짜 끝이지!"
        };

        /// <summary>상호작용 이름을 화면에 보일 짧은 동작으로 바꾼다. 뜻이 드러나는 행동은 키만 보인다.</summary>
        internal static string Label(string prompt)
        {
            if (string.IsNullOrEmpty(prompt) || !prompt.StartsWith("[E]", StringComparison.Ordinal)) return null;
            if (prompt.StartsWith("[E] 서랍에 화분 조각 숨기기", StringComparison.Ordinal)) return "[E] 넣기";
            return prompt switch
            {
                "[E] 열기" or "[E] 닫기" => prompt,
                "[E] 본드 줍기" or "[E] 화분 조각 줍기" or "[E] 식물 줍기" or "[E] 고양이 털 회수하기" => "[E] 줍기",
                "[E] 화분 들기" or "[E] 쓰레받이와 빗자루 들기" or "[E] 츄르 집기" => "[E] 들기",
                "[E] 화분 놓기" or "[E] 화분 조각 놓기" or "[E] 고양이 털 놓기" => "[E] 놓기",
                "[E] 화분 바닥에 놓기" or "[E] 식물 바닥에 놓기" or "[E] 화분 조각 바닥에 놓기" or
                    "[E] 쓰레받이 반납" => "[E] 내려놓기",
                "[E] 서랍의 화분 조각 꺼내기" or "[E] 소파 밑 화분 조각 꺼내기" or "[E] 츄르 꺼내기" => "[E] 꺼내기",
                "[E] 화분 조립" => "[E] 맞춰 보기",
                "[E] 식물 뽑기" => "[E] 뽑기",
                "[E] 심기" => "[E] 심기",
                "[E] 츄르 반납" or "[E] 빨래통에 넣기" => "[E] 넣기",
                "[E] 츄르 주기" => "[E] 내밀기",
                "[E] 지금 잡기!" => "[E] 지금!",
                "[E] 잡기 시도하기" => "[E] 잡기",
                "[E] 고양이 털 버리기" => "[E] 버리기",
                "[E] 빨래 걷기" => "[E] 걷기",
                "[E] 옷걸이에 걸기" => "[E] 걸기",
                "[E] 쓰레기 담기" or "[E] 흙 담기" => "[E] 쓸기",
                "[E] 쓰레기통에 비우기" => "[E] 비우기",
                "[E] 로봇청소기 켜기" => "[E] 켜기",
                "[E] 로봇청소기 멈추기" => "[E] 멈추기",
                _ => "[E]"
            };
        }

        // 조작이 막힌 이유는 대사 대신 조준점 아래에 짧게 표시한다.
        internal static string Feedback(string prompt) => prompt switch
        {
            "탁자에 다른 화분의 조각이 있습니다" => "다른 화분 조각",
            "쓰레받이가 필요합니다" => "쓰레받이 필요",
            "쓰레받이가 가득 찼습니다" => "쓰레받이 가득 참",
            "흙이 쏟아지는 중입니다" => "흙이 쏟아지는 중",
            "바닥에 내려놓을 공간이 필요합니다" => "놓을 공간 부족",
            "서랍이 가득 찼습니다 (2 / 2)" => "서랍 가득 참",
            _ => null
        };

        readonly HashSet<Thought> said = new();
        Thought? candidate;
        float since, shownAt, visibleUntil, quietUntil;
        string line;
        internal string Current => Time.time < visibleUntil ? line : null;

        internal void Tick(Thought? noticed, Thought? carried)
        {
            float now = Time.time;
            Thought? next = level == HintLevel.None ? null :
                noticed ?? (level == HintLevel.Full ? carried : null);
            if (next != candidate) { candidate = next; since = now; }
            if (!next.HasValue || now < quietUntil || now - since < (noticed.HasValue ? noticeSeconds : heldSeconds)
                || !said.Add(next.Value)) return;
            line = Lines[next.Value];
            shownAt = now;
            visibleUntil = now + lineSeconds;
            quietUntil = visibleUntil + 10f;
        }

        internal void Draw(float centerX, float height)
        {
            if (Current == null) return;

            // 말풍선 아래 중앙을 기준으로 이름표와 본문을 함께 띄운다.
            const float rise = .18f, settle = .14f;
            float elapsed = Time.time - shownAt;
            float scale = elapsed < rise
                ? Mathf.SmoothStep(.78f, 1.05f, elapsed / rise)
                : Mathf.SmoothStep(1.05f, 1f, (elapsed - rise) / settle);
            float offset = Mathf.SmoothStep(24f, 0f, elapsed / rise);
            var origin = new Vector3(centerX, height - 70f + offset, 0f);
            var matrix = GUI.matrix;
            var color = GUI.color;
            try
            {
                GUI.matrix = matrix * Matrix4x4.TRS(origin, Quaternion.identity, Vector3.one * scale);
                GUI.color = color * new Color(1f, 1f, 1f, Mathf.Clamp01(elapsed / .1f));
                GameUI.Speech(0f, 0f, 1100f, "아이", line, 36f);
            }
            finally
            {
                GUI.matrix = matrix;
                GUI.color = color;
            }
        }
    }
}
