using MomsComing.PlanterPrototype;
using StarterAssets;
using UnityEngine;

namespace Home
{
    /// <summary>Connects the current round's physical pieces to the shared repair minigame.</summary>
    public sealed class HouseRepair : MonoBehaviour
    {
        public HouseInteractionController house;
        public HouseStorage storage;
        public PlanterPlacementSurface surface;
        public Collider tabletop;
        public Collider sofa;
        public PlanterPlacementSurface underSofa;
        public Collider sofaAccess;
        public Behaviour cameraBrain;
        public FirstPersonController movement;
        public StarterAssetsInputs inputs;
        public PlanterShardInteractable Held { get; private set; }
        public PlanterRepairController Controller => surface.repairController;
        public bool CanStart { get; private set; }
        // 탁자 위 조각을 조준하면 E는 줍기이므로 조립 키를 따로 보여 준다.
        internal string Hint => CanStart && focused ? "[Enter] 맞춰 보기" : null;
        internal Thought? FocusThought
        {
            get
            {
                if (destination && destination == underSofa) return Thought.UnderSofa;
                if (!CanStart) return null;
                if (surface.OccupiedCount < surface.Capacity) return Thought.MissingShards;
                return !Controller.HasGlue ? Thought.AssembleLoose : null;
            }
        }
        // 조각을 둘 곳을 이미 찾았으면 같은 고민을 되풀이하지 않는다.
        internal Thought? HeldThought => surface.OccupiedCount == 0 && (!underSofa || underSofa.OccupiedCount == 0)
            ? Thought.HoldShard : null;

        PlanterShardInteractable focused;
        BreakablePlanter batch;
        bool takeGlue;
        PlanterPlacementSurface destination;
        HouseShardDrawer drawerDestination;
        bool wasMoving, wasTracking, wasLocked, wasLooking, wasVisible;
        CursorLockMode previousLock;

        internal void ResetRound()
        {
            Controller.AbortRepair();
            Controller.BindHouse(null, SetMode, Restore);
            // Detached pieces must leave the camera and persistent slots with the old round.
            if (Held) Held.ResetInteractionState();
            foreach (var shard in surface.GetStoredShards()) shard.ResetInteractionState();
            surface.ClearOccupancy();
            if (underSofa)
            {
                foreach (var shard in underSofa.GetStoredShards()) shard.ResetInteractionState();
                underSofa.ClearOccupancy();
                if (underSofa.Capacity == 0)
                {
                    underSofa.slots = new Transform[surface.Capacity];
                    for (int i = 0; i < surface.Capacity; i++)
                    {
                        var slot = new GameObject($"Hidden shard {i + 1}").transform;
                        slot.SetParent(underSofa.transform, false);
                        underSofa.slots[i] = slot;
                    }
                }
            }
            Held = null;
            batch = null;
            ClearFocus();
            storage.ResetRound();
        }

        internal void ClearFocus()
        {
            CanStart = takeGlue = false;
            destination = null;
            drawerDestination = null;
            focused = null;
        }

