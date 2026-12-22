using System.Collections.Generic;

namespace MomsComing.MomAI
{
    /// <summary>
    /// AI 없이 쓰는 엄마 대사와 대답 선택지. MOM_AI_DATA.md의 "AI 실패 시 대답 선택지"를 옮겼다.
    /// 선택지에는 판정을 적지 않고 주장만 적는다. 판정은 MomConversation이 엄마가 본 것으로 정한다.
    /// </summary>
    public static class MomChoiceBook
    {
        private static Claim C(string s, Relation r, string o, When w,
            ClaimValue v = ClaimValue.Yes, Certainty c = Certainty.Asserted) => new Claim(s, r, o, w, v, c);

        private static Answer A(string text, params Claim[] claims) => new Answer(text, claims);

        private static Answer DontKnow => A("나도 모르겠어.");
        private static Answer ConfessBreak => A("사실… 내가 깼어.", C(Vocab.Player, Relation.Caused, Vocab.Break, When.AtBreak));
        private static Answer ConfessRepair => A("사실 깨져서 내가 고쳐 놓은 거야.", C(Vocab.Player, Relation.Caused, Vocab.Break, When.AtBreak));
        private static Answer ConfessHide => A("내가 숨겼어. 미안해.", C(Vocab.Player, Relation.Did, Vocab.Hide, When.AfterBreak));

        public static Answer[] CatTriggers => new[]
        {
            A("청소기가 고양이 쫓아다녀서 놀라서 뛰었나 봐.", C(Vocab.Cat, Relation.ReactedTo, Vocab.RobotVacuum, When.AtBreak)),
            A("창밖에 새 보고 뛰어올랐어.", C(Vocab.Cat, Relation.ReactedTo, Vocab.Bird, When.AtBreak)),
            A("바람에 창문이 덜컹해서 깜짝 놀랐어.", C(Vocab.Cat, Relation.ReactedTo, Vocab.Wind, When.AtBreak))
        };

