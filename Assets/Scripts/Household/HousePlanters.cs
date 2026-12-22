using System;
using System.Collections.Generic;
using MomsComing;
using MomsComing.PlanterPrototype;
using UnityEngine;

namespace Home
{
    /// <summary>One round of House_Cat_Planters. HouseInteractionController owns the ray and E input.</summary>
    public sealed class HousePlanters : MonoBehaviour
    {
        public Transform table;
        public HouseRepair repair;
        public HouseKickoff kickoff;
        public Transform[] balcony;
        public GameObject clay, fluted, porcelain;
        public Rigidbody pilea;
        public Material markerMaterial;
        [Tooltip("들킬 확률(%). -1은 미정이며 자동 판정하지 않습니다.")]
        public DetectionChances chances = new();

        sealed class Plant
        {
            public Foliage kind;
            public Rigidbody body;
            public MeshFilter foliage;
            public Pot owner;
        }

        sealed class Pot
        {
            public Ceramic kind;
            public Transform root;
            public BreakablePlanter shell;
            public float depth;
            public Plant plant;
            public Slot slot;
            public MeshCollider leaves;
            public CapsuleCollider stalk;
        }

        sealed class Slot
        {
            public Transform anchor;
            public Pot pot;
            public BoxCollider target;
            public LineRenderer marker;
            public MeshCollider leaves;
            public CapsuleCollider stalk;
        }

        readonly System.Random rng = new();
        readonly List<Plant> plants = new();
        readonly List<Pot> pots = new();
        readonly HeldItemShadows shadows = new();
        static readonly Vector3 TableLaunch = new(1.14f, 1.62f, -2.65f);
        Slot[] slots;
        Transform round;
        bool roundStarted;
        Plant heldPlant, focusedPlant;
        Pot heldPot, focusedPot;
        Slot focusedSlot;
        Bounds heldBounds;
        public BreakablePlanter Hero { get; private set; }
        public BreakablePlanter OriginalBalconyPileaPot { get; private set; }
        // Repairing the pot does not erase the accident or its floor evidence.
        public bool IncidentOccurred { get; private set; }
        public Transform Held => heldPot != null ? heldPot.root : heldPlant?.body.transform;
        internal Thought? HeldThought => heldPlant != null ? Thought.HoldPlant : null;
        internal Thought? FocusThought => !Held && focusedPlant == null && focusedPot != null &&
            IncidentOccurred && focusedPot.slot != slots[0] && focusedPot.shell != Hero &&
            focusedPot.kind == PlanterRules.Hero.Pot ? Thought.TwinPot : null;
        internal string FloorPrompt => heldPot != null ? "[E] 화분 바닥에 놓기" : "[E] 식물 바닥에 놓기";
        public bool IsHolding(Foliage kind) => heldPlant?.kind == kind || heldPot?.plant?.kind == kind;

        public Vector3? PlantPosition(Foliage kind)
        {
            var plant = plants.Find(p => p.kind == kind);
            return plant?.body ? plant.body.position : (Vector3?)null;
        }

        // Slot zero is the original table position. Positions 1..6 belong to the balcony.
        public BreakablePlanter At(int index) => slots[index].pot?.shell;
        internal Collider LeavesAt(int index) => slots[index].leaves;
        public Ceramic? CeramicAt(int index) => slots[index].pot?.kind;
        // The whole planted pot (ceramic, soil and plant) placed in a slot, for presentation such as Mom turning it.
        public Transform RootAt(int index) => slots[index].pot?.root;
        public Foliage PlantAt(int index) => slots[index].pot?.plant?.kind ?? Foliage.None;

        public TableMatch InspectTable()
        {
            var pot = slots[0].pot;
            return pot == null || pot.shell.IsReleased ? TableMatch.MissingPot :
                PlanterRules.Compare(pot.kind, PlantAt(0));
        }

        public bool TryRollDetection(out bool detected) => chances.TryRoll(InspectTable(), out detected);

        void Awake()
        {
            slots = new Slot[7];
            slots[0] = MakeSlot(table);
            for (int i = 1; i < slots.Length; i++) slots[i] = MakeSlot(balcony[i - 1]);
            RestartRound();
        }

