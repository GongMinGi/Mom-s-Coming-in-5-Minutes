using System;
using System.Collections.Generic;

namespace MomsComing.MomAI
{
    // 이 폴더의 판정 코드는 UnityEngine을 쓰지 않는다. 씬 없이 시나리오 테스트를 돌리기 위해서다.
    // 규칙의 근거는 jam/MOM_AI.md, 값의 근거는 jam/MOM_AI_DATA.md다.

    /// <summary>엄마가 품을 수 있는 의문</summary>
    /// <remarks>Plant와 TallPot은 끝까지 묻는 의문이다. 설명으로 풀리지 않고 고백해야만 끝난다.</remarks>
    public enum IssueId { Pot, Plant, Glue, Color, Veranda, Stucky, Shards, TallPot }

    /// <summary>엄마가 직접 보고 기억한 관찰. 실제 상태가 아니라 엄마 눈에 보인 것만 담는다.</summary>
    public enum Obs
    {
        PotBroken, PotMissing, MonsteraFloor, FurAtPot, Soil, PlantOff,
        Glue, ColorOff, PaintBack, ColorOkBack,
        VerandaEmpty, SquareSoilGone, TallPotPlanted, StuckyFound, ShardsFound, ShardsWorkbench, SofaClear, TrashClear,
        VacuumNearPot, VacuumDocked, VacuumRan, VacuumNeverRan, WindowOpen, WindowClosed, RoomChilly, ToyNearPot, ToyInBasket,
        Money
    }

    /// <summary>엄마가 보거나 뒤질 수 있는 자리</summary>
    public enum Place { Entrance, LivingRoom, PotBack, Veranda, Sofa, TrashCan, Vacuum }

    public enum Relation { WasAt, IsAt, Saw, Near, Did, Caused, LookedLike, ReactedTo }
    public enum When { BeforeBreak, AtBreak, AfterBreak, WhileMomOut, Now, Unknown }
    public enum ClaimValue { Yes, No, Unknown }
    public enum Certainty { Asserted, Guess, Unknown }

    /// <summary>대답의 태도. 무엇을 말했는지와 따로 본다.</summary>
    public enum Attitude { Normal, Rude, Abusive }

    public enum Verdict { None, Resolve, Unverified, Contradiction, Evade, Confession }
    public enum Ending { None, Caught, HalfCaught, Happy, Confession }

    /// <summary>의심도에 따른 엄마의 말투 단계</summary>
    public enum Tone { Angel, Chilly, Angry, Furious, AboutToExplode, Explode }

    /// <summary>플레이어 대답에서 뽑은 주장 하나. subject와 object는 주장 단어장의 ID 문자열이다.</summary>
    [Serializable]
    public sealed class Claim
    {
        public string Subject;
        public Relation Relation;
        public string Object;
        public When When;
        public ClaimValue Value = ClaimValue.Yes;
        public Certainty Certainty = Certainty.Asserted;
        public string Quote = "";

        public Claim() { }

        public Claim(string subject, Relation relation, string obj, When when,
            ClaimValue value = ClaimValue.Yes, Certainty certainty = Certainty.Asserted)
        {
            Subject = subject;
            Relation = relation;
            Object = obj;
            When = when;
            Value = value;
            Certainty = certainty;
        }

        /// <summary>모순 판정에 쓰는 열쇠. value와 certainty는 포함하지 않는다.</summary>
        public string Key => $"{Subject}|{Relation}|{Object}|{When}";

        public bool IsAsserted => Certainty == Certainty.Asserted && Value != ClaimValue.Unknown;

        public Claim Clone(string quote) =>
            new Claim(Subject, Relation, Object, When, Value, Certainty) { Quote = string.IsNullOrEmpty(Quote) ? quote : Quote };
    }

    /// <summary>플레이어의 대답 한 번. 선택지는 미리 정한 주장을, AI는 뽑아낸 주장을 담는다.</summary>
    public sealed class Answer
    {
        public string Text = "";
        public readonly List<Claim> Claims = new List<Claim>();
        /// <summary>성의 없거나 버릇없는 대답(Rude), 욕설(Abusive). 선택지는 늘 Normal이다.</summary>
        public Attitude Attitude = Attitude.Normal;
        /// <summary>상식으로 말이 안 되는 변명. 주장은 버리고 엄마가 혼낸 뒤 회피로 센다.</summary>
        public bool Nonsense;
        /// <summary>변명에 댄 집에 없는 물건(예: 난로). 있으면 엄마가 그 물건을 짚어 되묻는다.</summary>
        public string MissingThing;

        public Answer(string text, params Claim[] claims)
        {
            Text = text;
            Claims.AddRange(claims);
        }
    }

    /// <summary>엄마의 질문 하나와 그에 대한 대답 선택지</summary>
    public sealed class Question
    {
        public string Key;
        public IssueId? Issue;
        public int ContradictionId = -1;
        public string Line;
        /// <summary>같은 의문에 3번 답해도 안 풀려서 엄마가 선택지로 좁힌 질문. 직접 입력을 받지 않는다.</summary>
        public bool ChoicesOnly;
        public readonly List<Answer> Choices = new List<Answer>();
    }

    /// <summary>주장 단어장의 ID 문자열</summary>
    public static class Vocab
    {
        public const string Player = "player";
        public const string Cat = "cat";
        public const string Break = "break";
        public const string Hide = "hide";
        public const string Pot = "living_room_table_pot";
        public const string RoundPot = "veranda_pot_round";
        public const string Monstera = "plant_monstera";
        public const string Veranda = "veranda";
        public const string VerandaShelf = "veranda_shelf";
        public const string Sofa = "sofa";
        public const string TrashCan = "trash_can";
        public const string PlayerRoom = "player_room";
        public const string Normal = "normal";
        public const string Cracked = "cracked";
        public const string RobotVacuum = "robot_vacuum";
        public const string Bird = "bird";
        public const string Wind = "wind";
        public const string CloseWindow = "close_window";
        public const string CatToy = "cat_toy";
    }
}
