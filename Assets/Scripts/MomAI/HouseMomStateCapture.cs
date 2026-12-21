using Home;
using MomsComing.PlanterPrototype;
using UnityEngine;

namespace MomsComing.MomAI
{
    /// <summary>Freeze actual round evidence when the countdown ends, before any arrival animation.</summary>
    public static class HouseMomStateCapture
    {
        public static MomHouseState Capture(HousePlanters planters, HouseRepair repair, HouseOpenings openings,
            RobotVacuumDrive vacuum, Vector3 vacuumHome, bool windowWasOpened, bool vacuumWasRun)
        {
            var hero = planters.Hero;
            var table = planters.At(0);
            bool originalOnTable = table && table == hero && !table.IsBroken && !table.IsReleased;
            bool replacement = table && table != hero && !table.IsBroken && !table.IsReleased;
            var result = new MomHouseState
            {
                pot = originalOnTable ? (planters.IncidentOccurred ? PotCondition.Repaired : PotCondition.Intact) :
                    replacement ? PotCondition.Replaced : hero && hero.IsBroken ? PotCondition.Broken : PotCondition.Missing,
                plantIsMonstera = table && planters.PlantAt(0) == Foliage.Broadleaf,
                soilOnFloor = false,
                shards = ShardsPlace.None,
                laundryHanging = false,
                toy = ToyPlace.Elsewhere,
                roundPotOnShelf = false,
                vacuumWasRun = vacuumWasRun,
                windowWasOpened = windowWasOpened,
                windowOpen = openings.LivingWindow && openings.LivingWindow.IsOpen,
                playerRoomDoorOpen = openings.KidsDoor && openings.KidsDoor.IsOpen,
                furAtPot = repair.house.catInteraction && repair.house.catInteraction.HasEvidence,
                monstera = table && planters.PlantAt(0) == Foliage.Broadleaf ? MonsteraPlace.InLivingRoomPot : MonsteraPlace.Floor
            };
            foreach (var pot in planters.GetComponentsInChildren<BreakablePlanter>())
                if (pot.spill && (pot.spill.MoundCount > 0 || pot.spill.IsPouring)) result.soilOnFloor = true;
            if (hero && hero.IsBroken)
            {
                result.shards = repair.underSofa && repair.underSofa.OccupiedCount > 0 ? ShardsPlace.Sofa :
                    repair.surface.OccupiedCount > 0 ? ShardsPlace.Workbench : ShardsPlace.Floor;
            }
            result.workbenchHasPieces = repair.surface.OccupiedCount > 0;
            foreach (var hanger in repair.house.hangers)
                if (hanger.garment != null) result.laundryHanging = true;
            if (originalOnTable && planters.IncidentOccurred)
            {
                var glue = repair.Controller.GetComponent<PlanterGlueMinigame>();
                result.glue = glue && glue.Outcome == PlanterGlueOutcome.Clean ? GlueLevel.Little : GlueLevel.Lots;
            }
            if (replacement) result.paint = planters.CeramicAt(0) == PlanterRules.Hero.Pot ? PaintLevel.Perfect : PaintLevel.Unpainted;
            for (int i = 1; i <= 6; i++)
            {
                if (planters.At(i) && planters.PlantAt(i) == Foliage.Broadleaf) result.monstera = MonsteraPlace.Veranda;
                if (planters.At(i) && planters.At(i) == planters.OriginalBalconyRoundPot && !planters.At(i).IsReleased)
                    result.roundPotOnShelf = true;
            }
            if (vacuum)
                result.vacuum = Vector3.Distance(vacuum.transform.position, planters.table.position) < 1.6f ? VacuumPlace.NearPot :
                    (vacuum.transform.position - vacuumHome).sqrMagnitude < .04f ? VacuumPlace.Docked : VacuumPlace.Elsewhere;
            return result;
        }
    }
}