        Slot MakeSlot(Transform anchor)
        {
            var slot = new Slot { anchor = anchor };
            slot.target = anchor.gameObject.AddComponent<BoxCollider>();
            slot.target.center = Vector3.up * .045f;
            slot.target.size = new Vector3(.45f, .10f, .45f);
            slot.target.isTrigger = true;
            slot.marker = anchor.gameObject.AddComponent<LineRenderer>();
            slot.marker.sharedMaterial = markerMaterial;
            slot.marker.useWorldSpace = false;
            slot.marker.loop = true;
            slot.marker.widthMultiplier = .014f;
            slot.marker.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            slot.marker.positionCount = 36;
            for (int i = 0; i < slot.marker.positionCount; i++)
            {
                float a = i * (2 * Mathf.PI / slot.marker.positionCount);
                slot.marker.SetPosition(i, new Vector3(.22f * Mathf.Cos(a), .009f, .22f * Mathf.Sin(a)));
            }

            MakePlantAim(anchor, out slot.leaves, out slot.stalk);
            return slot;
        }

        static void MakePlantAim(Transform parent, out MeshCollider leaves, out CapsuleCollider stalk)
        {
            // Raycast the actual leaves. Gaps between leaves still expose the ceramic and soil.
            // The query mesh stays on the stationary slot and never becomes a dynamic nonconvex collider.
            var aim = new GameObject("Plant aim").transform;
            aim.SetParent(parent, false);
            leaves = aim.gameObject.AddComponent<MeshCollider>();
            leaves.excludeLayers = ~0;
            stalk = aim.gameObject.AddComponent<CapsuleCollider>();
            stalk.isTrigger = true;
            stalk.radius = .042f;
            stalk.center = Vector3.up * .33f;
            stalk.height = .25f;
            leaves.enabled = stalk.enabled = false;
        }

        public void RestartRound()
        {
            MomsComing.MomAI.GameplaySuspicionManager.Instance?.ResetRound();
            if (repair) repair.ResetRound();
            shadows.Release();
            if (round)
            {
                if (Held) Held.SetParent(round, false);
                round.gameObject.SetActive(false);
                Destroy(round.gameObject);
            }
            heldPlant = focusedPlant = null;
            heldPot = focusedPot = null;
            focusedSlot = null;
            pots.Clear();
            plants.Clear();
            foreach (var slot in slots) slot.pot = null;
            round = new GameObject("Planters in play").transform;
            round.SetParent(transform, false);
            IncidentOccurred = false;
            Hero = Spawn(slots[0], PlanterRules.Hero).shell;
            var choices = PlanterRules.Balcony(rng);
            OriginalBalconyPileaPot = null;
            for (int i = 0; i < choices.Length; i++)
            {
                var spawned = Spawn(slots[i + 1], choices[i]);
                if (choices[i].Pot == Ceramic.Clay && choices[i].Plant == Foliage.Pilea)
                    OriginalBalconyPileaPot = spawned.shell;
            }
            if (!kickoff || !kickoff.isActiveAndEnabled || roundStarted) Hero.Release();
            roundStarted = true;
            RefreshTargets();
        }

