using System;
using System.Collections.Generic;
using MomsComing;
using MomsComing.PlanterPrototype;
using UnityEngine;
using Entry = Home.HouseholdItems.Entry;

namespace Home
{
    /// <summary>The House_Copy actions available on the shared first-person interaction ray.</summary>
    [DefaultExecutionOrder(50)]
    [RequireComponent(typeof(HouseholdItems))]
    public sealed class HouseInteractionController : FirstPersonInteraction
    {
        [Serializable]
        public sealed class Hanger
        {
            public Transform hook;
            public Transform shoulders;
            [NonSerialized] internal Entry garment;
            [NonSerialized] internal BoxCollider target;

            internal void SetGarment(Entry item)
            {
                garment = item;
                // The rack and its hanger pivots use local Z as up. Keep the hit area
                // narrow across the rail so adjacent garments remain individually selectable.
                target.center = new Vector3(0, 0, item == null ? -.10f : -.38f);
                target.size = item == null ? new Vector3(.44f, .10f, .25f)
                    : new Vector3(.49f, .12f, item.id == HouseholdItemId.HoneyTee ? .48f : .66f);
            }
        }

        public ItemReceiver dustpan;
        public MomsComing.CatAI.HouseCatInteraction catInteraction;
        public HousePlanters planters;
        HouseRepair Repair => planters ? planters.repair : null;
        [SerializeField] BoxCollider broom;
        [SerializeField] Vector3 panPosition = new(-.28f, -.16f, .405f);
        [SerializeField] Vector3 broomPosition = new(.30f, -.185f, .41f);
        [SerializeField, Min(.05f)] float panSize = .29f;
        [SerializeField, Min(.05f)] float broomSize = .38f;
        public Hanger[] hangers;
        [SerializeField, Tooltip("아이 독백으로 주는 힌트의 난이도")] ChildMonologue monologue = new();
        [SerializeField, Tooltip("왼쪽 아래 조작키 목록")] ControlsGuide controls = new();
        public bool HoldingDustpan { get; private set; }
        protected override Transform OtherHand => HoldingDustpan ? broom.transform : null;
        public HouseholdItemId HeldGarment => garment?.id ?? HouseholdItemId.None;
        protected override Transform HeldTransform => HoldingDustpan ? dustpan.transform :
            garment != null ? garment.source : planters && planters.Held ? planters.Held :
            Repair && Repair.Held ? Repair.Held.transform : catInteraction ? catInteraction.Held : null;
        protected override bool PromptUrgent => action == Action.Cat && catInteraction.Ready;
        protected override string ShownPrompt => ChildMonologue.Label(FocusPrompt);
        protected override string SecondaryPrompt => ChildMonologue.Feedback(FocusPrompt) ?? (HoldingDustpan ? panStatus :
            catInteraction && catInteraction.JustScared ? "[Ctrl] 살금살금 걷기" : Repair ? Repair.Hint : null);
        protected override void OnFocusUpdated()
        {
            monologue.Tick(Noticed, Carried);
            controls.Tick();
        }
        protected override void DrawOverlay(float centerX, float height)
        {
            monologue.Draw(centerX, height);
            controls.Draw(height);
        }

        Thought? Noticed => action == Action.Planter ? planters.FocusThought :
            action == Action.Repair ? Repair.FocusThought : null;
        Thought? Carried
        {
            get
            {
                if (HoldingDustpan) return dustpan.Count > 0 ? Thought.EmptyDustpan : null;
                if (garment != null) return Thought.HoldLaundry;
                if (planters && planters.Held) return planters.HeldThought;
                if (Repair && Repair.Held) return Repair.HeldThought;
                return catInteraction ? catInteraction.HeldThought : null;
            }
        }

        enum Action { None, Toggle, TakePan, ReturnPan, Sweep, EmptyPan, TakeClothes, Hang, Store, Cat, Planter, DropPlanter, Repair, DropShard, ToggleVacuum }
        Action action;
        Vector3 floorPosition;
        HouseOpening opening;
        ItemReceiver receiver;
        Entry trash, garment;
        SoilSpillEffect soil;
        Hanger hanger;
        readonly Dictionary<Collider, Hanger> slots = new();
        readonly Dictionary<Collider, Entry> litter = new();
        readonly HeldItemShadows heldShadows = new();
        readonly HeldItemShadows broomShadows = new();
        Transform panHome, broomHome;
        Collider[] panColliders;
        Vector3 garmentScale;
        string panStatus;

