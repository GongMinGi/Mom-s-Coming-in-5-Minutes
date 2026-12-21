using System;
using System.Collections.Generic;

namespace MomsComing.MomAI
{
    public enum PotCondition
    {
        Intact,
        Broken,
        Missing,
        Repaired,
        Replaced
    }

    public enum GlueLevel { None, Little, Lots }

    public enum PaintLevel
    {
        NotNeeded,
        Unpainted,
        Messy,
        FrontOnly,
        Perfect
    }

    public enum VacuumPlace { Docked, NearPot, Elsewhere }
    public enum ToyPlace { Basket, NearPot, Elsewhere }
    public enum MonsteraPlace { InLivingRoomPot, Floor, Veranda, Hidden }
    public enum StuckyPlace { InRoundPot, LivingRoomFloor, Sofa, TrashCan, PlayerRoom, TallPot }
    public enum ShardsPlace { None, Floor, Sofa, TrashCan, Workbench }
    public enum MoneyPlace { Hidden, ExposedOnVeranda, LivingRoomTable }

    /// <summary>
    /// 엄마가 귀가한 순간 집의 실제 상태. Unity만 읽고 AI에는 보내지 않는다.
    /// 지금은 테스트용으로 인스펙터에서 직접 채운다.
    /// </summary>
    [Serializable]
    public sealed class MomHouseState
    {
        public PotCondition pot = PotCondition.Broken;
        public GlueLevel glue = GlueLevel.None;
        public PaintLevel paint = PaintLevel.NotNeeded;
        public bool plantIsMonstera = true;
        public MonsteraPlace monstera = MonsteraPlace.Floor;
        public bool soilOnFloor = true;
        public ShardsPlace shards = ShardsPlace.Floor;

        public bool furAtPot;
        public VacuumPlace vacuum = VacuumPlace.Docked;
        // 플레이어가 청소기를 실제로 켰는지. 안 켜고 옮겨만 두면 엄마가 청소기를 확인할 때 들킨다.
        public bool vacuumWasRun;
        public bool windowOpen;
        // 지금은 닫혀 있어도 5분 동안 한 번이라도 열었으면 거실이 서늘하다.
        public bool windowWasOpened;
        public ToyPlace toy = ToyPlace.Basket;

        public bool roundPotOnShelf = true;
        public bool squareSoilUsed;
        public StuckyPlace stucky = StuckyPlace.InRoundPot;
        public bool laundryHanging = true;
        public MoneyPlace money = MoneyPlace.Hidden;

        public bool playerRoomDoorOpen;
        public bool workbenchHasPieces;
    }

    /// <summary>실제 상태에서 엄마가 그 자리에서 볼 수 있는 것만 골라낸다.</summary>
    public static class MomPerception
    {
        public static List<Obs> See(MomHouseState h, Place place)
        {
            var seen = new List<Obs>();
            switch (place)
            {
                case Place.Entrance:
                    // 현관에서는 멀리서 보이는 흔적만 보인다.
                    if (h.pot == PotCondition.Repaired && h.glue == GlueLevel.Lots) seen.Add(Obs.Glue);
                    if (h.pot == PotCondition.Replaced && (h.paint == PaintLevel.Messy || h.paint == PaintLevel.Unpainted))
                        seen.Add(Obs.ColorOff);
                    break;

                case Place.LivingRoom:
                    SeeLivingRoom(h, seen);
                    // 거실로 가는 길에 아이 방 문이 열려 있으면 책상을 본다.
                    if (h.playerRoomDoorOpen && (h.workbenchHasPieces || h.shards == ShardsPlace.Workbench))
                        seen.Add(Obs.ShardsWorkbench);
                    break;

                case Place.PotBack:
                    if (h.pot == PotCondition.Replaced)
                    {
                        if (h.paint == PaintLevel.Messy || h.paint == PaintLevel.FrontOnly) seen.Add(Obs.PaintBack);
                        else if (h.paint == PaintLevel.Unpainted) seen.Add(Obs.ColorOff);
                        else seen.Add(Obs.ColorOkBack);
                    }
                    break;

                case Place.Veranda:
                    if (!h.roundPotOnShelf) seen.Add(Obs.VerandaEmpty);
                    if (h.squareSoilUsed) seen.Add(Obs.SquareSoilGone);
                    // 비어 있던 길쭉 화분에 식물이 있으면 엄마는 반드시 알아챈다.
                    if (h.stucky == StuckyPlace.TallPot) seen.Add(Obs.TallPotPlanted);
                    if (h.money == MoneyPlace.ExposedOnVeranda) seen.Add(Obs.Money);
                    break;

                case Place.Vacuum:
                    // 청소기 앱 기록이나 먼지통으로 오늘 돌았는지 확인한다.
                    seen.Add(h.vacuumWasRun ? Obs.VacuumRan : Obs.VacuumNeverRan);
                    break;

                case Place.Sofa:
                    SeeHidingSpot(h, ShardsPlace.Sofa, StuckyPlace.Sofa, Obs.SofaClear, seen);
                    break;

                case Place.TrashCan:
                    SeeHidingSpot(h, ShardsPlace.TrashCan, StuckyPlace.TrashCan, Obs.TrashClear, seen);
                    break;
            }
            return seen;
        }