        Pot Spawn(Slot slot, PlanterRules.Choice choice)
        {
            var prefab = choice.Pot == Ceramic.Clay ? clay : choice.Pot == Ceramic.Fluted ? fluted : porcelain;
            var root = Instantiate(prefab, slot.anchor.position, slot.anchor.rotation, round).transform;
            var shell = root.GetComponentInChildren<BreakablePlanter>();
            var pot = new Pot { root = root, shell = shell, slot = slot, kind = choice.Pot,
                depth = shell.plantBody.transform.localPosition.y };
            slot.pot = pot;
            pots.Add(pot);
            MakePlantAim(round, out pot.leaves, out pot.stalk);
            shell.Fractured += OnBroken;
            // Give the base enough lift to clear the table edge before descending,
            // even when a balcony pot replaces the original.
            if (slot == slots[0]) shell.releaseVelocity = TableLaunch;

            // These art prefabs ship planted. Discard the bundled plant when the draw calls
            // for bare soil or for a different plant, without changing the shared prefab.
            var original = shell.plantBody;
            if (choice.Plant != Foliage.Broadleaf)
            {
                shell.SetPlant(null, null);
                original.gameObject.SetActive(false);
                Destroy(original.gameObject);
            }
            if (choice.Plant != Foliage.None)
            {
                var body = choice.Plant == Foliage.Broadleaf ? original : Instantiate(pilea, shell.transform);
                var plant = new Plant { body = body, kind = choice.Plant };
                foreach (var mesh in body.GetComponentsInChildren<MeshFilter>())
                    if (mesh.name.EndsWith("_Foliage", StringComparison.Ordinal)) plant.foliage = mesh;
                plants.Add(plant);
                Insert(pot, plant);
            }
            return pot;
        }

        static void Insert(Pot pot, Plant plant)
        {
            plant.owner = pot;
            pot.plant = plant;
            var t = plant.body.transform;
            t.SetParent(pot.shell.transform, false);
            t.SetLocalPositionAndRotation(Vector3.up * pot.depth, Quaternion.identity);
            t.localScale = Vector3.one;
            // Keep the spill at the impact site even if the player immediately picks up the roots.
            pot.shell.SetPlant(plant.body, pot.shell.transform);
        }

        void OnBroken(BreakablePlanter shell)
        {
            if (shell == Hero) IncidentOccurred = true;
            var pot = pots.Find(p => p.shell == shell);
            // Direct fractures can happen before a pot starts falling. Carry all
            // fragments over the free edge, retaining their different spins.
            if (pot.slot == slots[0] && shell.transform.position.y >= table.position.y - .05f)
            {
                foreach (var piece in shell.ceramicShards)
                {
                    Vector3 scatter = piece.linearVelocity;
                    piece.linearVelocity = TableLaunch + new Vector3(Mathf.Clamp(scatter.x, -.52f, .52f),
                        0, Mathf.Clamp(scatter.z, -.45f, .45f));
                }
                if (shell.plantBody) shell.plantBody.linearVelocity += TableLaunch;
            }
            foreach (var piece in shell.ceramicShards)
                StartCoroutine(SlideToFloor(piece, pot.slot == slots[0]));
            if (pot.plant != null)
            {
                shell.looseSoil.SetParent(shell.debrisRoot, true);
                shell.SetPlant(null, null);
                pot.plant.owner = null;
                pot.plant = null;
            }
            if (pot.slot != null) pot.slot.pot = null;
            pot.slot = null;
            RefreshTargets();
        }

        // When several pots break in the same spot, a piece can catch on a lip,
        // loose roots or an older pile. Keep its slide going only until it lands.
        System.Collections.IEnumerator SlideToFloor(Rigidbody piece, bool fromTable)
        {
            var hull = piece.GetComponent<Collider>();
            var step = new WaitForFixedUpdate();
            float floor = balcony[0].position.y;
            var direction = fromTable ? new Vector3(.68f, 0, -.73f) : Vector3.right;
            var outward = Vector3.ProjectOnPlane(piece.linearVelocity, Vector3.up).normalized;
            direction = (direction + outward * .65f).normalized;
            float until = Time.time + 2.5f;
            while (Time.time < until)
            {
                yield return step;
                if (!piece || !piece.gameObject.activeInHierarchy || piece.isKinematic || !hull.enabled) yield break;
                var velocity = piece.linearVelocity;
                if (Mathf.Abs(velocity.y) > .45f) continue;
                // Sample the bottom of the convex hull, not the rotated mesh bounds.
                if (hull.ClosestPoint(piece.position + Vector3.down * 5).y < floor + .012f) continue;
                float speed = Vector3.Dot(velocity, direction);
                if (speed < 1.3f)
                    piece.linearVelocity += direction * Mathf.Min(1.3f - speed, 30f * Time.fixedDeltaTime);
            }
        }