        internal readonly HashSet<HouseholdItemId> initialLaundry = new();
        RobotVacuumDrive focusedVacuum;

        void Awake()
        {
            var catalog = GetComponent<HouseholdItems>();
            foreach (var item in catalog.Entries)
            {
                if (item.shape == HouseholdItems.Shape.FoldedClothes) continue;
                var mesh = item.source.GetComponentInChildren<MeshFilter>();
                var bounds = mesh.sharedMesh.bounds;
                var target = Trigger(mesh.transform, bounds.center, bounds.size + Vector3.one * .045f);
                litter.Add(target, item);
            }

            foreach (var slot in hangers)
            {
                var root = slot.hook.parent;
                Entry item = null;
                if (catalog.TryGetId(root, out var id))
                {
                    // The original FBX groups the cloth, buttons and hanger together.
                    // Leave the wood and hook on the rail when carrying just the fabric.
                    item = catalog.Find(id);
                    root = MakeAnchor(root, "Hanger");
                    slot.hook.SetParent(root, true);
                    slot.shoulders.SetParent(root, true);
                }
                slot.target = Trigger(root, Vector3.zero, Vector3.one);
                if (item != null) initialLaundry.Add(item.id);
                slot.SetGarment(item);
                slots.Add(slot.target, slot);
            }

            var pan = dustpan.transform;
            panHome = MakeAnchor(pan, "Dustpan return");
            broomHome = MakeAnchor(broom.transform, "Broom return");
            Trigger(pan, new Vector3(0, .08f, .42f), new Vector3(.12f, .10f, .72f));
            panColliders = pan.GetComponentsInChildren<Collider>();
            Trigger(panHome, new Vector3(0, -.08f, .27f), new Vector3(.42f, .41f, .58f));
            DrawReturnMark(panHome, pan.GetComponentInChildren<MeshRenderer>().sharedMaterial);
            panHome.gameObject.SetActive(false);
            dustpan.ContentsChanged += OnPanChanged;
        }

        void OnPanChanged(ItemReceiver pan)
        {
            if (!HoldingDustpan) return;
            heldShadows.Apply(pan.transform);
            panStatus = $"쓰레받이  {pan.Count} / {pan.Capacity}";
        }

        protected override void OnDestroy()
        {
            if (dustpan) dustpan.ContentsChanged -= OnPanChanged;
            heldShadows.Release();
            broomShadows.Release();
            base.OnDestroy();
        }

        static BoxCollider Trigger(Transform parent, Vector3 center, Vector3 size)
        {
            var box = parent.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = center;
            box.size = size;
            return box;
        }

        static Transform MakeAnchor(Transform source, string label)
        {
            var anchor = new GameObject(label).transform;
            anchor.SetParent(source.parent, false);
            anchor.SetLocalPositionAndRotation(source.localPosition, source.localRotation);
            anchor.localScale = source.localScale;
            return anchor;
        }

        static void DrawReturnMark(Transform home, Material paint)
        {
            var line = home.gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.widthMultiplier = .014f;
            line.numCornerVertices = 4;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.sharedMaterial = paint;
            line.positionCount = 4;
            line.SetPositions(new[] { new Vector3(-.18f, -.26f, .01f), new Vector3(.18f, -.26f, .01f),
                new Vector3(.18f, .10f, .01f), new Vector3(-.18f, .10f, .01f) });
        }

        protected override void ClearFocus()
        {
            base.ClearFocus();
            if (Repair) Repair.ClearFocus();
            if (planters) planters.ClearFocus();
            action = Action.None;
            opening = null;
            receiver = null;
            hanger = null;
            trash = null;
            soil = null;
        }

        FocusResult Select(Action next, string prompt)
        {
            action = next;
            FocusPrompt = prompt;
            return FocusResult.Selected;
        }

        protected override bool HandleExtraInput()
        {
            var keys = UnityEngine.InputSystem.Keyboard.current;
            if (!Repair || !Repair.CanStart || keys == null ||
                !(keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame)) return false;
            return Repair.TryStart();
        }

        protected override bool FocusFallback(Ray ray)
        {
            bool shard = Repair && Repair.Held && !Repair.Controller.IsActive;
            if (!shard && (!planters || !planters.Held)) return false;
            var bounds = shard ? Repair.Held.FloorBounds : planters.HeldBounds;
            if (!TryGetFloorPosition(ray, bounds, out floorPosition))
            {
                FocusPrompt = "바닥에 내려놓을 공간이 필요합니다";
                return false;
            }
            if (shard) Select(Action.DropShard, "[E] 화분 조각 바닥에 놓기");
            else Select(Action.DropPlanter, planters.FloorPrompt);
            return true;
        }

