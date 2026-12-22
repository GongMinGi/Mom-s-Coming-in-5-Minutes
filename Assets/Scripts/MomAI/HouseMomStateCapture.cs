using Home;
using MomsComing.PlanterPrototype;
using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>Freeze actual round evidence when the countdown ends, before any arrival animation.</summary>
    public static class HouseMomStateCapture
    {
        // House has a room volume for the living room. The balcony is the strip
        // across its west edge, along the six shelf positions.
        readonly struct Rooms
        {
            readonly Bounds room;
            readonly float west;
            public Rooms(HousePlanters planters)
            {
                var volume = GameObject.Find("Living Room Navigation")?.GetComponent<Collider>();
                room = volume ? volume.bounds : new Bounds(planters.table.position, Vector3.one * 100f);
                west = planters.balcony[0].position.x - (room.min.x - planters.balcony[0].position.x);
            }

            public bool Living(Vector3 p) => room.Contains(p);
            public bool Balcony(Vector3 p) => p.x < room.min.x && p.x >= west
                && p.z >= room.min.z && p.z <= room.max.z;
        }

        static bool IsOpenLivingDrawer(PlanterPlacementSurface surface, Rooms rooms)
        {
            // 거실 내비게이션 범위에 현관 신발장도 걸쳐 있어 거실 가구만 확인한다.
            var drawer = surface.GetComponent<HouseShardDrawer>();
            var cabinet = surface.transform.parent;
            return drawer && drawer.opening && drawer.opening.IsOpen && cabinet
                && (cabinet.name == "TVStand" || cabinet.name == "Bookcase")
                && rooms.Living(surface.transform.position);
        }

        static void ReadDebris(HousePlanters planters, HouseRepair repair, Rooms rooms, MomHouseState state)
        {
            foreach (var pot in planters.GetComponentsInChildren<BreakablePlanter>())
            {
                if (pot.spill)
                    foreach (var point in pot.spill.SpillPositions())
                    {
                        if (rooms.Living(point)) state.soilOnFloor = true;
                        else if (rooms.Balcony(point)) state.soilOnVeranda = true;
                    }

                if (!pot.IsBroken || pot.ceramicShards == null) continue;
                foreach (var body in pot.ceramicShards)
                {
                    if (!body || !body.gameObject.activeInHierarchy) continue;
                    var shard = body.GetComponent<PlanterShardInteractable>();
                    if (shard && (shard == repair.Held || shard.IsHeld)) state.heldShards++;
                    else if (shard && repair.underSofa && shard.PlacedSurface == repair.underSofa) state.sofaShards++;
                    else if (shard && shard.PlacedSurface && shard.PlacedSurface == repair.surface) state.tableShards++;
                    else if (shard && shard.PlacedSurface)
                    {
                        // 수납된 파편은 열려 있어도 청소기 대상인 바닥 파편이 아니다.
                        if (IsOpenLivingDrawer(shard.PlacedSurface, rooms)) state.openDrawerShards++;
                        else state.otherShards++;
                    }
                    else if (rooms.Living(body.position)) state.floorShards++;
                    else if (rooms.Balcony(body.position)) state.verandaShards++;
                    else state.otherShards++;
                }
            }
        }

        static void ReadHousework(HouseInteractionController house, Rooms rooms, MomHouseState state)
        {
            var catalog = house.GetComponent<HouseholdItems>();
            state.looseTrash = catalog.LooseTrashCount;
            state.laundryExpected = house.initialLaundry.Count;
            foreach (var hanger in house.hangers)
                if (hanger.garment != null) state.laundryHanging = true;

            var stored = new System.Collections.Generic.HashSet<HouseholdItemId>();
            foreach (var receiver in Object.FindObjectsByType<ItemReceiver>())
            {
                if (receiver.Catalog != catalog) continue;
                for (int i = 0; i < receiver.Count; ++i)
                {
                    var id = receiver.GetItemId(i);
                    if (receiver.Kind == ReceiverKind.LaundryBasket && house.initialLaundry.Contains(id))
                        stored.Add(id);
                    if (catalog.Find(id)?.shape != HouseholdItems.Shape.Soil) continue;
                    if (receiver.Kind == ReceiverKind.TrashBin) state.soilInBin++;
                    if (receiver.Kind == ReceiverKind.Dustpan)
                    {
                        state.soilInPan++;
                        state.panVisible = house.HoldingDustpan || rooms.Living(receiver.transform.position);
                    }
                }
            }
            state.laundryStored = stored.Count;
            state.laundryInBasket = stored.Count > 0;
        }

        public static MomHouseState Capture(HousePlanters planters, HouseRepair repair, HouseOpenings openings,
            RobotVacuumDrive vacuum, Vector3 vacuumHome, bool windowWasOpened, bool vacuumWasRun)
        {
            var hero = planters.Hero;
            var table = planters.At(0);
            var rooms = new Rooms(planters);
            var match = planters.InspectTable();
            bool present = match != TableMatch.MissingPot;
            bool originalOnTable = present && table == hero;
            bool replacement = present && table != hero;
            bool broadleaf = match == TableMatch.Both || match == TableMatch.PlantOnly;
            var root = planters.PlantPosition(Foliage.Broadleaf);
            var result = new MomHouseState
            {
                pot = originalOnTable ? (planters.IncidentOccurred ? PotCondition.Repaired : PotCondition.Intact) :
                    replacement ? PotCondition.Replaced : PotCondition.Missing,
                plantIsMonstera = broadleaf,
                emptyPot = match == TableMatch.MissingPlant,
                soilOnFloor = false,
                shards = ShardsPlace.None,
                laundryHanging = false,
                toy = ToyPlace.Elsewhere,
                clayPotOnShelf = false,
                vacuumWasRun = vacuumWasRun,
                windowWasOpened = windowWasOpened,
                windowOpen = openings.LivingWindow && openings.LivingWindow.IsOpen,
                playerRoomDoorOpen = openings.KidsDoor && openings.KidsDoor.IsOpen,
                furAtPot = repair.house.catInteraction && repair.house.catInteraction.HasEvidence,
                monstera = broadleaf ? MonsteraPlace.InLivingRoomPot :
                    planters.IsHolding(Foliage.Broadleaf) ? MonsteraPlace.InHand :
                    root.HasValue && rooms.Living(root.Value) ? MonsteraPlace.Floor :
                    root.HasValue && rooms.Balcony(root.Value) ? MonsteraPlace.Veranda : MonsteraPlace.Hidden
            };
            ReadDebris(planters, repair, rooms, result);
            ReadHousework(repair.house, rooms, result);
            if (!present && (result.OnFloor || result.OnTable || result.heldShards > 0))
                result.pot = PotCondition.Broken;
            if (originalOnTable && planters.IncidentOccurred)
            {
                var glue = repair.Controller.GetComponent<PlanterGlueMinigame>();
                result.glue = glue && glue.Outcome == PlanterGlueOutcome.Clean ? GlueLevel.None : GlueLevel.Lots; // 깨끗하게 붙이면 흔적이 없다
            }
            if (replacement) result.paint = planters.CeramicAt(0) == PlanterRules.Hero.Pot ? PaintLevel.NotNeeded : PaintLevel.Unpainted;
            // Mom remembers only that a pilea grew in a terracotta pot somewhere on the veranda. Slot order
            // and the number of soil-only pots are not remembered, so any terracotta pot with a pilea counts.
            bool pileaInVerandaPot = false;
            for (int i = 1; i <= 6; i++)
            {
                var pot = planters.At(i);
                if (!pot || pot.IsReleased || pot.IsBroken) continue;
                var plant = planters.PlantAt(i);
                if (plant == Foliage.Broadleaf)
                {
                    result.monstera = MonsteraPlace.Veranda;
                    result.monsteraOnShelf = true;
                }
                if (plant != Foliage.Pilea) continue;
                pileaInVerandaPot = true;
                if (planters.CeramicAt(i) == Ceramic.Clay) result.clayPotOnShelf = true;
            }
            var pileaRoot = planters.PlantPosition(Foliage.Pilea);
            result.pilea = result.clayPotOnShelf ? PileaPlace.InClayPot
                : pileaInVerandaPot ? PileaPlace.SoilPot
                : table && planters.PlantAt(0) == Foliage.Pilea ? PileaPlace.LivingRoomPot
                : planters.IsHolding(Foliage.Pilea) ? PileaPlace.InHand
                : pileaRoot.HasValue && rooms.Balcony(pileaRoot.Value) ? PileaPlace.VerandaFloor
                : pileaRoot.HasValue && rooms.Living(pileaRoot.Value) ? PileaPlace.Floor : PileaPlace.Hidden;
            if (vacuum)
                result.vacuum = Vector3.Distance(vacuum.transform.position, planters.table.position) < 1.6f ? VacuumPlace.NearPot :
                    (vacuum.transform.position - vacuumHome).sqrMagnitude < .04f ? VacuumPlace.Docked : VacuumPlace.Elsewhere;
            return result;
        }
    }
}
