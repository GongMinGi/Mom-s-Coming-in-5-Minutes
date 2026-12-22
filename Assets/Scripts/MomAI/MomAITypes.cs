using System;
using System.Collections.Generic;

namespace MomsComing.MomAI
{
    // 이 폴더의 판정 코드는 UnityEngine을 쓰지 않는다. 씬 없이 시나리오 테스트를 돌리기 위해서다.
    // 규칙의 근거는 jam/MOM_AI.md, 값의 근거는 jam/MOM_AI_DATA.md다.

    /// <summary>엄마가 품을 수 있는 의문</summary>
    /// <remarks>Plant와 ReplantedPot은 끝까지 묻는 의문이다. 설명으로 풀리지 않고 고백해야만 끝난다.</remarks>
    public enum IssueId { Pot, Plant, Glue, Color, Veranda, Pilea, Shards, ReplantedPot }

    /// <summary>엄마가 직접 보고 기억한 관찰. 실제 상태가 아니라 엄마 눈에 보인 것만 담는다.</summary>
    public enum Obs
    {
        PotBroken, PotMissing, MonsteraFloor, FurAtPot, Soil, PlantOff,
        Glue, ColorOff, PaintBack, ColorOkBack,
        VerandaEmpty, SoilPotPlanted, PileaFound, ShardsFound, ShardsWorkbench, SofaClear, TrashClear, ShardsByVacuum,
        VacuumNearPot, VacuumDocked, VacuumRan, VacuumNeverRan, WindowOpen, WindowClosed, RoomChilly, ToyNearPot, ToyInBasket,
        EmptyPot, ShardsHeld, SoilVeranda, SoilInPan, SoilInBin, NoSoilInBin, MonsteraHeld, VerandaShards,
        OpenDrawerShards
    }

    /// <summary>엄마가 보거나 뒤질 수 있는 자리</summary>
    public enum Place { Entrance, LivingRoom, PotBack, Veranda, Sofa, TrashCan, Vacuum, LaundryBasket }

    /// <summary>단서가 없을 때 엄마가 하는 일상 루틴 단계</summary>
    /// <summary>엄마가 귀가해서 할 일. LaundryBasket은 "빨래 걷어 놨어"라는 말을 듣고 바구니를 보러 가는 단계다.</summary>
    public enum RoutineStep { Entrance, LivingRoom, Clean, Laundry, LaundryBasket }

    /// <summary>엄마 행동의 종류. MOM_AI_DATA.md "엄마 행동과 장소"의 행동 이름을 따른다.</summary>
    public enum MomActionKind { MoveTo, Inspect, Search, ResumeRoutine, RunVacuum }

    /// <summary>엄마 캐릭터가 실제로 수행할 행동 하나. 판정 코드가 정하고 실행 레이어가 재생한다.</summary>
    public readonly struct MomAction
    {
        public readonly MomActionKind Kind;
        public readonly Place Place;
        /// <summary>루틴 단계로 간 것이면 그 단계, 확인 방문이면 null</summary>
        public readonly RoutineStep? Routine;
        /// <summary>도착해서 빨래를 걷는다 (루틴이거나 확인하러 간 김에)</summary>
        public readonly bool CollectLaundry;
        /// <summary>어떤 의문 때문에 확인하러 왔는지. 루틴이면 null</summary>
        public readonly IssueId? Issue;

        public MomAction(MomActionKind kind, Place place, RoutineStep? routine, bool collectLaundry, IssueId? issue)
        {
            Kind = kind;
            Place = place;
            Routine = routine;
            CollectLaundry = collectLaundry;
            Issue = issue;
        }

        public override string ToString() => $"{Kind} {Place}" + (CollectLaundry ? " +laundry" : "");
    }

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
        public const string ClayPot = "veranda_pot_clay";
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
        public const string Sweep = "sweep";
        public const string BinSoil = "bin_soil";
        public const string Soil = "soil";
        public const string LivingRoom = "living_room";
        public const string TakeLaundry = "take_laundry";
        public const string CatToy = "cat_toy";
    }
}