        internal void KnockOffTable()
        {
            var shell = At(0);
            if (!shell || shell.IsReleased) return;
            shell.releaseVelocity = TableLaunch;
            shell.Release();
            RefreshTargets();
        }

        // External incidents can fracture a pot independently of gentle player placement.
        public bool TryFracture(int index)
        {
            if (index < 0 || index >= slots.Length) return false;
            var shell = At(index);
            if (!shell || shell.IsReleased) return false;
            shell.Fracture(shell.transform.position, Vector3.down);
            return true;
        }

        // A successful glue operation can return just the shell and its soil. The
        // previous plant belongs to the player or another pot after the accident.
        public bool TryRepairAt(BreakablePlanter shell, int index)
        {
            if (!shell || !shell.IsBroken || index < 0 || index >= slots.Length) return false;
            var slot = slots[index];
            var pot = pots.Find(p => p.shell == shell);
            if (pot == null || slot.pot != null || shell.spill.IsPouring) return false;
            var pose = new Pose(slot.anchor.position, slot.anchor.rotation);
            pot.root.SetPositionAndRotation(pose.position, pose.rotation);
            if (!shell.CompleteRepair(pose)) return false;
            pot.slot = slot;
            slot.pot = pot;
            RefreshTargets();
            return true;
        }

        void RefreshTargets()
        {
            foreach (var slot in slots)
            {
                slot.target.enabled = slot.marker.enabled = heldPot != null && slot.pot == null &&
                    (slot != slots[0] || !repair || repair.surface.OccupiedCount == 0);
                var plant = slot.pot?.plant;
                bool planted = plant != null && !slot.pot.shell.IsReleased;
                RefreshPlantAim(slot.leaves, slot.stalk, planted ? plant : null);
            }
            foreach (var pot in pots)
                RefreshPlantAim(pot.leaves, pot.stalk,
                    pot.slot == null && pot != heldPot && !pot.shell.IsReleased ? pot.plant : null);
            Physics.SyncTransforms();
        }

        static void RefreshPlantAim(MeshCollider leaves, CapsuleCollider stalk, Plant plant)
        {
            stalk.enabled = leaves.enabled = plant != null;
            if (plant == null) return;
            leaves.sharedMesh = plant.foliage.sharedMesh;
            leaves.transform.SetPositionAndRotation(plant.foliage.transform.position, plant.foliage.transform.rotation);
        }

        internal void ClearFocus()
        {
            focusedSlot = null;
            focusedPot = null;
            focusedPlant = null;
        }

        internal string Focus(Collider hit)
        {
            ClearFocus();
            foreach (var slot in slots)
            {
                if (heldPot != null)
                {
                    if (slot.target != hit || slot.pot != null) continue;
                    focusedSlot = slot;
                    return "[E] 화분 놓기";
                }
                var pot = slot.pot;
                if (pot == null || pot.shell.IsReleased) continue;
                if (hit == slot.leaves || hit == slot.stalk)
                {
                    if (heldPlant != null) return null;
                    focusedPlant = pot.plant;
                    return "[E] 식물 뽑기";
                }
                if (hit != pot.shell.intactCollider) continue;
                if (heldPlant != null && pot.plant != null) return null;
                focusedPot = pot;
                return heldPlant == null ? "[E] 화분 들기" : "[E] 심기";
            }
            if (heldPot == null)
                foreach (var pot in pots)
                {
                    if (pot.slot != null || pot.shell.IsReleased) continue;
                    if (hit == pot.leaves || hit == pot.stalk)
                    {
                        if (heldPlant != null) return null;
                        focusedPlant = pot.plant;
                        return "[E] 식물 뽑기";
                    }
                    if (hit != pot.shell.intactCollider || (heldPlant != null && pot.plant != null)) continue;
                    focusedPot = pot;
                    return heldPlant == null ? "[E] 화분 들기" : "[E] 심기";
                }
            if (!Held && hit.attachedRigidbody)
                foreach (var plant in plants)
                    if (plant.owner == null && plant.body == hit.attachedRigidbody)
                    {
                        focusedPlant = plant;
                        return "[E] 식물 줍기";
                    }
            return null;
        }