        internal string Focus(RaycastHit ray)
        {
            var hit = ray.collider;
            if (Controller.IsActive) return null;
            if (hit == storage.glue.pickupCollider)
            {
                takeGlue = !Held && storage.CanCollect;
                return takeGlue ? storage.glue.prompt : null;
            }

            var shard = hit.GetComponentInParent<PlanterShardInteractable>();
            var drawer = hit.GetComponentInParent<HouseShardDrawer>();
            if (!drawer && shard && shard.PlacedSurface)
                drawer = shard.PlacedSurface.GetComponent<HouseShardDrawer>();
            if (!drawer && Held)
            {
                var panel = hit.GetComponentInParent<HouseOpening>();
                if (panel) drawer = System.Array.Find(storage.drawers, d => d && d.opening == panel);
            }
            if (drawer)
            {
                if (!drawer.IsAccessible) return null;
                if (Held)
                {
                    if (!drawer.CanStore(Held)) return "서랍이 가득 찼습니다 (2 / 2)";
                    drawerDestination = drawer;
                    return $"[E] 서랍에 화분 조각 숨기기 ({drawer.surface.OccupiedCount} / {drawer.limit})";
                }
                // The drawer's access volume must not obstruct its randomized glue pickup.
                if (storage.HidingPlace == drawer.opening && storage.CanCollect)
                {
                    takeGlue = true;
                    return storage.glue.prompt;
                }
                focused = drawer.TryRetrieve(ray.point);
                if (focused && surface.OccupiedCount > 0 && focused.planter != batch)
                {
                    focused = null;
                    return "탁자에 다른 화분의 조각이 있습니다";
                }
                return focused ? "[E] 서랍의 화분 조각 꺼내기" : null;
            }
            bool onTable = hit == tabletop || (shard && shard.PlacedSurface == surface);
            if (Held)
            {
                if (underSofa && (hit == sofaAccess || hit.gameObject == sofa.gameObject ||
                    (shard && shard.PlacedSurface == underSofa)) && underSofa.CanPlace(Held))
                {
                    destination = underSofa;
                    return "[E] 소파 밑에 화분 조각 숨기기";
                }
                if (onTable && !house.planters.At(0) && surface.CanPlace(Held) &&
                    (surface.OccupiedCount == 0 || Held.planter == batch))
                {
                    destination = surface;
                    return "[E] 화분 조각 놓기";
                }
                return null;
            }

            if (underSofa && hit == sofaAccess)
            {
                focused = underSofa.TryGetRetrievable(ray.point);
                return focused ? "[E] 소파 밑 화분 조각 꺼내기" : null;
            }

            CanStart = onTable && surface.CanRepair && batch && !house.planters.At(0);
            if (shard && shard.CanPickUp && shard.planter.transform.IsChildOf(house.planters.transform))
            {
                if (!underSofa && house.planters.At(0)) return "먼저 거실 탁자의 화분을 옮기세요";
                if (surface.OccupiedCount > 0 && shard.planter != batch) return "탁자에 다른 화분의 조각이 있습니다";
                focused = shard;
                return "[E] 화분 조각 줍기";
            }
            return CanStart ? "[E] 화분 조립" : null;
        }

        internal bool Use()
        {
            if (takeGlue) return storage.CanCollect && storage.glue.TryCollect();
            if (drawerDestination && Held)
            {
                if (!drawerDestination.TryStore(Held)) return false;
                Held = null;
                return true;
            }
            if (destination && Held && destination.CanPlace(Held))
            {
                float fit = RestShard(Held, destination);
                if (!destination.Store(Held)) return false;
                // Carry and reset restore the original scale before any other use.
                if (fit < 1f) Held.transform.localScale *= fit;
                if (destination == surface) batch = Held.planter;
                Held = null;
                return true;
            }
            if (!Held && focused && focused.CanPickUp)
            {
                Held = focused;
                Held.Carry(house.viewCamera.transform, new Vector3(.20f, -.145f, .49f),
                    house.holdEulerAngles, .21f);
                return true;
            }
            return TryStart();
        }

        internal bool DropAt(Vector3 position)
        {
            if (Controller.IsActive || !Held || !Held.PlaceOnFloor(position)) return false;
            Held = null;
            ClearFocus();
            return true;
        }

        float RestShard(PlanterShardInteractable shard, PlanterPlacementSurface target)
        {
            var slot = target.GetSlot(shard);
            var pose = shard.planter.GetOriginalShardPose(shard.shardIndex);
            var outward = Vector3.ProjectOnPlane(pose.position, Vector3.up);
            // The base occupies the centre. Lay the four rim and four wall pieces
            // around it with their long edges pointing across the table radius.
            var radial = Quaternion.Euler(0, shard.shardIndex * 45, 0);
            bool isBase = shard.shardIndex == surface.Capacity - 1;
            var rotation = isBase ? Quaternion.identity :
                radial * Quaternion.Euler(90, 90, 0) * Quaternion.Inverse(Quaternion.LookRotation(outward));
            rotation *= pose.rotation;
            var mesh = shard.GetComponent<MeshFilter>().sharedMesh;
            var vertices = mesh.vertices;
            for (int i=0; i<vertices.Length; i++) vertices[i] = Vector3.Scale(vertices[i], shard.OriginalWorldScale);
            if (target == underSofa && !isBase)
            {
                // The varying rim and uneven fracture edges shift the flattest face
                // away from the centre of each piece. Fit that face against the floor.
                rotation = FlatRotation(vertices, Quaternion.Inverse(radial) * rotation);
            }
            var bounds = new Bounds(rotation * vertices[0], Vector3.zero);
            foreach (var vertex in vertices) bounds.Encapsulate(rotation * vertex);
            Vector3 center;
            float fit = 1f;
            if (target == underSofa)
            {
                // Lay the eight side pieces in two rows and the wide base in the middle.
                int column = shard.shardIndex / 2;
                float along = column < 2 ? column - 2 : column - 1;
                center = underSofa.transform.position;
                if (!isBase) center += new Vector3((shard.shardIndex % 2 == 0 ? -.18f : .18f), 0, along * .405f);
                float clearance = sofa.bounds.min.y - center.y - .004f;
                fit = Mathf.Min(1f, clearance / bounds.size.y, .35f / bounds.size.x, .40f / bounds.size.z);
                center -= Vector3.ProjectOnPlane(bounds.center, Vector3.up) * fit;
            }
            else
            {
                center = tabletop.bounds.center;
                if (!isBase) center += radial * Vector3.forward * .35f;
                center.y = tabletop.bounds.max.y;
            }
            center.y += .002f - bounds.min.y * fit;
            slot.SetPositionAndRotation(center, rotation);
            return fit;
        }

