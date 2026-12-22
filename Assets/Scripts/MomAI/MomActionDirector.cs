using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Home;
using UnityEngine;
using UnityEngine.AI;

namespace MomsComing.MomAI
{
    /// <summary>
    /// 판정 코드가 정한 엄마 행동(<see cref="MomAction"/>)을 실제로 재생한다.
    /// 이동 → 바라보기 → 수행 동작 → 판정 반영 → (찾은 물건 집기, 빨래 넣기) → 플레이어 쪽 돌아보기.
    /// 판정에는 관여하지 않는다. 집 안 물건을 움직이는 것도 모두 연출이다.
    /// </summary>
    [RequireComponent(typeof(MomWalker))]
    public sealed class MomActionDirector : MonoBehaviour
    {
        /// <summary>엄마가 다니는 집의 물건들. 비어 있는 항목은 그 행동에서 생략한다.</summary>
        public struct House
        {
            public HousePlanters planters;
            public HouseRepair repair;
            public HouseOpenings openings;
            public HouseInteractionController household;
            public RobotVacuumDrive vacuum;
            public ItemReceiver laundryBasket;
            public ItemReceiver trashBin;
        }

        [Header("수행 시간 (초)")]
        [SerializeField, Min(0)] private float glanceSeconds = 1.2f;
        [SerializeField, Min(0)] private float lookSeconds = 1.6f;
        [SerializeField, Min(0)] private float searchSeconds = 2f;
        [SerializeField, Min(0)] private float laundrySeconds = 2.2f;
        [SerializeField, Min(0)] private float pointSeconds = 1.1f;
        [Tooltip("엄마가 청소기를 켜고 지켜보는 시간")]
        [SerializeField, Min(0)] private float vacuumSeconds = 4f;
        [Tooltip("확인을 마친 뒤 돌아서기 전에 그 자리를 더 보고 있는 시간")]
        [SerializeField, Min(0)] private float lingerSeconds = 1.3f;
        [Tooltip("가리킬 단서가 아이 쪽에서 이 각도보다 벗어나 있어야 몸을 돌려 가리킨다")]
        [SerializeField, Range(0, 180)] private float turnToClueAngle = 70f;

        // 방금 확인하고 온 곳. 바로 이어지는 질문에서 다시 그쪽으로 돌아보지 않는다.
        private Vector3? justInspected;
        // 이번 행동에서 마지막으로 들여다본 곳 (청소기가 끌어낸 조각 등). 없으면 장소의 기준점을 쓴다.
        private Vector3? lastLooked;

        private House house;
        private MomWalker walker;
        private MomFollowView follow;
        private MomGaze gaze;
        private MomFace face;
        private Camera view;
        private Transform hand;
        private Coroutine running;
        private bool suspicionHeard;
        private bool collectedSofaShard;
        private bool sawDrawerShards;

        private void Suspect()
        {
            if (suspicionHeard) return;
            suspicionHeard = true;
            SoundManager.Play(Cue.MomSuspicious);
        }
        private readonly List<HouseholdItemId> carriedLaundry = new List<HouseholdItemId>();

        /// <summary>행동을 재생하는 중이면 true. 이때는 플레이어가 대답을 보내지 못한다.</summary>
        public bool Busy => running != null;

        // Both the cat and humanoid surfaces cover the living room.
        public static NavMeshQueryFilter HumanPath => new() { agentTypeID = 0, areaMask = NavMesh.AllAreas };

        public MomWalker Walker => walker;

