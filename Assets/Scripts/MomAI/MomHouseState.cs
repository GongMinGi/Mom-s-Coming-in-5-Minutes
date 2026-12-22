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
    public enum MonsteraPlace { InLivingRoomPot, Floor, Veranda, Hidden, InHand }
    /// <summary>
    /// 필레아가 있는 곳. 손에 들거나 바닥에 내려놓은 식물도 원래 베란다 자리에서 빠진 것으로 본다.
    /// InHand: 아이가 뽑아 들고 있다(거실에서 보인다). SoilPot: 베란다 흙 화분에 옮겨 심었다.
    /// LivingRoomPot: 거실 탁자 화분에 심었다(거실에서 PlantOff로 보인다). Floor: 바닥에 내려놓았다.
    /// </summary>
    public enum PileaPlace { InClayPot, InHand, SoilPot, LivingRoomPot, Floor, VerandaFloor, Hidden }
    /// <summary>깨진 조각이 있는 곳. 쓰레기통에 버리는 기능은 없으므로 엄마도 생각하지 않는다.</summary>
    public enum ShardsPlace { None, Floor, Sofa, Workbench, Drawer }

    /// <summary>
    /// 엄마가 귀가한 순간 집의 실제 상태. Unity만 읽고 AI에는 보내지 않는다.
    /// 통합 씬은 HouseMomStateCapture에서 채운다.
    /// </summary>
    [Serializable]
    public sealed class MomHouseState
    {
        public PotCondition pot = PotCondition.Broken;
        public GlueLevel glue = GlueLevel.None;
        public PaintLevel paint = PaintLevel.NotNeeded;
        public bool plantIsMonstera = true;
        public bool emptyPot, monsteraOnShelf;
        public bool paintedByPlayer;
        public MonsteraPlace monstera = MonsteraPlace.Floor;
        public bool soilOnFloor = true;
        public bool soilOnVeranda;
        public int soilInPan, soilInBin;
        public bool panVisible;
        public int floorShards, sofaShards, tableShards, heldShards, verandaShards, otherShards, openDrawerShards;
        // Legacy inspector scenarios store one location. House uses counts and sets shards to None.
        public bool OnFloor => floorShards > 0 || shards == ShardsPlace.Floor;
        public bool UnderSofa => sofaShards > 0 || shards == ShardsPlace.Sofa;
        public bool OnTable => tableShards > 0 || workbenchHasPieces || shards == ShardsPlace.Workbench;
        public ShardsPlace shards = ShardsPlace.Floor;

        public bool furAtPot;
        public VacuumPlace vacuum = VacuumPlace.Docked;
        // 플레이어가 청소기를 실제로 켰는지. 안 켜고 옮겨만 두면 엄마가 청소기를 확인할 때 들킨다.
        public bool vacuumWasRun;
        public bool windowOpen;
        // 지금은 닫혀 있어도 5분 동안 한 번이라도 열었으면 거실이 서늘하다.
        public bool windowWasOpened;
        public ToyPlace toy = ToyPlace.Basket;

        public bool clayPotOnShelf = true;
        public PileaPlace pilea = PileaPlace.InClayPot;
        public bool laundryHanging = true;
        // 거실 빨래 바구니에 빨래가 들어 있는지. "빨래 걷어 놨어"라고 하면 엄마가 여기를 본다.
        public bool laundryInBasket;
        public int laundryExpected, laundryStored;
        public bool LaundryComplete => laundryInBasket && !laundryHanging && laundryStored == laundryExpected;
        // 거실에 아직 치우지 않은 쓰레기 개수. 흙이나 쓰레기가 있으면 엄마가 청소기를 돌린다.
        public int looseTrash;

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
                    if (h.pilea == PileaPlace.VerandaFloor) seen.Add(Obs.PileaFound);
                    if (h.soilOnVeranda) seen.Add(Obs.SoilVeranda);
                    if (h.verandaShards > 0) seen.Add(Obs.VerandaShards);
                    if (!h.clayPotOnShelf) seen.Add(Obs.VerandaEmpty);
                    // 흙만 있던 화분에 필레아가 옮겨 심겨 있으면 엄마는 반드시 알아챈다.
                    if (h.pilea == PileaPlace.SoilPot) seen.Add(Obs.SoilPotPlanted);
                    break;

                case Place.Vacuum:
                    // 청소기 앱 기록이나 먼지통으로 오늘 돌았는지 확인한다.
                    seen.Add(h.vacuumWasRun ? Obs.VacuumRan : Obs.VacuumNeverRan);
                    break;

                case Place.Sofa:
                    seen.Add(h.UnderSofa ? Obs.ShardsFound : Obs.SofaClear);
                    break;

                case Place.TrashCan:
                    seen.Add(Obs.TrashClear); // Ceramic pieces cannot go into the bin.
                    seen.Add(h.soilInBin > 0 ? Obs.SoilInBin : Obs.NoSoilInBin);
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
            return all;
        }

        private static void SeeLivingRoom(MomHouseState h, List<Obs> seen)
        {
            bool missing = h.pot == PotCondition.Broken || h.pot == PotCondition.Missing;
            if (h.openDrawerShards > 0) seen.Add(Obs.OpenDrawerShards);
            if (h.OnTable) seen.Add(Obs.ShardsWorkbench);
            if (h.heldShards > 0) seen.Add(Obs.ShardsHeld);
            if (h.OnFloor || h.OnTable || h.heldShards > 0 || (missing && h.openDrawerShards > 0)) seen.Add(Obs.PotBroken);
            else if (missing) seen.Add(Obs.PotMissing);

            if (!missing)
            {
                if (h.pot == PotCondition.Repaired && h.glue != GlueLevel.None) seen.Add(Obs.Glue);
                if (h.pot == PotCondition.Replaced &&
                    (h.paint == PaintLevel.Messy || h.paint == PaintLevel.Unpainted)) seen.Add(Obs.ColorOff);
                if (h.emptyPot) seen.Add(Obs.EmptyPot);
                else if (!h.plantIsMonstera) seen.Add(Obs.PlantOff);
            }
            if (h.monstera == MonsteraPlace.Floor) seen.Add(Obs.MonsteraFloor);
            if (h.monstera == MonsteraPlace.InHand) seen.Add(Obs.MonsteraHeld);
            if (h.panVisible && h.soilInPan > 0) seen.Add(Obs.SoilInPan);
            if (h.soilOnFloor) seen.Add(Obs.Soil);
            if (h.pilea == PileaPlace.InHand || h.pilea == PileaPlace.Floor) seen.Add(Obs.PileaFound);
            if (h.furAtPot) seen.Add(Obs.FurAtPot);

            if (h.vacuum == VacuumPlace.NearPot) seen.Add(Obs.VacuumNearPot);
            else if (h.vacuum == VacuumPlace.Docked) seen.Add(Obs.VacuumDocked);
            seen.Add(h.windowOpen ? Obs.WindowOpen : Obs.WindowClosed);
            if (!h.windowOpen && h.windowWasOpened) seen.Add(Obs.RoomChilly);
            if (h.toy == ToyPlace.NearPot) seen.Add(Obs.ToyNearPot);
            else if (h.toy == ToyPlace.Basket) seen.Add(Obs.ToyInBasket);

        }

    }
}