        public static IEnumerable<Answer> For(IssueId issue, MomSuspicion s)
        {
            if (issue == IssueId.Pot && s.LivingRoomInspected)
            {
                yield return A("아까 흙은 한 번 쓸었어.", C(Vocab.Player, Relation.Did, Vocab.Sweep, When.WhileMomOut));
                yield return A("흙을 쓰레기통에 버렸어.", C(Vocab.Player, Relation.Did, Vocab.BinSoil, When.WhileMomOut));
            }
            switch (issue)
            {
                case IssueId.Pot when s.Has(Obs.PotBroken):
                    yield return A("나 방에 있었는데 쨍 소리가 나서 나왔어.", C(Vocab.Player, Relation.WasAt, Vocab.PlayerRoom, When.AtBreak));
                    yield return A("떨어지는 순간은 못 봤어.", C(Vocab.Player, Relation.Saw, Vocab.Break, When.AtBreak, ClaimValue.No));
                    yield return A("떨어지는 걸 바로 앞에서 똑똑히 봤어.", C(Vocab.Player, Relation.Saw, Vocab.Break, When.AtBreak));
                    foreach (var trigger in CatTriggers) yield return trigger;
                    yield return A("소리 듣고 나왔더니 고양이가 화분 옆에 있었어.", C(Vocab.Cat, Relation.Near, Vocab.Pot, When.AfterBreak),
                        C(Vocab.Player, Relation.Saw, Vocab.Break, When.AtBreak, ClaimValue.No));
                    yield return A("고양이가 그랬을걸?", C(Vocab.Cat, Relation.Caused, Vocab.Break, When.AtBreak, ClaimValue.Yes, Certainty.Guess));
                    yield return DontKnow;
                    yield return ConfessBreak;
                    break;
                case IssueId.Pot when s.Has(Obs.PotMissing) || s.Has(Obs.ShardsWorkbench):
                    yield return A("고양이가 떨어뜨려서 치웠어.", C(Vocab.Cat, Relation.Caused, Vocab.Break, When.WhileMomOut));
                    yield return DontKnow;
                    yield return ConfessBreak;
                    break;
                case IssueId.Pot:
                    yield return A("소파 밑을 정리하다가 그랬어.", C(Vocab.Player, Relation.Near, Vocab.Sofa, When.WhileMomOut));
                    yield return A("고양이가 흙을 파헤쳤나 봐.", C(Vocab.Cat, Relation.Did, "uproot", When.WhileMomOut, ClaimValue.Yes, Certainty.Guess));
                    yield return DontKnow;
                    yield return ConfessRepair;
                    break;
                case IssueId.Plant:
                    yield return A("몬스테라 햇빛 보라고 베란다에 옮겨놨어.", C(Vocab.Monstera, Relation.IsAt, Vocab.Veranda, When.Now));
                    yield return A("분위기 바꿔 보려고 화분 자리를 바꿨어.", C(Vocab.Player, Relation.Did, "move", When.WhileMomOut));
                    yield return DontKnow;
                    yield return ConfessRepair;
                    break;
                case IssueId.Color:
                    yield return A("햇빛 때문에 그래. 뒤쪽도 봐 봐.", C(Vocab.Pot, Relation.LookedLike, Vocab.Normal, When.Now));
                    yield return A("베란다 화분이랑 헷갈렸나 봐. 그건 지금도 밖에 있어.", C(Vocab.ClayPot, Relation.IsAt, Vocab.VerandaShelf, When.Now));
                    yield return A("아까 베란다 화분에 물 줬어.", C(Vocab.Player, Relation.Did, "water", When.WhileMomOut));
                    yield return DontKnow;
                    yield return ConfessRepair;
                    break;
                case IssueId.Glue:
                    yield return A("내가 만들기 숙제하다가 본드가 묻었나 봐.", C(Vocab.Player, Relation.Did, "glue", When.WhileMomOut, ClaimValue.Yes, Certainty.Guess));
                    yield return A("원래 금이 가 있었어.", C(Vocab.Pot, Relation.LookedLike, Vocab.Cracked, When.BeforeBreak));
                    yield return DontKnow;
                    yield return ConfessRepair;
                    break;
                case IssueId.Veranda:
                    yield return A("고양이가 떨어뜨려서 치웠어.", C(Vocab.Cat, Relation.Caused, Vocab.Break, When.WhileMomOut));
                    yield return A("분위기 바꾸려고 다른 데로 옮겼어.", C(Vocab.Player, Relation.Did, "move", When.WhileMomOut));
                    yield return DontKnow;
                    yield return ConfessRepair;
                    break;
                case IssueId.Pilea:
                    yield return A("다른 화분에 옮겨 심으려고 했어.", C(Vocab.Player, Relation.Did, "uproot", When.WhileMomOut));
                    yield return A("고양이가 파헤쳤나 봐.", C(Vocab.Cat, Relation.Did, "uproot", When.WhileMomOut, ClaimValue.Yes, Certainty.Guess));
                    yield return DontKnow;
                    yield return ConfessHide;
                    break;
                case IssueId.ReplantedPot:
                    yield return A("필레아 분갈이 해 준 거야. 그 화분이 더 넓어서.", C(Vocab.Player, Relation.Did, "replant", When.WhileMomOut));
                    yield return A("원래 거기 심겨 있었어.", C("veranda_soil_pots", Relation.LookedLike, Vocab.Normal, When.BeforeBreak));
                    yield return DontKnow;
                    yield return ConfessBreak;
                    break;
                case IssueId.Shards:
                    yield return A("고양이가 물고 간 거 아닐까?", C(Vocab.Cat, Relation.Did, "move", When.WhileMomOut, ClaimValue.Yes, Certainty.Guess));
                    yield return A("치우다가 엄마 오는 소리에 급해서…", C(Vocab.Player, Relation.Did, Vocab.Hide, When.AfterBreak));
                    yield return DontKnow;
                    break;
            }
        }

        public static IEnumerable<Answer> ForContradiction(Contradiction c)
        {
            if (c.FromObservation)
            {
                // 관찰과 맞지 않은 말은 새 설명이 확인되어야 풀린다.
                if (c.Issue == IssueId.Pot && c.Later?.Relation == Relation.ReactedTo)
                    foreach (var trigger in CatTriggers) yield return trigger;
            }
            else
            {
                yield return A("아까 말이 맞아. 내가 잘못 말했어.", c.Earlier);
                if (c.Issue == IssueId.Pot)
                    yield return A("그게 아니라, 소리 듣고 나와서 고양이만 봤다는 거야.",
                        C(Vocab.Player, Relation.Saw, Vocab.Cat, When.AfterBreak));
            }
            yield return DontKnow;
            yield return ConfessBreak;
        }