        public void Setup(House house, Camera view, Vector3 playerFeet)
        {
            this.house = house;
            collectedSofaShard = false;
            sawDrawerShards = false;
            walker = GetComponent<MomWalker>();
            AttachAgent();
            this.view = view;
            // 엄마가 들어오면 청소기는 그 자리에 멈춰 있다. 엄마가 청소하려고 켤 때만 다시 돈다.
            if (house.vacuum) house.vacuum.enabled = false;
            follow = MomFollowView.Create(view, playerFeet, transform);
            gaze = GetComponent<MomGaze>();
            if (!gaze) gaze = gameObject.AddComponent<MomGaze>();
            face = GetComponent<MomFace>();
            if (!face) face = gameObject.AddComponent<MomFace>();
            face.Set(MomMood.Cheerful);
            LookAtChild(true);
            var animator = GetComponentInChildren<Animator>();
            hand = animator && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.RightHand) : null;
            walker.Pose.Play(MomPose.Idle);
        }

        private void AttachAgent()
        {
            if (GetComponent<NavMeshAgent>()) return;
            if (!NavMesh.SamplePosition(transform.position, out var hit, 1.5f, HumanPath))
            {
                Debug.LogWarning("[MomActionDirector] 엄마 근처에 NavMesh가 없어 직선으로 이동한다. 바닥에 NavMeshSurface를 굽는다.", this);
                return;
            }
            transform.position = hit.position;
            var agent = gameObject.AddComponent<NavMeshAgent>();
            agent.radius = .25f;
            agent.height = 1.6f;
            agent.acceleration = 8f;
            agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        }

        /// <summary>
        /// 행동 하나를 재생한다. 도착해서 볼 차례가 되면 arrive를 부르고, 그 반환값(새로 본 관찰)으로 반응한다.
        /// 모두 끝나면 Busy가 false가 된다.
        /// </summary>
        public void Perform(MomAction action, Func<IReadOnlyList<Obs>> arrive)
        {
            if (Busy) throw new InvalidOperationException("Mom is already acting.");
            running = StartCoroutine(Run(action, arrive));
        }

        /// <summary>질문할 때의 몸짓. 단서가 있는 쪽을 가리킨 뒤 플레이어를 보고 말투 단계에 맞는 자세를 한다.</summary>
        public void Ask(IssueId? issue, Tone tone, bool warned = false)
        {
            if (Busy) return;
            if (issue.HasValue || warned || tone != Tone.Angel) Suspect();
            running = StartCoroutine(AskRoutine(issue, tone, warned));
        }

        /// <summary>엔딩 몸짓. 대화가 끝나면 한 번 부른다.</summary>
        public void Finish(Ending ending, Tone tone)
        {
            if (running != null) StopCoroutine(running);
            running = StartCoroutine(EndingRoutine(ending, tone));
        }

        /// <summary>판을 다시 시작할 때 진행 중인 행동을 버린다.</summary>
        public void Cancel()
        {
            if (running != null) StopCoroutine(running);
            running = null;
            walker.Stop();
        }

        private void OnDestroy()
        {
            if (follow) Destroy(follow.gameObject);
            if (glancePoint) Destroy(glancePoint.gameObject);
        }

        // ---------------- 행동 ----------------

        /// <summary>엄마가 아이 눈을 바라보거나(true) 시선을 거둔다(false).</summary>
        private void LookAtChild(bool on)
        {
            if (gaze) gaze.Target = on && view ? view.transform : null;
        }

        private IEnumerator Run(MomAction action, Func<IReadOnlyList<Obs>> arrive)
        {
            LookAtChild(false);
            lastLooked = null;
            var place = action.Place;
            if (place != Place.Entrance && place != Place.LaundryBasket) face.Set(MomMood.Inspecting);
            Vector3 look = LookTarget(place);

            if (place == Place.Entrance)
            {
                // 현관에서는 제자리에서 거실 쪽을 훑어본다.
                yield return Turn(look);
                yield return Hold(MomPose.Idle, glanceSeconds);
            }
            else
            {
                if (place == Place.Veranda) yield return OpenOnTheWay(house.openings ? house.openings.BalconySlider : null);
                yield return Walk(StandPoint(place, look), look);
                yield return Act(action);
            }

            var seen = arrive();
            if (seen.Contains(Obs.OpenDrawerShards)) sawDrawerShards = true;
            // 새 흔적을 찾으면 잠깐 굳은 얼굴을 한다. 그 뒤 표정은 다음 질문의 의심도가 정한다.
            if (seen.Any(IsEvidence))
            {
                Suspect();
                face.Flash(new MomMood(0, 40, 80), 2.5f);
            }
            yield return React(place, seen);
            // 본 것을 곱씹듯 잠시 더 보고 나서 돌아선다.
            walker.Pose.Play(MomPose.Idle);
            yield return Wait(lingerSeconds);
            justInspected = lastLooked ?? Anchor(place) ?? look;
            // 여기서는 돌아서지 않는다. 바로 다음 확인으로 가면 그대로 걸어가고,
            // 할 말(질문, 엔딩)이 생기면 Ask/Finish가 그때 아이 쪽으로 돌아선다.
            running = null;
        }