        /// <summary>고백한 순간 엄마가 알게 되는 모든 잘못. 숨긴 곳과 엄마가 안 간 곳까지 포함한다.</summary>
        public static List<Obs> SeeEverything(MomHouseState h)
        {
            var all = new List<Obs> { Obs.PotBroken };
            foreach (Place place in Enum.GetValues(typeof(Place)))
                foreach (var obs in See(h, place))
                    if (!all.Contains(obs)) all.Add(obs);
            if (h.stucky != StuckyPlace.InRoundPot && h.stucky != StuckyPlace.TallPot && !all.Contains(Obs.StuckyFound))
                all.Add(Obs.StuckyFound);
            if ((h.shards == ShardsPlace.Workbench || h.workbenchHasPieces) && !all.Contains(Obs.ShardsWorkbench))
                all.Add(Obs.ShardsWorkbench);
            return all;
        }

        private static void SeeLivingRoom(MomHouseState h, List<Obs> seen)
        {
            switch (h.pot)
            {
                case PotCondition.Broken:
                    seen.Add(Obs.PotBroken);
                    break;
                case PotCondition.Missing:
                    // 화분은 치웠지만 파편이 바닥에 남아 있으면 깨진 것이 보인다.
                    seen.Add(h.shards == ShardsPlace.Floor ? Obs.PotBroken : Obs.PotMissing);
                    break;
                case PotCondition.Repaired:
                    // 화분 앞에서 가까이 보면 조금 남은 본드도 보인다.
                    if (h.glue != GlueLevel.None) seen.Add(Obs.Glue);
                    break;
                case PotCondition.Replaced:
                    if (h.paint == PaintLevel.Messy || h.paint == PaintLevel.Unpainted) seen.Add(Obs.ColorOff);
                    if (!h.plantIsMonstera) seen.Add(Obs.PlantOff);
                    break;
            }

            if ((h.pot == PotCondition.Broken || h.pot == PotCondition.Missing) && h.monstera == MonsteraPlace.Floor)
                seen.Add(Obs.MonsteraFloor);
            if (h.soilOnFloor) seen.Add(Obs.Soil);
            if (h.stucky == StuckyPlace.LivingRoomFloor) seen.Add(Obs.StuckyFound);
            if (h.furAtPot) seen.Add(Obs.FurAtPot);

            if (h.vacuum == VacuumPlace.NearPot) seen.Add(Obs.VacuumNearPot);
            else if (h.vacuum == VacuumPlace.Docked) seen.Add(Obs.VacuumDocked);
            seen.Add(h.windowOpen ? Obs.WindowOpen : Obs.WindowClosed);
            if (!h.windowOpen && h.windowWasOpened) seen.Add(Obs.RoomChilly);
            if (h.toy == ToyPlace.NearPot) seen.Add(Obs.ToyNearPot);
            else if (h.toy == ToyPlace.Basket) seen.Add(Obs.ToyInBasket);

            if (h.money == MoneyPlace.LivingRoomTable) seen.Add(Obs.Money);
        }

        private static void SeeHidingSpot(MomHouseState h, ShardsPlace shardsHere, StuckyPlace stuckyHere,
            Obs clear, List<Obs> seen)
        {
            if (h.shards == shardsHere) seen.Add(Obs.ShardsFound);
            if (h.stucky == stuckyHere) seen.Add(Obs.StuckyFound);
            if (seen.Count == 0) seen.Add(clear);
        }
    }
}