        public static string FirstLine(IssueId issue, MomSuspicion s)
        {
            switch (issue)
            {
                case IssueId.Pot when s.Has(Obs.ShardsWorkbench): return "탁자 위에 이 화분 조각들은 뭐야?";
                case IssueId.Pot when s.Has(Obs.ShardsHeld): return "손에 든 게 화분 조각이야? 다친 데는 없어?";
                case IssueId.Pot when s.Has(Obs.VerandaShards): return "베란다에 화분 조각이 왜 있어?";
                case IssueId.Pot when s.Has(Obs.PotBroken) && s.Has(Obs.FurAtPot) && s.TriggerConfirmed:
                    return "아… 그래서 놀랐구나. 나왔을 때 고양이는 어디 있었어?";
                case IssueId.Pot when s.Has(Obs.PotBroken) && s.Has(Obs.FurAtPot):
                    return "설마 우리 애가? 걔 그럴 애가 아닌데. 너 봤어?";
                case IssueId.Pot when s.Has(Obs.PotBroken):
                    return "너 다친 데 없어? 어쩌다 이렇게 됐어?";
                case IssueId.Pot when s.Has(Obs.PotMissing) || s.Has(Obs.ShardsWorkbench):
                    return "엄마 화분 못 봤어?";
                case IssueId.Pot when s.Has(Obs.SoilVeranda) && !s.Has(Obs.Soil): return "베란다에 흙은 왜 쏟아져 있어?";
                case IssueId.Pot: return "거실 바닥에 흙은 왜 이래?";
                case IssueId.Plant when s.Has(Obs.EmptyPot): return "흙만 남았네. 여기 있던 몬스테라는 어디 갔어?";
                case IssueId.Plant: return "어? 엄마 몬스테라 어디 갔어?";
                case IssueId.Glue: return "여기 뭐 붙였어? 아직 끈적거리는데.";
                case IssueId.Color: return "얘가 원래 이런 색이었나?";
                case IssueId.Veranda:
                    return "여기 있던 화분 어디 갔어?";
                case IssueId.Pilea: return "필레아가 왜 여기 뽑혀 있어?!";
                case IssueId.Shards when s.Has(Obs.OpenDrawerShards): return "저기 열린 수납장에 화분 조각이 왜 들어 있어?";
                case IssueId.Shards:
                    return s.Has(Obs.ShardsByVacuum) ? "이거 뭐야? 청소기가 소파 밑에서 화분 조각을 끌고 나왔는데?" : "깨진 게 왜 여기 들어가 있지?";
                case IssueId.ReplantedPot: return "어? 이 화분에 언제 필레아를 심었지?";
                default: return "…";
            }
        }

        const string GenericFollowUp = "그래? 좀 더 자세히 말해 봐.";
        const string EvadeFollowUp = "엄마가 묻잖아. 제대로 대답해.";

        public const string WindowClosedLine = "그럼 창문은 왜 닫혀 있는데?";
        public static Answer ClosedWindowChoice =>
            A("놀라서 내가 바로 닫았어.", C(Vocab.Player, Relation.Did, Vocab.CloseWindow, When.AfterBreak));

        public const string SawItLine = "직접 봤어?";
        public const string SawButGuessLine = "봤다며? 근데 왜 갑자기 말이 흐려져?";

        /// <summary>같은 질문을 연달아 할 때의 말. 엄마가 같은 문장을 되풀이하지 않게 한다.</summary>
        public static string RepeatedLine(string line)
        {
            switch (line)
            {
                case "얌전한 애가 갑자기 왜 그랬을까?": return "그러니까 걔가 왜 갑자기 날뛰었냐고. 이유가 있을 거 아냐.";
                case "그럼 나왔을 때 고양이는 어디 있었어?": return "그러니까 나왔을 때 고양이가 어디 있었냐고.";
                case SawItLine: return "그러니까 직접 본 거야, 아니야?";
                case WindowClosedLine: return "그러니까 창문은 왜 닫혀 있냐고.";
                case "그래서 고양이가 그랬다는 증거 있어?": return "증거 있냐고 물었잖아.";
                case GenericFollowUp: return "그래서? 계속 말해 봐.";
                case EvadeFollowUp: return "엄마 말 안 들려? 대답해.";
                default: return "엄마가 다시 물을게. " + line;
            }
        }