        private IEnumerator Act(MomAction action)
        {
            if (action.Kind == MomActionKind.RunVacuum)
            {
                yield return CleanWithVacuum();
                walker.Pose.Play(MomPose.Idle);
                yield break;
            }
            switch (action.Place)
            {
                case Place.LivingRoom:
                case Place.LaundryBasket:
                    yield return Hold(MomPose.LookDown, lookSeconds);
                    break;
                case Place.PotBack:
                    yield return TurnPot();
                    break;
                case Place.Veranda:
                    yield return Hold(MomPose.LookDown, lookSeconds * .6f);
                    if (action.CollectLaundry && house.household)
                    {
                        walker.Pose.Play(MomPose.Reach);
                        yield return Wait(laundrySeconds);
                        carriedLaundry.AddRange(house.household.TakeHangingLaundry());
                    }
                    break;
                case Place.Sofa:
                case Place.TrashCan:
                case Place.Vacuum:
                    yield return Hold(MomPose.Crouch, action.Kind == MomActionKind.Search ? searchSeconds : lookSeconds);
                    break;
            }
            walker.Pose.Play(MomPose.Idle);
        }

        private IEnumerator React(Place place, IReadOnlyList<Obs> seen)
        {
            // 소파 밑에서 조각을 찾으면 하나 꺼내 들고 돌아선다.
            if (place == Place.Sofa && seen.Contains(Obs.ShardsFound) && house.repair && house.repair.underSofa)
            {
                var shards = house.repair.underSofa.GetStoredShards();
                if (shards.Count > 0 && !collectedSofaShard) Carry(shards[0].transform);
            }
            // 걷은 빨래는 거실 빨래통에 넣는다.
            if (carriedLaundry.Count > 0)
            {
                if (house.laundryBasket)
                {
                    Vector3 basket = house.laundryBasket.transform.position;
                    yield return Walk(StandPoint(basket, .7f), basket);
                    walker.Pose.Play(MomPose.Reach);
                    yield return Wait(.6f);
                    foreach (var id in carriedLaundry) house.laundryBasket.TryReceive(id);
                }
                carriedLaundry.Clear();
            }
        }

        private static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        private static bool IsEvidence(Obs obs) =>
            obs != Obs.SoilInBin && obs != Obs.NoSoilInBin && obs != Obs.SoilInPan
            && obs != Obs.SofaClear && obs != Obs.TrashClear && obs != Obs.VacuumRan && obs != Obs.VacuumDocked
            && obs != Obs.ColorOkBack && obs != Obs.WindowClosed && obs != Obs.ToyInBasket;

