using System;
using System.Collections.Generic;

namespace MomsComing.MomAI
{
    /// <summary>의심도 계산에 쓰는 수치. 모두 첫 플레이테스트용 값이다.</summary>
    [Serializable]
    public sealed class MomRules
    {
        public int askThreshold = 20;
        public int halfCaughtThreshold = 30;
        public int caughtThreshold = 100;
        public int requiredScore = 35;
        public int contradictionPenalty = 35;
        public int repeatEvadePenalty = 10;
        public int rudePenalty = 10;
        public int abusivePenalty = 20;
        // 이 횟수만큼 버릇없게 대답하면 점수와 상관없이 들킨다.
        public int rudeStrikesToCatch = 3;
        // 한 판에 이 횟수만큼 말을 돌리면(회피) 점수와 상관없이 들킨다.
        public int evadeStrikesToCatch = 3;
        public int maxAnswersPerIssue = 3;
        public int maxAnswersPerContradiction = 2;
        public int baseAnswers = 6;
        public int extensionAnswers = 2;
        public int maxAnswers = 10;
        public int extraVisits = 1;
    }

    public sealed class IssueState
    {
        public IssueId Id;
        public int Score;
        public bool Resolved;
        public int Asked;
        public int Evades;
        public Verdict LastVerdict;
        /// <summary>이 의문으로 이미 한 질문들. 같은 말을 되풀이하지 않기 위해 쓴다.</summary>
        public readonly HashSet<string> AskedLines = new HashSet<string>();

        public bool IsOpen => Score > 0 && !Resolved;
    }

    public sealed class Contradiction
    {
        public int Id;
        public string Line;
        public IssueId Issue;
        /// <summary>관찰과 진술의 모순이면 true, 진술 두 개의 모순이면 false</summary>
        public bool FromObservation;
        /// <summary>진술 두 개의 모순에서 나중에 한 말. 정정하면 기록에서 지운다.</summary>
        public Claim Later;
        public Claim Earlier;
        public bool Cancelled;
        public int Asked;
        public int Evades;
    }

    /// <summary>
    /// 의심도 = 열린 의문 점수 + 확인된 모순 + 반복 회피.
    /// 의문 점수는 엄마가 본 관찰에서 매번 다시 계산하므로 같은 것을 여러 번 봐도 한 번만 오른다.
    /// </summary>
    public sealed class MomSuspicion
    {
        private readonly MomRules rules;
        private readonly HashSet<Obs> seen = new HashSet<Obs>();
        private readonly Dictionary<IssueId, IssueState> issues = new Dictionary<IssueId, IssueState>();
        private readonly List<Contradiction> contradictions = new List<Contradiction>();
        private int evadePenalty;
        private int attitudePenalty;
        private bool abusiveEnding;

        /// <summary>Final gameplay score captured when Mom arrives. Never below zero.</summary>
        public int InitialSuspicion { get; private set; }

        /// <summary>
        /// Seed Mom's initial mood from gameplay. This is an evidence floor so an
        /// already-recorded broken pot is not charged again when Mom sees the same pot.
        /// Conversation attitude, evasion and contradiction penalties still add normally.
        /// </summary>
        public void SetInitialSuspicion(int value) => InitialSuspicion = Math.Max(0, value);

        /// <summary>버릇없거나 욕한 대답 횟수</summary>
        public int RudeStrikes { get; private set; }

        /// <summary>한 판 동안 말을 돌린(회피한) 횟수</summary>
        public int Evades { get; private set; }
        private bool confessed;

        public MomSuspicion(MomRules rules)
        {
            this.rules = rules;
            foreach (IssueId id in Enum.GetValues(typeof(IssueId)))
                issues[id] = new IssueState { Id = id };
        }

        /// <summary>계기 흔적이 계기 주장과 맞았는지. 털이 같이 있어야 점수가 내려간다.</summary>
        public bool TriggerConfirmed { get; private set; }

