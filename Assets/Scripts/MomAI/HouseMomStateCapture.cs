using Home;
using MomsComing.PlanterPrototype;
using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>Freeze actual round evidence when the countdown ends, before any arrival animation.</summary>
    public static class HouseMomStateCapture
    {
        /// <summary>깨진 화분 조각 중 소파 밑·작업대에 넣지 않은 것이 거실 안에 있는지</summary>
        static bool BrokenPiecesInLivingRoom(HousePlanters planters, HouseRepair repair)
        {
            Bounds? room = null;
            var area = GameObject.Find("Living Room Navigation");
            if (area && area.TryGetComponent<Collider>(out var bounds)) room = bounds.bounds;
            var stored = new System.Collections.Generic.HashSet<Transform>();
            if (repair.underSofa) foreach (var s in repair.underSofa.GetStoredShards()) stored.Add(s.transform);
            foreach (var drawer in repair.storage.drawers)
                if (drawer && !drawer.opening.IsOpen)
                    foreach (var s in drawer.surface.GetStoredShards()) stored.Add(s.transform);
            foreach (var pot in planters.GetComponentsInChildren<BreakablePlanter>(true))
            {
                if (!pot.IsBroken || pot.ceramicShards == null) continue;
                foreach (var shard in pot.ceramicShards)
                {
                    if (!shard || !shard.gameObject.activeInHierarchy || stored.Contains(shard.transform)) continue;
                    if (repair.surface && shard.transform.IsChildOf(repair.surface.transform)) continue;
                    if (room == null || room.Value.Contains(shard.position)) return true;
                }
            }
            return false;
        }

        public static MomHouseState Capture(HousePlanters planters, HouseRepair repair, HouseOpenings openings,
            RobotVacuumDrive vacuum, Vector3 vacuumHome, bool windowWasOpened, bool vacuumWasRun)
        {
            var hero = planters.Hero;
            var table = planters.At(0);
            bool originalOnTable = table && table == hero && !table.IsBroken && !table.IsReleased;
            bool replacement = table && table != hero && !table.IsBroken && !table.IsReleased;
            // 탁자에서 떨어지는 중이거나 바닥에 놓인 원래 화분(아이 손에 든 것은 빼고)은 곧 깨지므로 깨진 것으로 본다.
            // 5분이 끝나는 순간 고양이가 밀어 떨어뜨리면 기록 직후에 깨지기 때문이다.
            var held = planters.Held;
            bool heroFalling = hero && hero.IsReleased && !hero.IsBroken && !table
                && !(held && (hero.transform == held || hero.transform.IsChildOf(held) || held.IsChildOf(hero.transform)));
            var result = new MomHouseState
            {
                pot = originalOnTable ? (planters.IncidentOccurred ? PotCondition.Repaired : PotCondition.Intact) :
                    replacement ? PotCondition.Replaced : hero && (hero.IsBroken || heroFalling) ? PotCondition.Broken : PotCondition.Missing,
                plantIsMonstera = table && planters.PlantAt(0) == Foliage.Broadleaf,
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
                monstera = table && planters.PlantAt(0) == Foliage.Broadleaf ? MonsteraPlace.InLivingRoomPot : MonsteraPlace.Floor
            };
            foreach (var pot in planters.GetComponentsInChildren<BreakablePlanter>())
                if (pot.spill && (pot.spill.MoundCount > 0 || pot.spill.IsPouring)) result.soilOnFloor = true;
            if (hero && (hero.IsBroken || heroFalling))
            {
                bool drawerPieces = false, loosePieces = false;
                foreach (var body in hero.ceramicShards)
                {
                    var piece = body.GetComponent<PlanterShardInteractable>();
                    var drawer = piece && piece.PlacedSurface ? piece.PlacedSurface.GetComponent<HouseShardDrawer>() : null;
                    if (drawer && !drawer.opening.IsOpen) drawerPieces = true;
                    else if (!piece || !piece.PlacedSurface || drawer) loosePieces = true;
                }
                result.shards = repair.underSofa && repair.underSofa.OccupiedCount > 0 ? ShardsPlace.Sofa :
                    repair.surface.OccupiedCount > 0 ? ShardsPlace.Workbench :
                    loosePieces ? ShardsPlace.Floor : drawerPieces ? ShardsPlace.Drawer : ShardsPlace.None;
            }
            // 탁자 화분이 없는데 거실 바닥에 깨진 화분 조각이 보이면 엄마는 "없어졌다"가 아니라 "깨졌다"고 본다.
            // 원래 화분이 아닌 다른 화분이 깨져 있어도 엄마 눈에는 같은 깨진 화분이다.
            if (result.pot == PotCondition.Missing && result.shards != ShardsPlace.Sofa && result.shards != ShardsPlace.Workbench
                && BrokenPiecesInLivingRoom(planters, repair))
                result.shards = ShardsPlace.Floor;
            result.workbenchHasPieces = repair.surface.OccupiedCount > 0;
            foreach (var hanger in repair.house.hangers)
                if (hanger.garment != null) result.laundryHanging = true;
            var household = Object.FindAnyObjectByType<HouseholdItems>();
            if (household) result.looseTrash = household.LooseTrashCount;
            foreach (var receiver in Object.FindObjectsByType<ItemReceiver>(FindObjectsSortMode.None))
                if (receiver.Kind == ReceiverKind.LaundryBasket && receiver.Count > 0) result.laundryInBasket = true;
            if (originalOnTable && planters.IncidentOccurred)
            {
                var glue = repair.Controller.GetComponent<PlanterGlueMinigame>();
                result.glue = glue && glue.Outcome == PlanterGlueOutcome.Clean ? GlueLevel.None : GlueLevel.Lots; // 깨끗하게 붙이면 흔적이 없다
            }
            if (replacement) result.paint = planters.CeramicAt(0) == PlanterRules.Hero.Pot ? PaintLevel.Perfect : PaintLevel.Unpainted;
            // Mom remembers only that a pilea grew in a terracotta pot somewhere on the veranda. Slot order
            // and the number of soil-only pots are not remembered, so any terracotta pot with a pilea counts.
            bool pileaInVerandaPot = false;
            for (int i = 1; i <= 6; i++)
            {
                var pot = planters.At(i);
                if (!pot || pot.IsReleased || pot.IsBroken) continue;
                var plant = planters.PlantAt(i);
                if (plant == Foliage.Broadleaf) result.monstera = MonsteraPlace.Veranda;
                if (plant != Foliage.Pilea) continue;
                pileaInVerandaPot = true;
                if (planters.CeramicAt(i) == Ceramic.Clay) result.clayPotOnShelf = true;
            }
            result.pilea = result.clayPotOnShelf ? PileaPlace.InClayPot
                : pileaInVerandaPot ? PileaPlace.SoilPot
                : table && planters.PlantAt(0) == Foliage.Pilea ? PileaPlace.LivingRoomPot
                : planters.IsHolding(Foliage.Pilea) ? PileaPlace.InHand : PileaPlace.Floor;
            if (vacuum)
                result.vacuum = Vector3.Distance(vacuum.transform.position, planters.table.position) < 1.6f ? VacuumPlace.NearPot :
                    (vacuum.transform.position - vacuumHome).sqrMagnitude < .04f ? VacuumPlace.Docked : VacuumPlace.Elsewhere;
            return result;
        }
    }
}