        private IEnumerator AskRoutine(IssueId? issue, Tone tone, bool warned)
        {
            face.Set(MomMood.ForTone(tone));
            if (warned) face.Flash(MomMood.Caught, 3f);
            var clue = issue.HasValue ? ClueOf(issue.Value) : null;
            bool fresh = clue.HasValue && !(justInspected.HasValue && Flat(justInspected.Value - clue.Value).magnitude < 1.5f);
            justInspected = null;
            // 몸은 아이 쪽으로 돌린다. 단서에는 등을 돌리지 않는다.
            if (follow) yield return Turn(follow.transform.position);
            if (fresh && Vector3.Distance(clue.Value, transform.position) < 8f)
            {
                Vector3 toChild = follow ? Flat(follow.transform.position - transform.position) : transform.forward;
                bool inFront = Vector3.Angle(toChild, Flat(clue.Value - transform.position)) <= turnToClueAngle;
                // 고개만 잠깐 단서 쪽으로 돌려 본다.
                yield return Glance(clue.Value);
                // 손가락질은 단서가 아이 쪽 앞에 있고 화났을 때만 한다.
                if (inFront && tone >= Tone.Angry && !warned) yield return Hold(MomPose.Angry, pointSeconds);
            }
            // 목 긋기는 경고하거나 크게 화났을 때만 한다.
            walker.Pose.Play(warned || tone >= Tone.AboutToExplode ? MomPose.Threaten : tone >= Tone.Angry ? MomPose.Angry : MomPose.Idle);
            LookAtChild(true);
            running = null;
        }

        private Transform glancePoint;

        /// <summary>몸은 그대로 두고 고개만 잠깐 그곳을 본다.</summary>
        private IEnumerator Glance(Vector3 at)
        {
            if (!gaze) yield break;
            if (!glancePoint) glancePoint = new GameObject("Mom Glance Point").transform;
            glancePoint.position = at + Vector3.up * .2f;
            gaze.Target = glancePoint;
            yield return Wait(.9f);
            LookAtChild(true);
            yield return Wait(.3f);
        }

        private IEnumerator EndingRoutine(Ending ending, Tone tone)
        {
            walker.Stop();
            if (follow)
            {
                Vector3 player = follow.transform.position;
                // 들킴: 엄마가 성큼 다가온다. 실제로 때리는 장면은 넣지 않는다.
                if (ending == Ending.Caught && Vector3.Distance(player, transform.position) > 1.4f)
                    yield return Walk(StandPoint(player, 1.1f), player);
                yield return Turn(player);
            }
            LookAtChild(true);
            switch (ending)
            {
                case Ending.Happy:
                    face.Set(new MomMood(100, 0, 0));
                    walker.Pose.Play(MomPose.Idle);
                    break;
                case Ending.HalfCaught: // "근데 엄마 다 알고 있다?" — 웃음 없이 경고한다.
                    face.Set(new MomMood(0, 75, 45));
                    walker.Pose.Play(MomPose.Threaten);
                    break;
                case Ending.Caught:
                    face.Set(MomMood.Caught);
                    walker.Pose.Play(MomPose.Threaten);
                    break;
                default: // 고백: 화는 났지만 위협하지는 않는다.
                    face.Set(new MomMood(0, 10, 75));
                    walker.Pose.Play(MomPose.Angry);
                    break;
            }
            running = null;
        }


        // ---------------- 동작 단위 ----------------

        private IEnumerator Walk(Vector3 stand, Vector3 look)
        {
            bool done = false;
            walker.GoTo(stand, look, () => done = true);
            while (!done) yield return null;
        }

        private IEnumerator Turn(Vector3 look)
        {
            bool done = false;
            walker.TurnTo(look, () => done = true);
            while (!done) yield return null;
        }

        private IEnumerator Hold(MomPose pose, float seconds)
        {
            walker.Pose.Play(pose);
            yield return Wait(seconds);
        }