        internal static Quaternion FlatRotation(Vector3[] vertices, Quaternion seed)
        {
            Quaternion best = seed;
            float height = float.PositiveInfinity;
            for (int pitch = -24; pitch <= 24; pitch += 4)
            for (int roll = -24; roll <= 24; roll += 4)
            {
                var rotation = Quaternion.Euler(pitch, 0, roll) * seed;
                var up = Quaternion.Inverse(rotation) * Vector3.up;
                float min = float.PositiveInfinity, max = float.NegativeInfinity;
                foreach (var v in vertices)
                {
                    float y = Vector3.Dot(v, up);
                    min = Mathf.Min(min, y);
                    max = Mathf.Max(max, y);
                    if (max - min >= height) break;
                }
                if (max - min >= height) continue;
                height = max - min;
                best = rotation;
            }
            return best;
        }

        // Use the real round so cancelling and completing the test return to playable House items.
        internal bool PrepareGlueTest()
        {
            if (!house || !house.planters || !surface || !storage || !storage.glue ||
                (house.IntroActive && !Controller.IsActive)) return false;
            var pots = house.planters;
            if (!pots.Hero || pots.Hero.IsBroken || !pots.Hero.IsReleased || Held || pots.Held)
                pots.RestartRound();

            var hero = pots.Hero;
            hero.Fracture(hero.transform.position, hero.releaseVelocity);
            hero.spill.Clear();
            foreach (var body in hero.ceramicShards)
            {
                var piece = body.GetComponent<PlanterShardInteractable>();
                if (!surface.CanPlace(piece)) return false;
                RestShard(piece, surface);
                if (!surface.Store(piece)) return false;
            }
            batch = hero;
            if (!Controller.HasGlue && !storage.glue.TryCollect()) return false;
            CanStart = true;
            return TryStart();
        }

        public bool TryStart()
        {
            if (!CanStart || Held || !batch || Controller.IsActive || house.planters.At(0) ||
                batch.spill.IsPouring || !surface.CanRepair) return false;
            Controller.BindHouse(batch, SetMode, Restore);
            return Controller.TryBeginRepair(surface);
        }

        bool Restore(BreakablePlanter shell) => house.planters.TryRepairAt(shell, 0);

        void SetMode(bool active)
        {
            if (active)
            {
                wasMoving = movement && movement.enabled;
                wasTracking = cameraBrain && cameraBrain.enabled;
                wasLocked = inputs && inputs.cursorLocked;
                wasLooking = inputs && inputs.cursorInputForLook;
                wasVisible = Cursor.visible;
                previousLock = Cursor.lockState;
            }
            // During scene teardown the camera or player may be destroyed before the repair controller.
            if (house) house.IntroActive = active;
            if (movement) movement.enabled = !active && wasMoving;
            if (cameraBrain) cameraBrain.enabled = !active && wasTracking;
            if (inputs)
            {
                inputs.cursorLocked = !active && wasLocked;
                inputs.cursorInputForLook = !active && wasLooking;
                inputs.look = Vector2.zero;
                inputs.jump = false;
            }
            Cursor.lockState = active ? CursorLockMode.None : previousLock;
            Cursor.visible = active || wasVisible;
            ClearFocus();
        }
    }
}