        internal bool Use(Camera view)
        {
            if (heldPot != null)
            {
                if (focusedSlot == null || focusedSlot.pot != null) return false;
                shadows.Release();
                var t = heldPot.root;
                t.SetParent(round, false);
                t.localScale = Vector3.one;
                t.SetPositionAndRotation(focusedSlot.anchor.position, focusedSlot.anchor.rotation);
                heldPot.shell.intactCollider.enabled = true;
                heldPot.slot = focusedSlot;
                focusedSlot.pot = heldPot;
                heldPot = null;
            }
            else if (heldPlant != null)
            {
                if (focusedPot == null || focusedPot.plant != null || focusedPot.shell.IsReleased) return false;
                shadows.Release();
                Insert(focusedPot, heldPlant);
                heldPlant = null;
            }
            else if (focusedPlant != null)
            {
                heldPlant = focusedPlant;
                var pot = heldPlant.owner;
                if (pot != null)
                {
                    pot.shell.SetPlant(null, null);
                    pot.plant = null;
                    heldPlant.owner = null;
                }
                var body = heldPlant.body;
                body.isKinematic = true;
                body.useGravity = false;
                foreach (var c in body.GetComponents<Collider>()) c.enabled = false;
                Carry(view, .9f);
            }
            else if (focusedPot != null && !focusedPot.shell.IsReleased)
            {
                heldPot = focusedPot;
                if (heldPot.slot != null) heldPot.slot.pot = null;
                heldPot.slot = null;
                heldPot.shell.intactCollider.enabled = false;
                Carry(view, heldPot.plant != null ? 1.05f : .55f);
            }
            else return false;
            SoundManager.Play(Held ? Cue.Pickup : Cue.Drop);
            RefreshTargets();
            return true;
        }

        void Carry(Camera view, float size)
        {
            heldBounds = MeshBounds(Held);
            // A kinematic child with interpolation can overwrite its camera-relative
            // transform between physics ticks. This includes all nine visible shards.
            foreach (var body in Held.GetComponentsInChildren<Rigidbody>(true))
                body.interpolation = RigidbodyInterpolation.None;
            float x = .265f * Mathf.Min(1f, view.aspect / 1.65f);
            FirstPersonInteraction.AttachToHand(Held, view.transform, new Vector3(x,-.255f,.54f),
                Quaternion.Euler(-10,155,4), .30f, size);
            shadows.Apply(Held);
        }

        static Bounds MeshBounds(Transform root)
        {
            var bounds = new Bounds();
            bool first = true;
            foreach (var mesh in root.GetComponentsInChildren<MeshFilter>())
            {
                if (!mesh.sharedMesh) continue;
                var local = mesh.sharedMesh.bounds;
                var matrix = root.worldToLocalMatrix * mesh.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = matrix.MultiplyPoint3x4(new Vector3(
                        (i & 1) == 0 ? local.min.x : local.max.x,
                        (i & 2) == 0 ? local.min.y : local.max.y,
                        (i & 4) == 0 ? local.min.z : local.max.z));
                    if (first) { bounds = new Bounds(corner, Vector3.zero); first = false; }
                    else bounds.Encapsulate(corner);
                }
            }
            return bounds;
        }

        internal Bounds HeldBounds => heldBounds;

        internal bool DropAt(Vector3 position)
        {
            if (!Held) return false;
            shadows.Release();
            var item = Held;
            item.SetParent(round, false);
            item.localScale = Vector3.one;
            item.SetPositionAndRotation(position, Quaternion.identity);
            if (heldPot != null)
            {
                heldPot.shell.intactCollider.enabled = true;
                heldPot = null;
            }
            else
            {
                heldPlant.body.detectCollisions = true;
                foreach (var collider in heldPlant.body.GetComponents<Collider>()) collider.enabled = true;
                heldPlant = null;
            }
            ClearFocus();
            RefreshTargets();
            SoundManager.Play(Cue.Drop);
            return true;
        }

        void OnDestroy() => shadows.Release();
    }
}