        public static bool IsGenericFollowUp(string line) => line == GenericFollowUp || line == EvadeFollowUp;

        /// <summary>집에 없는 물건을 댄 변명에 그 물건을 짚어 되묻는 말. 예: "난로가 어딨는데 무슨 소리야?"</summary>
        public static string MissingThingLine(string thing)
        {
            char last = thing[thing.Length - 1];
            // 받침이 있으면 "이", 없으면 "가". 한글이 아니면 "이(가)"로 둔다.
            string particle = last >= '가' && last <= '힣' ? ((last - '가') % 28 != 0 ? "이" : "가") : "이(가)";
            return $"{thing}{particle} 어딨는데 무슨 소리야? 우리 집에 {thing} 없잖아.";
        }

        /// <summary>3번 답해도 안 풀려서 선택지로 좁힐 때의 말</summary>
        public const string NarrowedLine = "말 돌리지 말고. 이 중에 뭐야?";

        public static string FollowUpLine(IssueId issue, MomSuspicion s, Verdict last, bool lastWasGuess)
        {
            if (last == Verdict.Evade) return EvadeFollowUp;
            if (lastWasGuess) return SawItLine;
            // 다른 식물이 심긴 화분은 엄마가 납득할 때까지 같은 걸 계속 묻는다.
            if (issue == IssueId.Plant && s.Has(Obs.EmptyPot)) return "왜 화분에 식물이 하나도 없어?";
            if (issue == IssueId.Plant) return "그러니까 엄마 화분에 왜 다른 게 심겨 있냐고. 똑바로 말해.";
            if (issue == IssueId.ReplantedPot) return "그러니까 필레아가 왜 이 화분에 들어가 있냐고.";
            if (issue == IssueId.Pot && s.Has(Obs.PotBroken))
            {
                if (s.Has(Obs.FurAtPot) && s.TriggerConfirmed) return "그럼 나왔을 때 고양이는 어디 있었어?";
                if (s.Has(Obs.FurAtPot)) return "얌전한 애가 갑자기 왜 그랬을까?";
                return "그래서 고양이가 그랬다는 증거 있어?";
            }
            return GenericFollowUp;
        }

        /// <summary>버릇없는 대답에 대한 엄마의 즉각 반응. 마지막 한 번 전에는 경고한다.</summary>
        public static string AttitudeLine(Attitude attitude, int strikes, int limit)
        {
            if (strikes >= limit) return "너 지금 엄마한테 무슨 말버릇이야?!";
            if (strikes == limit - 1) return attitude == Attitude.Abusive
                ? "너 지금 엄마한테 뭐라고 했어?! 한 번만 더 그래 봐."
                : "한 번만 더 그렇게 대답해 봐.";
            return attitude == Attitude.Abusive ? "너 지금 엄마한테 뭐라고 했어?!" : "너 말버릇이 그게 뭐야?";
        }

        public static string EndingLine(Ending ending, Tone tone, IList<string> wrongdoings)
        {
            switch (ending)
            {
                case Ending.Caught: return "너 이리 와!!!";
                case Ending.HalfCaught:
                    return tone >= Tone.AboutToExplode ? "하… 일단 알았어. 근데 엄마 다 알고 있다?"
                        : tone >= Tone.Furious ? "…일단 알았어. 근데 엄마 다 알고 있다?"
                        : "일단 알았어. 근데 엄마 다 알고 있다?";
                case Ending.Happy: return "그래, 엄마는 우리 애 믿어. 다친 데 없으면 됐어.";
                case Ending.Confession:
                    // 잘못이 둘 이상일 때만 하나씩 읊는다. "깨고까지?!"처럼 어색해지지 않게 하기 위해서다.
                    string list = wrongdoings.Count >= 2 ? string.Join(", ", wrongdoings) + "까지?! " : "";
                    return tone >= Tone.Explode ? list + "너 이리 와!!!"
                        : tone >= Tone.AboutToExplode ? list + "하… 엄마 지금 참고 있는 거야."
                        : tone >= Tone.Furious ? list + "엄마가 그 화분 얼마나 아끼는지 알지?!"
                        : list + "솔직하게 말한 건 알겠는데, 엄마 화났어.";
                default: return "";
            }
        }
    }
}