        public IReadOnlyCollection<Obs> Seen => seen;
        public IEnumerable<IssueState> Issues => issues.Values;
        public IReadOnlyList<Contradiction> Contradictions => contradictions;
        public IssueState this[IssueId id] => issues[id];
        public bool Has(Obs obs) => seen.Contains(obs);

        public int Total
        {
            get
            {
                if (abusiveEnding) return 100;
                long evidence = 0;
                foreach (var issue in issues.Values)
                    if (issue.IsOpen) evidence += Math.Max(0, issue.Score);
                long sum = Math.Max(InitialSuspicion, evidence) + evadePenalty + attitudePenalty;
                foreach (var c in contradictions)
                    if (!c.Cancelled) sum += rules.contradictionPenalty;
                return (int)Math.Max(0L, Math.Min(sum, Math.Max(0, rules.caughtThreshold)));
            }
        }

        public Tone Tone => ToneOf(Total);
        public int Limit => rules.caughtThreshold;

        public static Tone ToneOf(int total)
        {
            if (total >= 100) return Tone.Explode;
            if (total >= 80) return Tone.AboutToExplode;
            if (total >= 50) return Tone.Furious;
            if (total >= 30) return Tone.Angry;
            if (total >= 20) return Tone.Chilly;
            return Tone.Angel;
        }

        /// <summary>다른 식물이 심겨 있는 의문. 어떤 설명으로도 풀리지 않고, 묻는 횟수 제한 없이 끝까지 묻는다.</summary>
        public static bool IsRelentless(IssueId id) => id == IssueId.Plant || id == IssueId.ReplantedPot;

        public bool IsRequired(IssueState issue) =>
            issue.IsOpen && (issue.Score >= rules.requiredScore || (IsRelentless(issue.Id) && issue.Score > 0)
                // 털과 계기까지 맞춘 고양이 이야기는 목격 질문까지 마저 묻는다. 마지막 단계를 못 물어 끝나지 않게 하기 위해서다.
                || (issue.Id == IssueId.Pot && TriggerConfirmed && Has(Obs.FurAtPot)));

        /// <summary>엄마가 새로 본 것을 기록한다. 새로 기록된 관찰만 돌려준다.</summary>
        public List<Obs> See(IEnumerable<Obs> observations)
        {
            var added = new List<Obs>();
            foreach (var obs in observations)
                if (seen.Add(obs)) added.Add(obs);
            Recompute();
            return added;
        }

        public void ConfirmTrigger()
        {
            TriggerConfirmed = true;
            Recompute();
        }

        public void Resolve(IssueId id)
        {
            if (!IsRelentless(id)) issues[id].Resolved = true;
        }

        /// <summary>
        /// 모순을 기록한다. 같은 말로 생긴 모순이 이미 살아 있으면 새로 더하지 않는다(같은 모순은 +35 한 번).
        /// 새로 기록했으면 true를 돌려준다.
        /// </summary>
        public bool AddContradiction(IssueId issue, string line, bool fromObservation,
            Claim earlier = null, Claim later = null)
        {
            foreach (var existing in contradictions)
                if (!existing.Cancelled && existing.Later != null && later != null
                    && existing.Later.Key == later.Key && existing.Later.Value == later.Value)
                    return false;

            var c = new Contradiction
            {
                Id = contradictions.Count,
                Issue = issue,
                Line = line,
                FromObservation = fromObservation,
                Earlier = earlier,
                Later = later
            };
            contradictions.Add(c);
            return true;
        }

        public void Cancel(Contradiction c) => c.Cancelled = true;

        /// <summary>버릇없는 대답에 벌점을 준다. 고백해도 남는다.</summary>
        public void AddAttitude(Attitude attitude)
        {
            if (attitude == Attitude.Normal) return;
            RudeStrikes++;
            if (attitude == Attitude.Abusive)
            {
                abusiveEnding = true;
                return;
            }
            attitudePenalty += rules.rudePenalty;
        }