        protected override FocusResult FocusHit(RaycastHit hit)
        {
            var collider = hit.collider;
            if (Repair && (!HeldTransform || Repair.Held))
            {
                var prompt = Repair.Focus(hit);
                if (prompt != null) return Select(Action.Repair, prompt);
                if (collider == Repair.storage.glue.pickupCollider) return FocusResult.Ignore;
            }
            if (planters && (!HeldTransform || planters.Held))
            {
                string prompt = planters.Focus(collider);
                if (prompt != null) return Select(Action.Planter, prompt);
            }
            if (catInteraction && !HoldingDustpan && garment == null && !(planters && planters.Held) && !(Repair && Repair.Held))
            {
                string prompt = catInteraction.Focus(collider);
                if (prompt != null) return Select(Action.Cat, prompt);
            }
            focusedVacuum = collider.GetComponentInParent<RobotVacuumDrive>();
            if (focusedVacuum && HeldTransform == null)
                return Select(Action.ToggleVacuum, focusedVacuum.enabled ? "[E] 로봇청소기 멈추기" : "[E] 로봇청소기 켜기");
            opening = collider.GetComponentInParent<HouseOpening>();
            if (opening != null && opening.CanPlayerInteract)
                return Select(Action.Toggle, opening.IsOpen ? "[E] 닫기" : "[E] 열기");

            if (HoldingDustpan && collider.transform == panHome)
                return Select(Action.ReturnPan, "[E] 쓰레받이 반납");

            if (slots.TryGetValue(collider, out hanger))
            {
                if (hanger.garment == null)
                    return garment != null ? Select(Action.Hang, "[E] 옷걸이에 걸기") : FocusResult.Ignore;
                if (HeldTransform == null)
                    return Select(Action.TakeClothes, "[E] 빨래 걷기");
                return FocusResult.Blocked;
            }

            if (litter.TryGetValue(collider, out trash))
            {
                if (HoldingDustpan && dustpan.CanReceive(trash.id))
                    return Select(Action.Sweep, "[E] 쓰레기 담기");
                if (HeldTransform == null) FocusPrompt = "쓰레받이가 필요합니다";
                else if (HoldingDustpan && dustpan.Count >= dustpan.Capacity) FocusPrompt = "쓰레받이가 가득 찼습니다";
                return FocusResult.Blocked;
            }

            soil = collider.GetComponentInParent<SoilSpillEffect>();
            if (soil)
            {
                if (HoldingDustpan && dustpan.CanReceiveSoil(soil))
                    return Select(Action.Sweep, "[E] 흙 담기");
                if (!HoldingDustpan)
                {
                    // A soil trigger can overlap a pickable shard or root.
                    if (!HeldTransform) FocusPrompt = "쓰레받이가 필요합니다";
                    return FocusResult.Ignore;
                }
                FocusPrompt = soil.CanCollect
                    ? "쓰레받이가 가득 찼습니다" : "흙이 쏟아지는 중입니다";
                return FocusResult.Blocked;
            }

            receiver = collider.GetComponentInParent<ItemReceiver>();
            if ((collider == broom || receiver == dustpan) && HeldTransform == null)
                return Select(Action.TakePan, "[E] 쓰레받이와 빗자루 들기");
            if (receiver == null) return FocusResult.Ignore;
            if (HoldingDustpan && dustpan.CanTransferTo(receiver))
                return Select(Action.EmptyPan, "[E] 쓰레기통에 비우기");
            if (garment != null && receiver.CanReceive(garment.id))
                return Select(Action.Store, "[E] 빨래통에 넣기");
            return FocusResult.Blocked;
        }

