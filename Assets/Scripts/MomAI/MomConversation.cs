using System;
using System.Collections.Generic;
using System.Linq;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 엄마가 귀가한 뒤 루틴, 질문, 확인 방문, 엔딩을 진행한다.
    /// 판정과 점수는 모두 여기서 정한다. 나중에 AI를 붙여도 AI는 주장만 뽑고 판정은 이 클래스가 한다.
    /// </summary>
    public sealed class MomConversation
    {
        private sealed class Check
        {
            public Place Place;
            public IssueId Issue;
            public Claim Expected;
            /// <summary>이미 본 곳이라 다시 가지 않고 기억과 대조만 한다.</summary>
            public bool FromMemory;
        }

        private readonly MomHouseState truth;
        private readonly MomRules rules;
        private Queue<RoutineStep> routine = new Queue<RoutineStep>();
        private readonly Queue<Check> checks = new Queue<Check>();
        private readonly HashSet<Place> checkedPlaces = new HashSet<Place>();
        private readonly List<Claim> claims = new List<Claim>();
        private readonly HashSet<IssueId> lastWasGuess = new HashSet<IssueId>();
        private readonly List<string> log = new List<string>();
        private int visitsLeft;
        // 닫힌 창문으로 바람·새 이야기를 했는데 방이 서늘해서 엄마가 설명을 기다리는 중인 주장
        private Claim windowStory;
        // 지금 판정 중인 대답의 주장들. 한 대답 안에서 주장 순서와 상관없이 판정하기 위해 둔다.
        private List<Claim> currentSaid = new List<Claim>();

        public MomConversation(MomHouseState truth, MomRules rules = null)
        {
            this.truth = truth ?? throw new ArgumentNullException(nameof(truth));
            this.rules = rules ?? new MomRules();
            Suspicion = new MomSuspicion(this.rules);
            Budget = new MomAnswerBudget(this.rules);
            visitsLeft = this.rules.extraVisits;
        }

        public MomSuspicion Suspicion { get; }
        public MomAnswerBudget Budget { get; }
        public Question Current { get; private set; }
        public Ending Ending { get; private set; }
        public bool Confessed { get; private set; }
        public IReadOnlyList<string> Log => log;
        public IReadOnlyList<Claim> Claims => claims;
        public int Total => Suspicion.Total;
        public Tone Tone => Suspicion.Tone;

        /// <summary>마지막 대답에 엄마가 경고했는지(버릇없음, "한 번만 더 말 돌려 봐"). 몸짓과 표정이 위협으로 바뀐다.</summary>
        public bool Warned { get; private set; }
        public Verdict LastVerdict { get; private set; }

        /// <summary>
        /// 켜면 직접 가서 보는 확인마다 대화를 멈추고 <see cref="PendingVisit"/>로 갈 곳을 알린다.
        /// 엄마 캐릭터가 도착하면 <see cref="Arrived"/>를 불러 이어 간다. 끄면 지금처럼 바로 결과가 나온다.
        /// </summary>
        public bool WaitForVisits { get; set; }
        /// <summary>현관에 들어오며 이미 인사했으면 대화에서 다시 인사하지 않는다 (집 장면).</summary>
        public bool GreetedAtDoor { get; set; }

        /// <summary>엄마가 걸어가서 확인해야 하는 곳. null이면 기다리는 방문이 없다.</summary>
        public Place? PendingVisit { get; private set; }

        public bool IsWaitingForVisit => PendingVisit.HasValue;

        /// <summary>
        /// 엄마 캐릭터가 지금 해야 할 행동. 어디로 가서 무엇을 하는지 실행 레이어(MomActionDirector)가 읽는다.
        /// 판정에는 쓰지 않는다.
        /// </summary>
        public MomAction? PendingAction
        {
            get
            {
                if (!PendingVisit.HasValue) return null;
                var place = PendingVisit.Value;
                bool laundry = pendingRoutine == RoutineStep.Laundry
                    || (place == Place.Veranda && pendingCheck != null && routine.Contains(RoutineStep.Laundry));
                var kind = pendingRoutine == RoutineStep.Clean ? MomActionKind.RunVacuum
                    : laundry ? MomActionKind.ResumeRoutine
                    : place == Place.Sofa || place == Place.TrashCan ? MomActionKind.Search
                    : place == Place.Veranda ? MomActionKind.MoveTo
                    : MomActionKind.Inspect;
                return new MomAction(kind, place, pendingRoutine, laundry, pendingCheck?.Issue);
            }
        }

        // 도착하면 이어 할 일: 확인 방문이나 루틴 한 단계 중 하나다.
        private Check pendingCheck;
        private RoutineStep? pendingRoutine;

        /// <summary>00:00 귀가. 첫 질문이 나오거나 엔딩이 날 때까지 진행한다.</summary>
        public void Start()
        {
            if (routine.Count > 0 || Ending != Ending.None || log.Count > 0)
                throw new InvalidOperationException("Already started.");
            routine.Enqueue(RoutineStep.Entrance);
            routine.Enqueue(RoutineStep.LivingRoom);
            routine.Enqueue(RoutineStep.Clean);
            // 엄마는 나갈 때 빨래가 널려 있던 걸 기억한다. 이미 걷혀 있어도 가 보기 전에는 모른다.
            routine.Enqueue(RoutineStep.Laundry);
            if (!GreetedAtDoor) Say("(현관 문이 열린다) 엄마 왔다~");
            Advance();
        }

        public void Answer(Answer answer)
        {
            if (Current == null || Ending != Ending.None) throw new InvalidOperationException("No question to answer.");
            var q = Current;
            Current = null;
            Warned = false;
            bool laundryReply = q.Key == LaundryKey;
            if (!laundryReply) Spend(q);
            log.Add("나: " + answer.Text);

            // 욕설은 일반 주장 판정보다 우선하여 즉시 배드 엔딩으로 처리한다.
            if (answer.Attitude == Attitude.Abusive)
            {
                Suspicion.AddAttitude(Attitude.Abusive);
                Say("너 지금 엄마한테 무슨 말을 하는 거야? 됐어, 더 들을 필요도 없어.");
                End(Ending.Caught);
                return;
            }

            // 말이 안 되는 변명이면 엄마가 바로 혼낸다. 주장이 없으니 아래 판정에서 회피로 세진다.
            if (!string.IsNullOrEmpty(answer.MissingThing)) Say(MomChoiceBook.MissingThingLine(answer.MissingThing));
            else if (answer.Nonsense) Say("무슨 말도 안 되는 소리야? 엄마를 바보로 알아?");

            // 태도는 무엇을 말했는지와 따로 본다. 버릇없게 굴면 바로 한마디 하고 벌점을 준다.
            if (answer.Attitude != Attitude.Normal)
            {
                Suspicion.AddAttitude(answer.Attitude);
                Warned = true;
                Say(MomChoiceBook.AttitudeLine(answer.Attitude, Suspicion.RudeStrikes, rules.rudeStrikesToCatch));
            }

            if (laundryReply)
            {
                ReplyToLaundry(answer);
                Advance();
                return;
            }

            LastVerdict = Judge(q, answer);
            if (LastVerdict == Verdict.Evade && Suspicion.Evades == rules.evadeStrikesToCatch - 1)
            {
                Warned = true;
                Say("한 번만 더 말 돌려 봐.");
            }
            if (LastVerdict == Verdict.Confession)
            {
                Confess();
                return;
            }
            Advance();
        }

        private void Spend(Question q)
        {
            if (q.ContradictionId >= 0)
            {
                var c = Suspicion.Contradictions[q.ContradictionId];
                Budget.Consume(q.Key, true, c.Asked == 0);
                c.Asked++;
            }
            else
            {
                var issue = Suspicion[q.Issue.Value];
                Budget.Consume(q.Key, Suspicion.IsRequired(issue), issue.Asked == 0);
                issue.Asked++;
            }
        }

        // ---------------- 판정 ----------------

        private Verdict Judge(Question q, Answer answer)
        {
            // 원문 인용을 채운 복사본을 기록한다. 선택지의 주장 객체를 여러 판이 같이 쓰지 않게 하기 위해서다.
            var said = answer.Claims.Where(c => c != null).Select(c => c.Clone(answer.Text)).ToList();
            currentSaid = said;

            if (said.Any(IsConfession)) return Verdict.Confession;

            Contradiction asked = q.ContradictionId >= 0 ? Suspicion.Contradictions[q.ContradictionId] : null;
            IssueId issue = asked?.Issue ?? q.Issue.Value;

            if (said.Count == 0 || said.All(c => c.Certainty == Certainty.Unknown))
            {
                if (asked != null) Suspicion.AddEvade(ref asked.Evades);
                else Suspicion.AddEvade(ref Suspicion[issue].Evades);
                return Mark(issue, Verdict.Evade, false);
            }

            // 진술 두 개의 모순을 짚은 질문: 앞서 한 말과 부딪히지 않는 말로 고치면 취소한다.
            if (asked != null && !asked.FromObservation)
            {
                bool stillConflicts = said.Any(c => Conflicts(c, asked.Earlier));
                if (!stillConflicts)
                {
                    claims.Remove(asked.Later);
                    Suspicion.Cancel(asked);
                    Record(said);
                    Say("그래, 그런 뜻이었구나.");
                    return Mark(issue, Verdict.Resolve, false);
                }
            }

            // 앞서 한 말과 부딪히는 대답이면 같은 대답 속 목격담은 믿지 않는다.
            bool contradicts = said.Any(c => claims.Any(e => Conflicts(c, e)));
            Verdict verdict = Verdict.Unverified;
            foreach (var claim in said)
            {
                var v = JudgeClaim(claim, issue, asked, contradicts);
                if (Rank(v) > Rank(verdict)) verdict = v;
            }
            Record(said);
            if (!contradicts && issue == IssueId.Pot && CreditEarlierWitness()) verdict = Verdict.Resolve;
            bool guess = said.Any(c => c.Certainty == Certainty.Guess) && verdict == Verdict.Unverified;
            return Mark(issue, verdict, guess);
        }

        private Verdict JudgeClaim(Claim claim, IssueId issue, Contradiction asked, bool contradicts)
        {
            // 앞서 확실하게 한 말과 같은 칸인데 값이 다르면 모순이다.
            if (claim.IsAsserted)
            {
                var earlier = claims.FirstOrDefault(c => Conflicts(claim, c));
                if (earlier != null)
                {
                    bool added = Suspicion.AddContradiction(issue, ContradictionLine(earlier), false, earlier, claim);
                    return added ? Verdict.Contradiction : Verdict.Unverified;
                }
            }

            // "내가 창문 닫았어": 방이 서늘하면 닫힌 창문 이야기를 납득한다. 서늘하지 않으면 믿지 않는다.
            if (IsCloseWindow(claim))
            {
                if (windowStory != null && Suspicion.Has(Obs.RoomChilly))
                    return AcceptTrigger(asked, "아, 그래서 방이 서늘했구나. 많이 놀랐겠네.");
                if (!Suspicion.Has(Obs.RoomChilly) && Suspicion.Has(Obs.WindowClosed) && Suspicion.Contradictions.Any(c => !c.Cancelled
                        && c.Later != null && (c.Later.Object == Vocab.Bird || c.Later.Object == Vocab.Wind)))
                    Say("닫았다고? 방이 하나도 안 서늘한데?");
                return Verdict.Unverified;
            }

            // 고양이가 흥분한 계기: 거실 흔적과 맞아야 인정한다.
            if (claim.Subject == Vocab.Cat && claim.Relation == Relation.ReactedTo && claim.IsAsserted)
                return JudgeTrigger(claim, asked);

            // 사고 직후 목격: 털과 계기가 모두 확인됐을 때만 고양이 탓이 풀린다.
            if (IsWitness(claim) && issue == IssueId.Pot && !contradicts)
            {
                if (Suspicion.Has(Obs.FurAtPot) && Suspicion.TriggerConfirmed)
                {
                    Suspicion.Resolve(IssueId.Pot);
                    Say("에휴, 많이 놀랐겠네. 조각 밟지 않게 조심해.");
                    return Verdict.Resolve;
                }
                return Verdict.Unverified;
            }

            // "뒤쪽도 봐 봐": 화분을 돌려 뒷면을 본다. 이동이 아니므로 추가 방문을 쓰지 않는다.
            if (claim.Object == Vocab.Normal && claim.Relation == Relation.LookedLike && issue == IssueId.Color)
            {
                if (checkedPlaces.Add(Place.PotBack))
                    checks.Enqueue(new Check { Place = Place.PotBack, Issue = IssueId.Color });
                return Verdict.Unverified;
            }

            // 장소와 물건을 특정한 말은 직접 가서 확인한다.
            // 지금은 베란다에서 확인할 수 있는 물건(필레아 테라코타 화분, 몬스테라)만 확인하러 간다.
            if (claim.Relation == Relation.IsAt && claim.IsAsserted
                && (claim.Object == Vocab.Veranda || claim.Object == Vocab.VerandaShelf)
                && (claim.Subject == Vocab.ClayPot || claim.Subject == Vocab.Monstera))
            {
                PlanVisit(Place.Veranda, issue, claim);
                return Verdict.Unverified;
            }

            // 소파나 쓰레기통을 가리키는 말은 그곳을 뒤지게 만든다.
            if (claim.Object == Vocab.Sofa) PlanVisit(Place.Sofa, issue, null);
            else if (claim.Object == Vocab.TrashCan) PlanVisit(Place.TrashCan, issue, null);

            return Verdict.Unverified;
        }

        private Verdict JudgeTrigger(Claim claim, Contradiction asked)
        {
            Obs support, against;
            switch (claim.Object)
            {
                case Vocab.RobotVacuum: support = Obs.VacuumNearPot; against = Obs.VacuumDocked; break;
                case Vocab.Bird: support = Obs.WindowOpen; against = Obs.WindowClosed; break;
                case Vocab.Wind: support = Obs.WindowOpen; against = Obs.WindowClosed; break;
                case Vocab.CatToy: support = Obs.ToyNearPot; against = Obs.ToyInBasket; break;
                default: return Verdict.Unverified;
            }

            // 청소기는 놓인 자리만으로는 믿지 않는다. 엄마가 오늘 실제로 돌았는지 확인한다.
            if (claim.Object == Vocab.RobotVacuum && Suspicion.Has(Obs.VacuumNearPot))
            {
                if (Suspicion.Has(Obs.VacuumRan)) return AcceptTrigger(asked, "아… 그래서 놀랐구나.");
                if (Suspicion.Has(Obs.VacuumNeverRan))
                    return Suspicion.AddContradiction(IssueId.Pot, "청소기 오늘 한 번도 안 돌았다니까?", true, null, claim)
                        ? Verdict.Contradiction : Verdict.Unverified;
                if (checkedPlaces.Add(Place.Vacuum))
                {
                    checks.Enqueue(new Check { Place = Place.Vacuum, Issue = IssueId.Pot, Expected = claim });
                    Say("청소기가 혼자 돌았다고? 어디 보자.");
                }
                return Verdict.Unverified;
            }

            if (Suspicion.Has(support)) return AcceptTrigger(asked, "아… 그래서 놀랐구나.");

            // 창문은 닫혀 있지만 한 번 열었던 흔적(서늘한 방)이 있으면 모순으로 잡지 않고 설명을 기다린다.
            bool windowTrigger = claim.Object == Vocab.Bird || claim.Object == Vocab.Wind;
            if (windowTrigger && Suspicion.Has(against) && Suspicion.Has(Obs.RoomChilly))
            {
                if (currentSaid.Any(IsCloseWindow)) return AcceptTrigger(asked, "아, 그래서 방이 서늘했구나. 많이 놀랐겠네.");
                windowStory = claim;
                Say("창문은 닫혀 있는데? …근데 방이 좀 서늘하긴 하네.");
                return Verdict.Unverified;
            }
            if (Suspicion.Has(against))
            {
                string line = claim.Object == Vocab.RobotVacuum ? "청소기는 저기 꽂혀 있는데?"
                    : claim.Object == Vocab.Bird ? "창문 닫혀 있는데? 방도 하나도 안 서늘하고."
                    : claim.Object == Vocab.Wind ? "창문 닫혀 있는데 무슨 바람이야? 방도 하나도 안 서늘한데."
                    : "장난감은 바구니에 있는데?";
                return Suspicion.AddContradiction(IssueId.Pot, line, true, null, claim)
                    ? Verdict.Contradiction : Verdict.Unverified;
            }
            return Verdict.Unverified;
        }

        /// <summary>계기를 인정한다. 털이 있으면 45 → 25가 되고, 관찰과 맞지 않던 계기의 모순도 풀린다.</summary>
        private Verdict AcceptTrigger(Contradiction asked, string reaction)
        {
            bool hadFur = Suspicion.Has(Obs.FurAtPot);
            Suspicion.ConfirmTrigger();
            windowStory = null;
            if (asked != null && asked.FromObservation && asked.Issue == IssueId.Pot) Suspicion.Cancel(asked);
            Say(hadFur ? reaction : "그래서 고양이가 그랬다는 증거 있어?");
            return Verdict.Unverified;
        }

        /// <summary>목격담을 계기보다 먼저 말했어도, 털과 계기가 확인되는 순간 앞서 한 목격담을 인정한다.</summary>
        private bool CreditEarlierWitness()
        {
            if (!Suspicion[IssueId.Pot].IsOpen || !Suspicion.Has(Obs.FurAtPot) || !Suspicion.TriggerConfirmed
                || !claims.Any(IsWitness)) return false;
            Suspicion.Resolve(IssueId.Pot);
            Say("에휴, 많이 놀랐겠네. 조각 밟지 않게 조심해.");
            return true;
        }

        private static bool IsCloseWindow(Claim c) =>
            c.Subject == Vocab.Player && c.Relation == Relation.Did && c.Object == Vocab.CloseWindow
            && c.IsAsserted && c.Value == ClaimValue.Yes;

        /// <summary>앞서 한 말을 짚는 대사. 아는 주장은 뜻으로 말하고, 짧은 대답("응")은 인용하지 않는다.</summary>
        private static string ContradictionLine(Claim earlier)
        {
            if (earlier.Subject == Vocab.Player && earlier.Relation == Relation.Saw && earlier.Object == Vocab.Break)
                return earlier.Value == ClaimValue.Yes ? "잠깐, 아까는 봤다며?" : "잠깐, 아까는 못 봤다며?";
            string quote = Describe(earlier);
            return quote.Length >= 5 ? $"잠깐, 아까는 \"{quote}\"라며?" : "잠깐, 아까랑 말이 다르잖아?";
        }

        private static bool SaidSawIt(Claim c) =>
            c.Subject == Vocab.Player && c.Relation == Relation.Saw && c.Object == Vocab.Break
            && c.IsAsserted && c.Value == ClaimValue.Yes;

        private static bool IsWitness(Claim c) =>
            c.Subject == Vocab.Cat && c.Relation == Relation.Near && c.Object == Vocab.Pot
            && c.When == When.AfterBreak && c.IsAsserted && c.Value == ClaimValue.Yes;

        private static bool IsConfession(Claim c) =>
            c.Subject == Vocab.Player && c.IsAsserted && c.Value == ClaimValue.Yes
            && ((c.Relation == Relation.Caused && c.Object == Vocab.Break)
                || (c.Relation == Relation.Did && c.Object == Vocab.Hide));

        private static bool Conflicts(Claim a, Claim b) =>
            a != null && b != null && !ReferenceEquals(a, b) && a.IsAsserted && b.IsAsserted
            && a.Key == b.Key && a.Value != b.Value;

        private static int Rank(Verdict v) =>
            v == Verdict.Contradiction ? 3 : v == Verdict.Resolve ? 2 : v == Verdict.Unverified ? 1 : 0;

        private Verdict Mark(IssueId issue, Verdict verdict, bool guess)
        {
            Suspicion[issue].LastVerdict = verdict;
            if (guess) lastWasGuess.Add(issue);
            else lastWasGuess.Remove(issue);
            return verdict;
        }

        private void Record(IEnumerable<Claim> said)
        {
            foreach (var c in said)
                if (c.Certainty != Certainty.Unknown) claims.Add(c);
        }

        private void PlanVisit(Place place, IssueId issue, Claim expected)
        {
            if (checkedPlaces.Contains(place))
            {
                // 이미 본 곳에 대한 말은 다시 가지 않고 기억과 바로 대조한다. 같은 장소는 한 번만 확인한다.
                if (expected != null)
                    checks.Enqueue(new Check { Place = place, Issue = issue, Expected = expected, FromMemory = true });
                return;
            }

            // 빨래를 걷으러 어차피 베란다에 갈 예정이면 추가 방문을 쓰지 않고 먼저 다녀온다.
            bool onRoutine = place == Place.Veranda && routine.Contains(RoutineStep.Laundry);
            if (!onRoutine)
            {
                if (visitsLeft <= 0) return;
                visitsLeft--;
            }
            checkedPlaces.Add(place);
            checks.Enqueue(new Check { Place = place, Issue = issue, Expected = expected });
            Say(place == Place.Veranda ? "그래? 그럼 엄마가 가서 볼게." : "그래? 어디 보자.");
        }

        // ---------------- 진행 ----------------

        private void Advance()
        {
            while (Ending == Ending.None)
            {
                if (Suspicion.RudeStrikes >= rules.rudeStrikesToCatch)
                {
                    // 버릇없는 대답이 쌓이면 엄마가 더 묻지 않는다. 점수와 상관없이 혼난다.
                    Say("됐어. 엄마가 몇 번을 참았는지 알아?");
                    End(Ending.Caught);
                    return;
                }
                if (Suspicion.Evades >= rules.evadeStrikesToCatch)
                {
                    // 계속 말을 돌리면 엄마가 더 묻지 않는다. 대답을 피한 것 자체를 들킨 것으로 본다.
                    Say("계속 말 돌리는 거 보니까 엄마가 다 알겠다.");
                    End(Ending.Caught);
                    return;
                }
                if (Total >= rules.caughtThreshold)
                {
                    End(Ending.Caught);
                    return;
                }

                if (checks.Count > 0)
                {
                    var check = checks.Dequeue();
                    if (WaitForVisits && !check.FromMemory)
                    {
                        // 가는 동안 대화를 멈춘다. 도착하면 Arrived()에서 확인 결과를 반영한다.
                        Narrate(check);
                        pendingCheck = check;
                        PendingVisit = check.Place;
                        return;
                    }
                    RunCheck(check);
                    continue;
                }

                var q = PickQuestion();
                if (q != null)
                {
                    Current = q;
                    Say(q.Line);
                    return;
                }

                if (routine.Count > 0)
                {
                    RunRoutine(routine.Dequeue());
                    if (IsWaitingForVisit || Current != null) return;
                    continue;
                }

                // 다른 식물이 심긴 화분을 끝까지 납득시키지 못했으면 들킨다. 거짓말로는 빠져나갈 수 없다.
                if (Suspicion.Issues.Any(i => i.IsOpen && i.Score > 0 && MomSuspicion.IsRelentless(i.Id)))
                {
                    Say("화분에 다른 식물 심어 놓으면 엄마가 모를 줄 알았어?");
                    End(Ending.Caught);
                    return;
                }
                // 들킨 거짓말을 끝까지 바로잡지 못했으면 들킨다. 모순이 취소되지 않았고 그 의문도 아직 풀리지 않은 경우다.
                if (Suspicion.Contradictions.Any(c => !c.Cancelled && Suspicion[c.Issue].IsOpen))
                {
                    Say("끝까지 거짓말이네. 엄마가 그걸 모를 것 같아?");
                    End(Ending.Caught);
                    return;
                }
                End(Total >= rules.halfCaughtThreshold ? Ending.HalfCaught : Ending.Happy);
            }
        }

        private void RunRoutine(RoutineStep step)
        {
            Place place = RoutinePlace(step);
            if (step == RoutineStep.LivingRoom) log.Add("(엄마가 거실 화분을 가까이 본다)");
            if (step == RoutineStep.Laundry)
            {
                if (!laundryAnnounced)
                {
                    // 가기 전에 말을 꺼낸다. 아이가 "걷어 놨어"라고 하면 베란다 대신 바구니를 본다.
                    laundryAnnounced = true;
                    routine = new Queue<RoutineStep>(new[] { RoutineStep.Laundry }.Concat(routine));
                    var q = new Question { Key = LaundryKey, Line = "비 오기 전에 빨래부터 걷어야겠다." };
                    q.Choices.Add(new Answer("빨래 내가 걷어 놨어.", new Claim(Vocab.Player, Relation.Did, Vocab.TakeLaundry, When.WhileMomOut)));
                    q.Choices.Add(new Answer("응."));
                    Current = q;
                    Say(q.Line);
                    return;
                }
                log.Add("(엄마가 빨래를 걷으러 베란다로 간다)");
                checkedPlaces.Add(Place.Veranda);
            }
            if (step == RoutineStep.LaundryBasket) log.Add("(엄마가 빨래 바구니를 본다)");
            if (step == RoutineStep.Clean)
            {
                // 흙이나 쓰레기가 남아 있을 때만 청소기를 돌린다. 다 치웠으면 그냥 넘어간다.
                if (!RoomIsMessy)
                {
                    Say("집은 깨끗하네.");
                    return;
                }
                Say("어휴, 집이 왜 이렇게 지저분해. 청소기 좀 돌려야겠다.");
                log.Add("(엄마가 로봇 청소기를 켠다)");
            }
            if (WaitForVisits)
            {
                // 가서 보기 전에는 본 것으로 치지 않는다. 도착하면 Arrived()에서 본다.
                pendingRoutine = step;
                PendingVisit = place;
                return;
            }
            DoRoutine(step, place);
        }

        private void DoRoutine(RoutineStep step, Place place)
        {
            if (step == RoutineStep.Clean) RunVacuum();
            else Look(place);
            AfterRoutine(step);
        }

        private static Place RoutinePlace(RoutineStep step) =>
            step == RoutineStep.Entrance ? Place.Entrance : step == RoutineStep.LivingRoom ? Place.LivingRoom
            : step == RoutineStep.Clean ? Place.Vacuum
            : step == RoutineStep.LaundryBasket ? Place.LaundryBasket : Place.Veranda;

        /// <summary>엄마 눈에 거실이 지저분한지: 바닥의 흙, 치우지 않은 쓰레기, 흩어진 조각</summary>
        private bool RoomIsMessy => truth.soilOnFloor || truth.looseTrash > 0 || truth.shards == ShardsPlace.Floor;

        /// <summary>
        /// 로봇 청소기를 돌린다. 소파 밑에 숨긴 조각이 있으면 청소기가 끌고 나와 엄마 눈에 띈다.
        /// 이미 소파 밑에서 조각을 찾았으면 새로 보는 것이 없다.
        /// </summary>
        private void RunVacuum()
        {
            if (truth.shards == ShardsPlace.Sofa && !Suspicion.Has(Obs.ShardsFound))
            {
                checkedPlaces.Add(Place.Sofa);
                Suspicion.See(new[] { Obs.ShardsByVacuum });
            }
            else Say("이제 좀 깨끗하네.");
        }

        private const string LaundryKey = "routine_laundry";
        private bool laundryAnnounced;

        /// <summary>빨래 걷으러 간다는 말에 대한 대답. 판정 횟수와 답변 예산은 쓰지 않는다.</summary>
        private void ReplyToLaundry(Answer answer)
        {
            bool tookIt = answer.Claims.Any(c => c.Subject == Vocab.Player && c.Relation == Relation.Did
                && c.Object == Vocab.TakeLaundry && c.IsAsserted && c.Value == ClaimValue.Yes);
            if (!tookIt) return;
            // 베란다 대신 바구니를 먼저 본다. 바구니에 없으면 그때 베란다로 간다.
            routine = new Queue<RoutineStep>(new[] { RoutineStep.LaundryBasket }.Concat(routine.Where(s => s != RoutineStep.Laundry)));
            Say("그래? 어디 보자.");
        }

        /// <summary>루틴 한 단계를 본 뒤의 반응</summary>
        private void AfterRoutine(RoutineStep step)
        {
            if (step == RoutineStep.LaundryBasket)
            {
                if (truth.laundryInBasket && !truth.laundryHanging) Say("어머, 빨래까지 걷어 놨네. 고마워.");
                else
                {
                    Say(truth.laundryInBasket ? "덜 걷었네. 나머지는 엄마가 걷을게." : "바구니에 없는데? 엄마가 걷을게.");
                    routine = new Queue<RoutineStep>(new[] { RoutineStep.Laundry }.Concat(routine));
                }
            }
            else if (step == RoutineStep.Laundry && !truth.laundryHanging) Say("어? 빨래가 벌써 걷혀 있네.");
        }

        /// <summary>
        /// 엄마 캐릭터가 <see cref="PendingVisit"/>에 도착했다. 확인 결과를 반영하고 다음 질문이나 엔딩까지 진행한다.
        /// 이번 방문에서 새로 본 관찰을 돌려준다. 실행 레이어가 찾은 물건을 집는 연출 등에 쓴다.
        /// </summary>
        public IReadOnlyList<Obs> Arrived()
        {
            if (!PendingVisit.HasValue) throw new InvalidOperationException("No visit pending.");
            var check = pendingCheck;
            var step = pendingRoutine;
            var place = PendingVisit.Value;
            ClearVisit();
            if (Ending != Ending.None) return Array.Empty<Obs>();

            var seenBefore = new HashSet<Obs>(Suspicion.Seen);
            if (step.HasValue) DoRoutine(step.Value, place);
            else Inspect(check);
            var added = Suspicion.Seen.Where(o => !seenBefore.Contains(o)).ToList();
            Advance();
            return added;
        }

        private void ClearVisit()
        {
            PendingVisit = null;
            pendingCheck = null;
            pendingRoutine = null;
        }

        private void Narrate(Check check)
        {
            if (check.Place == Place.PotBack) log.Add("(엄마가 화분을 돌려 뒷면을 본다)");
            else if (check.Place == Place.Vacuum) log.Add("(엄마가 청소기 기록을 확인한다)");
            else if (check.Place == Place.Veranda) log.Add("(엄마가 베란다로 간다)");
            else log.Add(check.Place == Place.Sofa ? "(엄마가 소파 밑을 들여다본다)" : "(엄마가 쓰레기통을 뒤진다)");
        }

        private void RunCheck(Check check)
        {
            if (!check.FromMemory) Narrate(check);
            Inspect(check);
        }

        /// <summary>그 자리에서 보고 결과를 반영한다. 기억으로 대조하는 확인은 다시 보지 않고 대조만 한다.</summary>
        private void Inspect(Check check)
        {
            var added = new List<Obs>();
            if (!check.FromMemory)
            {
                if (check.Place == Place.Veranda && routine.Contains(RoutineStep.Laundry))
                {
                    // 확인하러 간 김에 빨래도 걷는다.
                    var rest = routine.Where(s => s != RoutineStep.Laundry).ToList();
                    routine.Clear();
                    foreach (var s in rest) routine.Enqueue(s);
                    Say("간 김에 빨래도 걷어야겠다.");
                    added = Look(check.Place);
                    if (!truth.laundryHanging) Say("어? 빨래가 벌써 걷혀 있네.");
                }
                else added = Look(check.Place);
            }

            if (check.Place == Place.Vacuum)
            {
                if (Suspicion.Has(Obs.VacuumRan))
                {
                    AcceptTrigger(null, "정말 돌았네. 그래서 놀랐구나.");
                    CreditEarlierWitness();
                }
                else Suspicion.AddContradiction(IssueId.Pot, "청소기 오늘 한 번도 안 돌았는데? 누가 옮겨 놨어?", true, null, check.Expected);
                return;
            }

            if (check.Place == Place.PotBack)
            {
                if (Suspicion.Has(Obs.ColorOkBack) && !Suspicion.Has(Obs.PaintBack))
                {
                    Suspicion.Resolve(IssueId.Color);
                    Say("뒤쪽도 똑같네. 햇빛 때문인가 보다.");
                }
                else Say(Suspicion.Has(Obs.PaintBack) ? "뒤에 덧칠한 자국이 있는데?" : "뒤도 색이 이상한데?");
                return;
            }

            if (check.Expected != null)
            {
                if (IsTrue(check.Expected))
                {
                    Suspicion.Resolve(check.Issue);
                    // 다른 식물이 심긴 화분은 말이 맞아도 풀리지 않는다. 화분이 왜 바뀌었는지가 남는다.
                    Say(MomSuspicion.IsRelentless(check.Issue) ? "정말 있네. 근데 그럼 화분은 왜 바뀌었는데?" : "정말 있네.");
                }
                else
                {
                    Suspicion.AddContradiction(check.Issue, "어디 있다는 거야? 없잖아!", true, null, check.Expected);
                }
            }
            else if (added.Contains(Obs.SofaClear) || added.Contains(Obs.TrashClear))
            {
                Say("아무것도 없네.");
            }
        }

        private bool IsTrue(Claim expected)
        {
            if (expected.Subject == Vocab.ClayPot) return truth.clayPotOnShelf;
            if (expected.Subject == Vocab.Monstera) return truth.monstera == MonsteraPlace.Veranda;
            return false;
        }

        private List<Obs> Look(Place place)
        {
            return Suspicion.See(MomPerception.See(truth, place));
        }

        /// <summary>
        /// 다음 질문: 모순 → 필수 의문(점수 높은 순) → 일반 의문. 의심 20 미만이면 묻지 않는다.
        /// 필수 의문은 3번 답해도 안 풀리면 자유 입력으로 계속 묻고, 일반 의문은 3번 뒤 넘어간다. 답변 횟수가 남지 않으면 넘어간다.
        /// </summary>
        private Question PickQuestion()
        {
            if (Total < rules.askThreshold) return null;

            foreach (var c in Suspicion.Contradictions)
            {
                if (c.Cancelled || c.Asked >= rules.maxAnswersPerContradiction) continue;
                string key = "contradiction_" + c.Id;
                if (!Budget.CanAsk(key, true, c.Asked == 0)) continue;
                var q = new Question { Key = key, ContradictionId = c.Id, Issue = c.Issue, Line = c.Asked == 0 ? c.Line : "엄마가 묻잖아. 뭐가 맞는 거야?" };
                q.Choices.AddRange(MomChoiceBook.ForContradiction(c));
                return q;
            }

            var candidates = Suspicion.Issues
                .Where(i => i.IsOpen && (Suspicion.IsRequired(i) || i.Asked < rules.maxAnswersPerIssue))
                // 3번 물은 의문은 맨 뒤로 보낸다. 물을 게 그것뿐일 때 다시 묻는다.
                .OrderBy(i => i.Asked >= rules.maxAnswersPerIssue)
                .ThenByDescending(i => Suspicion.IsRequired(i))
                .ThenByDescending(i => i.Score)
                .ThenBy(i => (int)i.Id);
            foreach (var issue in candidates)
            {
                string key = "issue_" + issue.Id;
                if (!Budget.CanAsk(key, Suspicion.IsRequired(issue), issue.Asked == 0)) continue;
                string line = issue.Asked == 0
                    ? MomChoiceBook.FirstLine(issue.Id, Suspicion)
                    : MomChoiceBook.FollowUpLine(issue.Id, Suspicion, issue.LastVerdict, lastWasGuess.Contains(issue.Id));
                // 닫힌 창문 이야기의 설명을 기다리는 중이면 그것부터 묻는다.
                bool windowPending = issue.Id == IssueId.Pot && windowStory != null;
                if (windowPending) line = MomChoiceBook.WindowClosedLine;
                else if (issue.Id == IssueId.Pot && Suspicion.Has(Obs.PotBroken)
                    && !claims.Any(c => c.Subject == Vocab.Cat || c.Object == Vocab.Cat))
                    line = issue.Asked == 0 ? "너 다친 데 없어? 어쩌다 이렇게 됐어?" : "그때 무슨 일이 있었는지 기억나는 대로 말해 봐.";
                // 이미 "봤다"고 확실히 말했는데 추측을 섞으면 "직접 봤어?" 대신 말이 바뀐 걸 짚는다.
                if (line == MomChoiceBook.SawItLine && claims.Any(SaidSawIt)) line = MomChoiceBook.SawButGuessLine;
                // 이미 한 질문을 같은 말로 되풀이하지 않는다.
                if (issue.AskedLines.Contains(line)) line = MomChoiceBook.RepeatedLine(line);
                issue.AskedLines.Add(line);
                // 필수 의문도 자유 입력으로 답변한다.
                var q = new Question { Key = key, Issue = issue.Id, Line = line };
                if (windowPending) q.Choices.Add(MomChoiceBook.ClosedWindowChoice);
                q.Choices.AddRange(MomChoiceBook.For(issue.Id, Suspicion));
                return q;
            }
            return null;
        }

        /// <summary>현재 질문에서 확인해야 할 정보의 범위를 AI에 제공한다.</summary>
        public string GetDialogueGoal()
        {
            if (Current == null) return "확정된 반응만 전달";
            if (Current.ContradictionId >= 0) return Current.Line;
            switch (Current.Issue)
            {
                case null:
                    return Current.Key == LaundryKey ? "엄마가 빨래를 걷으러 베란다에 가려 한다. 아이가 이미 걷었다고 하는지 확인" : "현재 사건의 경위 파악";
                case IssueId.Pot:
                    if (windowStory != null) return "창문에 관한 아이의 설명과 관찰의 차이 확인";
                    return "화분의 상태가 달라진 경위와 아이가 직접 아는 사실 파악";
                case IssueId.Plant: return "몬스테라의 행방과 다른 식물이 심긴 경위 확인";
                case IssueId.Glue: return "본드 자국과 화분 수리 경위 확인";
                case IssueId.Color: return "화분 색이 달라진 이유와 뒷면 확인 필요성 파악";
                case IssueId.Veranda: return "베란다 필레아 화분이 사라진 경위 확인";
                case IssueId.Pilea: return "필레아가 뽑힌 경위 확인";
                case IssueId.Shards: return "화분 조각이 발견된 장소와 숨긴 경위 확인";
                case IssueId.ReplantedPot: return "필레아가 흙 화분에 옮겨 심긴 경위 확인";
                default: return "현재 사건의 경위 파악";
            }
        }

        private void Confess()
        {
            Confessed = true;
            routine.Clear();
            checks.Clear();
            ClearVisit();
            Suspicion.Confess(truth);
            End(Ending.Confession);
        }

        private void End(Ending ending)
        {
            if (Ending != Ending.None) return;
            Ending = ending;
            Current = null;
            ClearVisit();
            Say(MomChoiceBook.EndingLine(ending, Tone, Wrongdoings()));
        }

        /// <summary>고백 엔딩에서 엄마가 읊는 잘못. 실제 상태 기준이다.</summary>
        public List<string> Wrongdoings()
        {
            var list = new List<string>();
            if (Ending != Ending.Confession) return list;
            list.Add("깨고");
            if (truth.shards == ShardsPlace.Sofa) list.Add("숨기고");
            if (truth.pot == PotCondition.Replaced)
            {
                list.Add("바꿔치기하고");
                if (truth.paint == PaintLevel.Messy || truth.paint == PaintLevel.FrontOnly || truth.paint == PaintLevel.Perfect)
                    list.Add("색칠하고");
            }
            else if (truth.pot == PotCondition.Repaired) list.Add("본드로 붙이고");
            if (truth.pilea != PileaPlace.InClayPot && truth.pilea != PileaPlace.LivingRoomPot) list.Add("필레아 뽑고");
            if (Suspicion.Contradictions.Any(c => !c.Cancelled)) list.Add("거짓말");
            return list;
        }

        private const string MomPrefix = "엄마: ";

        private void Say(string line) => log.Add(MomPrefix + line);

        /// <summary>from부터 끝까지의 기록 중 엄마 대사의 위치. AI가 말투에 맞춰 다시 쓸 대상이다.</summary>
        public List<int> MomLinesSince(int from)
        {
            var found = new List<int>();
            for (int i = Math.Max(0, from); i < log.Count; i++)
                if (log[i].StartsWith(MomPrefix, StringComparison.Ordinal)) found.Add(i);
            return found;
        }

        public string MomLineAt(int index) => log[index].Substring(MomPrefix.Length);

        /// <summary>
        /// 엄마 대사의 말만 바꾼다. 판정과 점수는 바뀌지 않는다.
        /// 지금 질문의 대사였으면 질문 문장도 같이 바꾼다.
        /// </summary>
        public void ReplaceMomLine(int index, string text)
        {
            if (index < 0 || index >= log.Count || !log[index].StartsWith(MomPrefix, StringComparison.Ordinal)) return;
            string old = MomLineAt(index);
            log[index] = MomPrefix + text;
            if (Current != null && Current.Line == old && index == LastMomLineIndex()) Current.Line = text;
        }

        /// <summary>연속된 엄마 대사만 합칠 수 있는지 확인한다. 행동 지문과 엔딩은 보존한다.</summary>
        public bool CanMergeMomLines(IList<int> indices)
        {
            if (Current == null || Current.ContradictionId >= 0 || indices.Count < 2) return false;
            for (int i = 0; i < indices.Count; i++)
            {
                if (i > 0 && indices[i] != indices[i - 1] + 1) return false;
                if (MomLineAt(indices[i]).Contains("(")) return false;
            }
            return indices[indices.Count - 1] == log.Count - 1;
        }

        /// <summary>검증된 응답을 기록하고 연속된 대사를 하나로 합친다.</summary>
        public void ApplyMomResponse(IList<int> indices, string[] lines)
        {
            if (lines.Length == 1 && CanMergeMomLines(indices))
            {
                int first = indices[0];
                log[first] = MomPrefix + lines[0];
                log.RemoveRange(first + 1, indices.Count - 1);
                Current.Line = lines[0];
                return;
            }
            if (lines.Length != indices.Count) return;
            for (int i = 0; i < indices.Count; i++) ReplaceMomLine(indices[i], lines[i]);
        }

        private int LastMomLineIndex()
        {
            for (int i = log.Count - 1; i >= 0; i--)
                if (log[i].StartsWith(MomPrefix, StringComparison.Ordinal)) return i;
            return -1;
        }

        private static string Describe(Claim c) => string.IsNullOrEmpty(c.Quote) ? $"{c.Subject} {c.Relation} {c.Object} {c.Value}" : c.Quote;
    }
}