        /// <summary>같은 질문에 두 번째 회피부터 벌점을 준다.</summary>
        public void AddEvade(ref int evades)
        {
            Evades++;
            evades++;
            if (evades >= 2) evadePenalty += rules.repeatEvadePenalty;
        }

        /// <summary>
        /// 고백: 엄마가 모든 잘못을 알게 된 것으로 보고 다시 계산한다.
        /// 숨긴 것까지 더하고, 해소했던 의문도 다시 연다. 털은 의미가 없어진다. 모순과 회피 벌점은 남는다.
        /// </summary>
        public void Confess(MomHouseState truth)
        {
            confessed = true;
            foreach (var obs in MomPerception.SeeEverything(truth)) seen.Add(obs);
            foreach (var issue in issues.Values) issue.Resolved = false;
            Recompute();
        }

        private void Recompute()
        {
            foreach (var issue in issues.Values)
                issue.Score = StartScore(issue.Id);
        }

        private int StartScore(IssueId id)
        {
            switch (id)
            {
                case IssueId.Pot:
                    if (Has(Obs.PotBroken))
                    {
                        if (confessed || !Has(Obs.FurAtPot)) return 60;
                        return TriggerConfirmed ? 25 : 45;
                    }
                    if (Has(Obs.PotMissing) || Has(Obs.ShardsWorkbench)) return 50;
                    return Has(Obs.Soil) ? 20 : 0;
                case IssueId.Plant:
                    return Has(Obs.PlantOff) ? 30 : 0;
                case IssueId.Glue:
                    return Has(Obs.Glue) ? 30 : 0;
                case IssueId.Color:
                    return Has(Obs.ColorOff) || Has(Obs.PaintBack) ? 20 : 0;
                case IssueId.Veranda:
                    return Has(Obs.VerandaEmpty) ? 35 : 0;
                case IssueId.Pilea:
                    return Has(Obs.PileaFound) ? 40 : 0;
                case IssueId.Shards:
                    return Has(Obs.ShardsFound) || Has(Obs.ShardsByVacuum) ? 40 : 0;
                case IssueId.ReplantedPot:
                    return Has(Obs.SoilPotPlanted) ? 30 : 0;
                default:
                    return 0;
            }
        }
    }

    /// <summary>
    /// 한 판의 답변 횟수. 기본 6번을 다 쓴 뒤 한 번도 묻지 않은 필수 의문이 남으면
    /// 그 의문에만 쓸 수 있는 2번을 더 준다. 의문 하나는 한 번만 연장되고 전체 상한은 10번이다.
    /// </summary>
    public sealed class MomAnswerBudget
    {
        private readonly MomRules rules;
        private readonly Dictionary<string, int> extensions = new Dictionary<string, int>();

        public MomAnswerBudget(MomRules rules) => this.rules = rules;

        public int Used { get; private set; }
        public int Limit => Math.Min(rules.maxAnswers, rules.baseAnswers + extensions.Count * rules.extensionAnswers);

        public bool CanAsk(string key, bool required, bool neverAsked)
        {
            if (Used >= rules.maxAnswers) return false;
            if (Used < rules.baseAnswers) return true;
            if (extensions.TryGetValue(key, out int left)) return left > 0;
            // 상한은 맨 위에서 이미 확인했다. 연장분이 상한에 걸리면 남은 만큼만 쓴다.
            return required && neverAsked;
        }

        public void Consume(string key, bool required, bool neverAsked)
        {
            if (!CanAsk(key, required, neverAsked))
                throw new InvalidOperationException($"No answers left for {key}.");
            if (Used >= rules.baseAnswers)
            {
                if (!extensions.ContainsKey(key)) extensions[key] = rules.extensionAnswers;
                extensions[key]--;
            }
            Used++;
        }
    }
}