        protected override bool InteractWithFocus()
        {
            if (viewCamera == null) return false;
            switch (action)
            {
                case Action.Repair:
                    if (!Repair.Use()) return false;
                    break;
                case Action.Planter:
                    if (!planters.Use(viewCamera)) return false;
                    break;
                case Action.DropPlanter:
                    if (!planters.DropAt(floorPosition)) return false;
                    break;
                case Action.DropShard:
                    if (!Repair.DropAt(floorPosition)) return false;
                    break;
                case Action.Cat:
                    if (!catInteraction.Use()) return false;
                    break;
                case Action.ToggleVacuum:
                    if (!focusedVacuum) return false;
                    focusedVacuum.ToggleByPlayer();
                    break;
                case Action.Toggle:
                    opening.Toggle();
                    break;
                case Action.TakePan:
                    foreach (var part in panColliders) part.enabled = false;
                    broom.enabled = false;
                    HoldingDustpan = true;
                    // The open lip faces away from the player along camera forward.
                    Carry(dustpan.transform, panPosition, new Vector3(-8, 12, -18), panSize, .78f);
                    Carry(broom.transform, broomPosition, new Vector3(-3, 162, -14), broomSize, 1.41f);
                    broomShadows.Apply(broom.transform);
                    OnPanChanged(dustpan);
                    panHome.gameObject.SetActive(true);
                    break;
                case Action.ReturnPan:
                    heldShadows.Release();
                    broomShadows.Release();
                    RestoreAt(dustpan.transform, panHome);
                    RestoreAt(broom.transform, broomHome);
                    panHome.gameObject.SetActive(false);
                    foreach (var part in panColliders) part.enabled = true;
                    broom.enabled = true;
                    HoldingDustpan = false;
                    break;
                case Action.Sweep:
                    if (soil)
                    {
                        if (!HoldingDustpan || !dustpan.TryReceiveSoil(soil)) return false;
                        break;
                    }
                    if (!dustpan.TryReceive(trash.id)) return false;
                    trash.source.gameObject.SetActive(false);
                    break;
                case Action.EmptyPan:
                    if (!dustpan.TryTransferTo(receiver)) return false;
                    break;
                case Action.TakeClothes:
                    garment = hanger.garment;
                    hanger.SetGarment(null);
                    garmentScale = garment.source.localScale;
                    Carry(garment.source, holdPosition, holdEulerAngles, heldDisplaySize, .80f);
                    heldShadows.Apply(garment.source);
                    break;
                case Action.Hang:
                    heldShadows.Release();
                    RestoreAt(garment.source, hanger.target.transform);
                    hanger.SetGarment(garment);
                    garment = null;
                    break;
                case Action.Store:
                    if (!receiver.TryReceive(garment.id)) return false;
                    heldShadows.Release();
                    garment.source.gameObject.SetActive(false);
                    garment.source.SetParent(transform, false);
                    garment.source.localScale = garmentScale;
                    garment = null;
                    break;
                default:
                    return false;
            }
            switch (action)
            {
                case Action.TakePan:
                case Action.TakeClothes:
                    SoundManager.Play(Cue.Pickup);
                    break;
                case Action.Sweep:
                    SoundManager.Play(Cue.Sweep);
                    break;
                case Action.ReturnPan:
                case Action.EmptyPan:
                case Action.Store:
                case Action.Hang:
                    SoundManager.Play(Cue.Drop);
                    break;
            }
            ClearFocus();
            return true;
        }

        /// <summary>
        /// Takes every garment still hanging on the rack, as Mom does on her routine, and hides it.
        /// Returns the ids so the caller can store them in the laundry basket.
        /// </summary>
        public List<HouseholdItemId> TakeHangingLaundry()
        {
            var taken = new List<HouseholdItemId>();
            foreach (var slot in hangers)
            {
                if (slot.garment == null) continue;
                taken.Add(slot.garment.id);
                slot.garment.source.gameObject.SetActive(false);
                slot.SetGarment(null);
            }
            if (taken.Count > 0) ClearFocus();
            return taken;
        }

        /// <summary>World position of the drying rack, or null when the house has no hangers.</summary>
        public Vector3? RackPosition
        {
            get
            {
                if (hangers == null || hangers.Length == 0) return null;
                var sum = Vector3.zero;
                foreach (var slot in hangers) sum += slot.hook.position;
                return sum / hangers.Length;
            }
        }

        void Carry(Transform item, Vector3 position, Vector3 angles, float size, float height)
        {
            // Keep both tools within the view on narrower displays.
            if (HoldingDustpan) position.x *= Mathf.Min(1f, viewCamera.aspect / 1.7f);
            // The two tools and the hanging clothes are Z-up FBX nodes.
            var rotation = Quaternion.Euler(angles) * Quaternion.Euler(-90, 0, 0);
            AttachToHand(item, viewCamera.transform, position, rotation, size, height);
        }

        static void RestoreAt(Transform item, Transform anchor)
        {
            item.SetParent(anchor.parent, false);
            item.SetLocalPositionAndRotation(anchor.localPosition, anchor.localRotation);
            item.localScale = anchor.localScale;
        }
    }
}