        private static IEnumerator Wait(float seconds)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime) yield return null;
        }

        /// <summary>닫힌 문이면 문 앞까지 걸어가 직접 연다. 열려 있으면 그냥 그 통로로 지나간다.</summary>
        private IEnumerator OpenOnTheWay(HouseOpening door)
        {
            if (!door || door.IsOpen) yield break;
            Vector3 handle = door.transform.position;
            yield return Walk(StandPoint(handle, .6f), handle);
            walker.Pose.Play(MomPose.Reach);
            door.Open();
            while (door.IsMoving) yield return null;
            // 움직이는 문짝이 길에서 비켜난 것이 NavMesh에 반영될 때까지 한 프레임 기다린다.
            yield return null;
            walker.Pose.Play(MomPose.Idle);
        }

        /// <summary>
        /// 청소기 버튼을 누르고 지켜본다. 소파 밑에 숨긴 조각이 있으면 청소기가 하나를 끌고 나오고,
        /// 엄마가 가서 집어 든다. 판정은 MomConversation이 하고 여기서는 실제 물건만 움직인다.
        /// </summary>
        private IEnumerator CleanWithVacuum()
        {
            var vacuum = house.vacuum;
            walker.Pose.Play(MomPose.Reach);
            yield return Wait(.7f);
            if (vacuum && !vacuum.enabled) vacuum.enabled = true;
            walker.Pose.Play(MomPose.Idle);

            // 청소기가 도는 동안 눈으로 따라간다.
            for (float t = 0; t < vacuumSeconds; t += Time.deltaTime)
            {
                if (vacuum) TurnToward(vacuum.transform.position);
                yield return null;
            }

            if (collectedSofaShard) yield break;
            var under = house.repair ? house.repair.underSofa : null;
            var stored = under ? under.GetStoredShards() : null;
            if (stored == null || stored.Count == 0) yield break;

            // 소파 밑에서 방 안쪽으로 조각 하나가 밀려 나온다.
            var shard = stored[0].transform;
            foreach (var body in shard.GetComponentsInChildren<Rigidbody>()) body.isKinematic = true;
            shard.SetParent(null, true);
            Vector3 from = shard.position;
            Vector3 outward = Flat(transform.position - under.transform.position).normalized;
            Vector3 to = under.transform.position + outward * .9f;
            if (NavMesh.SamplePosition(to, out var floor, 1f, HumanPath)) to = floor.position;
            to.y = .02f;
            for (float t = 0; t < 1f; t += Time.deltaTime)
            {
                shard.position = Vector3.Lerp(from, to, Mathf.SmoothStep(0, 1, t));
                TurnToward(shard.position);
                yield return null;
            }
            shard.position = to;
            lastLooked = to;

            // 엄마가 다가가 집어 든다.
            yield return Walk(StandPoint(to, .55f), to);
            yield return Hold(MomPose.Crouch, 1f);
            Carry(shard);
        }

        /// <summary>제자리에서 몸만 천천히 그쪽으로 돌린다 (지켜보기용).</summary>
        private void TurnToward(Vector3 target)
        {
            Vector3 dir = Flat(target - transform.position);
            if (dir.sqrMagnitude < .01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), 120f * Time.deltaTime);
        }

        private IEnumerator TurnPot()
        {
            var pot = house.planters ? house.planters.RootAt(0) : null;
            walker.Pose.Play(MomPose.Reach);
            if (!pot)
            {
                yield return Wait(lookSeconds);
                yield break;
            }
            Quaternion start = pot.rotation, back = Quaternion.AngleAxis(180f, Vector3.up) * start;
            yield return Rotate(pot, start, back, .8f);
            walker.Pose.Play(MomPose.LookDown);
            yield return Wait(lookSeconds);
            yield return Rotate(pot, back, start, .8f);
        }

        private static IEnumerator Rotate(Transform target, Quaternion from, Quaternion to, float seconds)
        {
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                target.rotation = Quaternion.Slerp(from, to, Mathf.SmoothStep(0, 1, t / seconds));
                yield return null;
            }
            target.rotation = to;
        }

        private void Carry(Transform item)
        {
            collectedSofaShard = true;
            foreach (var body in item.GetComponentsInChildren<Rigidbody>()) body.isKinematic = true;
            foreach (var collider in item.GetComponentsInChildren<Collider>()) collider.enabled = false;
            item.SetParent(hand ? hand : transform, true);
            item.localPosition = hand ? Vector3.zero : new Vector3(.25f, 1.05f, .35f);
        }

        // ---------------- 자리 ----------------

        /// <summary>장소에서 바라볼 지점. 씬에 MomInspectionPoint가 있으면 그것을 따른다.</summary>
        private Vector3 LookTarget(Place place)
        {
            var point = MomInspectionPoint.Find(place);
            if (point) return point.StandPosition + point.FacingFrom(point.StandPosition);
            var target = Anchor(place);
            return target ?? transform.position + transform.forward;
        }

        private Vector3 StandPoint(Place place, Vector3 look)
        {
            var point = MomInspectionPoint.Find(place);
            if (point) return point.StandPosition;
            float distance = place == Place.Veranda ? 1f : place == Place.Sofa ? 1.1f : .85f;
            return StandPoint(look, distance);
        }

        /// <summary>대상 주변에서 엄마가 걸어서 가장 빨리 닿는 서는 자리.</summary>
        private Vector3 StandPoint(Vector3 target, float distance)
        {
            target.y = transform.position.y;
            Vector3 best = target;
            float bestLength = float.MaxValue;
            var path = new NavMeshPath();
            for (int i = 0; i < 12; i++)
            {
                var dir = Quaternion.Euler(0, i * 30f, 0) * Vector3.forward;
                if (!NavMesh.SamplePosition(target + dir * distance, out var hit, .4f, HumanPath)) continue;
                // 벽 너머 자리는 쓰지 않는다. 허리 높이에서 대상까지 막힌 데가 없어야 한다.
                if (Blocked(hit.position, target)) continue;
                if (!NavMesh.CalculatePath(transform.position, hit.position, HumanPath, path)
                    || path.status != NavMeshPathStatus.PathComplete) continue;
                float length = 0f;
                for (int c = 1; c < path.corners.Length; c++) length += Vector3.Distance(path.corners[c - 1], path.corners[c]);
                if (length < bestLength) { bestLength = length; best = hit.position; }
            }
            if (bestLength < float.MaxValue) return best;
            // NavMesh가 없거나 닿을 수 없으면 엄마 쪽에서 다가간다.
            var from = transform.position - target;
            from.y = 0;
            return target + (from.sqrMagnitude > .01f ? from.normalized : Vector3.forward) * distance;
        }

        private static bool Blocked(Vector3 stand, Vector3 target)
        {
            Vector3 from = stand + Vector3.up * 1.1f, to = new Vector3(target.x, from.y, target.z);
            Vector3 dir = to - from;
            float length = dir.magnitude - .3f;
            return length > 0f && Physics.Raycast(from, dir.normalized, length, ~0, QueryTriggerInteraction.Ignore);
        }

        private Vector3? Anchor(Place place)
        {
            switch (place)
            {
                case Place.Entrance:
                case Place.LivingRoom:
                case Place.PotBack:
                    return house.planters ? house.planters.table.position : (Vector3?)null;
                case Place.Veranda:
                    return house.household ? house.household.RackPosition : null;
                case Place.Sofa:
                    return house.repair && house.repair.underSofa ? house.repair.underSofa.transform.position : (Vector3?)null;
                case Place.LaundryBasket:
                    return house.laundryBasket ? house.laundryBasket.transform.position : (Vector3?)null;
                case Place.TrashCan:
                    return house.trashBin ? house.trashBin.transform.position : (Vector3?)null;
                case Place.Vacuum:
                    return house.vacuum ? house.vacuum.transform.position : (Vector3?)null;
                default:
                    return null;
            }
        }

        /// <summary>질문하면서 가리킬 단서의 위치</summary>
        private Vector3? ClueOf(IssueId issue)
        {
            switch (issue)
            {
                case IssueId.Pot:
                case IssueId.Plant:
                case IssueId.Glue:
                case IssueId.Color:
                    return Anchor(Place.LivingRoom);
                case IssueId.Veranda:
                case IssueId.ReplantedPot:
                    return Anchor(Place.Veranda);
                case IssueId.Shards:
                    return sawDrawerShards ? null : Anchor(Place.Sofa);
                default:
                    return null;
            }
        }
    }
}
