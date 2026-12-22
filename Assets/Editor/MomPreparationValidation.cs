using System;
using System.Linq;
using MomsComing.MomAI;

/// <summary>Deterministic tests of the same rules used by typed and offline answers.</summary>
public static class MomPreparationValidation
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Mom preparation: " + message);
    }

    static MomHouseState Clean() => new MomHouseState
    {
        pot = PotCondition.Replaced, paint = PaintLevel.NotNeeded, shards = ShardsPlace.None,
        soilOnFloor = false, monstera = MonsteraPlace.InLivingRoomPot, toy = ToyPlace.Elsewhere,
        laundryExpected = 5, laundryStored = 5, laundryInBasket = true, laundryHanging = false
    };

    static MomConversation Begin(MomHouseState h, int initial = 60)
    {
        var c = new MomConversation(h) { WaitForVisits = true };
        c.Suspicion.SetInitialSuspicion(initial);
        c.Start();
        Check(c.PendingVisit == Place.Entrance && c.Total == Math.Min(initial, 100), "opening mood");
        c.Arrived();
        Check(c.PendingVisit == Place.LivingRoom && !c.Suspicion.Has(Obs.Soil), "no premature discovery");
        c.Arrived();
        return c;
    }

    static void Say(MomConversation c, params Claim[] claims) => c.Answer(new Answer("test", claims));

    static void Finish(MomConversation c)
    {
        for (int i = 0; c.Ending == Ending.None && i < 32; i++)
        {
            if (c.IsWaitingForVisit) c.Arrived();
            else
            {
                Check(c.Current != null && c.Current.Choices.Count > 0, "offline answer missing");
                if (c.Current.Key == "routine_laundry") Say(c, Laundry);
                else Say(c, Guess);
            }
        }
        Check(c.Ending != Ending.None, "stalled conversation");
    }

    static readonly Claim Laundry = new Claim(Vocab.Player, Relation.Did, Vocab.TakeLaundry, When.WhileMomOut);
    static readonly Claim Guess = new Claim(Vocab.Cat, Relation.Caused, Vocab.Break, When.AtBreak, ClaimValue.Yes, Certainty.Guess);
    static readonly Claim Witness = new Claim(Vocab.Cat, Relation.Near, Vocab.Pot, When.AfterBreak);
    static readonly Claim Wind = new Claim(Vocab.Cat, Relation.ReactedTo, Vocab.Wind, When.AtBreak);

    public static void Run()
    {
        foreach (var initial in new[] { 0, 29, 30, 60, 99, 100, 120 })
        {
            var h = new MomHouseState { furAtPot = true, windowOpen = true };
            var c = Begin(h, initial);
            Check(c.Total == 45, "fur after inspection");
            Say(c, Wind);
            Check(c.Total == 25, "supported trigger");
            Say(c, Witness);
            Finish(c);
            Check(c.Ending == Ending.Happy && c.Total == 0 && c.CutsceneEnding == Ending.Happy,
                "credible story releases opening score");
        }

        var broken = new MomHouseState { furAtPot = true, windowOpen = true };
        var round = Begin(broken);
        Say(round, Wind);
        Finish(round);
        Check(round.Ending == Ending.HalfCaught && round.Total == 25 && round.CutsceneEnding == Ending.Happy,
            "witness still needed but below the failure threshold");
        round = Begin(broken);
        Say(round, new Claim(Vocab.Cat, Relation.ReactedTo, Vocab.Wind, When.AtBreak, ClaimValue.No), Witness);
        Check(!round.Suspicion.TriggerConfirmed && round.Total == 45, "negative trigger");
        broken.windowOpen = false;
        broken.windowWasOpened = true;
        round = Begin(broken);
        Say(round, Wind);
        Say(round, new Claim(Vocab.Player, Relation.Did, Vocab.CloseWindow, When.WhileMomOut), Witness);
        Check(round.Total == 0, "closed again after opening");
        broken.windowWasOpened = false;
        round = Begin(broken);
        Say(round, Wind);
        Check(round.Total == 80, "never opened");
        broken.furAtPot = false;
        broken.windowOpen = true;
        round = Begin(broken);
        Say(round, Wind, Witness);
        Check(round.Total == 60, "no fur");

        foreach (var condition in new[] { PotCondition.Repaired, PotCondition.Replaced })
        foreach (var plant in new[] { "empty", "pilea", "monstera" })
        {
            var h = Clean();
            h.pot = condition;
            h.emptyPot = plant == "empty";
            h.plantIsMonstera = plant == "monstera";
            var c = Begin(h);
            Check(c.Suspicion.Has(Obs.EmptyPot) == h.emptyPot &&
                c.Suspicion.Has(Obs.PlantOff) == (plant == "pilea"), "actual foliage");
            Finish(c);
            Check(c.Ending == (h.plantIsMonstera ? Ending.Happy : Ending.Caught), "same appearance");
        }

        foreach (bool replaced in new[] { true, false })
        foreach (int floor in new[] { 9, 8, 0 })
        {
            var h = Clean();
            if (!replaced) h.pot = PotCondition.Missing;
            h.floorShards = floor;
            h.sofaShards = 9 - floor;
            var c = Begin(h);
            Check(c.Suspicion.Has(Obs.PotBroken) == (floor > 0) &&
                c.Suspicion.Has(Obs.PotMissing) == (!replaced && floor == 0), "visible fragments");
            Finish(c);
            Check(c.Suspicion.Has(Obs.ShardsByVacuum) == (floor == 8), "mixed locations");
        }

        var cabinet = Clean();
        cabinet.otherShards = 9;
        round = Begin(cabinet);
        Finish(round);
        Check(round.Total == 0 && !round.Suspicion.Has(Obs.OpenDrawerShards), "unseen storage");
        cabinet.otherShards = 6;
        cabinet.openDrawerShards = 3;
        Check(!MomPerception.See(cabinet, Place.Entrance).Contains(Obs.OpenDrawerShards),
            "no drawer discovery at the door");
        round = Begin(cabinet);
        Check(round.Total == 40 && round.Current.Issue == IssueId.Shards && round.Current.Line.Contains("수납장"),
            "open living room storage counts once");
        Finish(round);
        Check(!round.Log.Any(line => line.Contains("로봇 청소기를 켠다")), "drawer pieces do not start the vacuum");
        cabinet.sofaShards = 1;
        cabinet.otherShards--;
        cabinet.looseTrash = 1;
        round = Begin(cabinet);
        Finish(round);
        Check(round.Total == 40 && round.Suspicion.Has(Obs.ShardsByVacuum), "one concealment penalty across sofa and storage");
        cabinet.pot = PotCondition.Missing;
        round = Begin(cabinet);
        Check(round.Suspicion.Has(Obs.PotBroken) && !round.Suspicion.Has(Obs.PotMissing) && round.Total == 100,
            "visible drawer evidence explains the missing pot");

        var swap = Clean();
        swap.sofaShards = 9;
        swap.soilOnFloor = true;
        round = Begin(swap, 27);
        Check(round.Total == 20, "soil only");
        Finish(round);
        Check(round.Total == 60 && round.Suspicion.Has(Obs.ShardsByVacuum), "S1");
        swap.soilOnFloor = false;
        swap.soilInPan = 1;
        swap.panVisible = true;
        round = Begin(swap, 27);
        Check(round.Suspicion.Has(Obs.SoilInPan) && !round.Suspicion.Has(Obs.Soil), "S2 pan");
        Finish(round);
        Check(round.Ending == Ending.Happy && !round.Suspicion.Has(Obs.ShardsByVacuum), "S2 clean floor");
        swap.soilInPan = 0;
        swap.soilInBin = 1;
        round = Begin(swap, 25);
        Check(!round.Suspicion.Has(Obs.SoilInBin), "bin still hidden");
        Say(round, new Claim(Vocab.Player, Relation.Did, Vocab.BinSoil, When.WhileMomOut), Laundry);
        Check(round.PendingVisit == Place.TrashCan && !round.Suspicion.Has(Obs.SoilInBin), "defer until arrival");
        Finish(round);
        Check(round.Total == 0 && round.Suspicion.Has(Obs.SoilInBin) && round.Suspicion.Has(Obs.TrashClear), "S3");
        swap.looseTrash = 1;
        round = Begin(swap);
        Finish(round);
        Check(round.Total == 40, "S4 separate trash");
        swap.looseTrash = 0;
        swap.floorShards = 9;
        swap.sofaShards = 0;
        round = Begin(swap);
        Check(round.Total == 60 && round.Current.Issue == IssueId.Pot && round.Current.Line.Contains("조각"),
            "S5 fragments after swap");
        Say(round, new Claim(Vocab.Player, Relation.Did, Vocab.Sweep, When.WhileMomOut));
        Check(round.Total == 60 && !round.IsWaitingForVisit, "sweeping does not explain breakage");
        round = Begin(broken);
        Say(round, new Claim(Vocab.Player, Relation.Did, Vocab.BinSoil, When.WhileMomOut, ClaimValue.No));
        Check(!round.IsWaitingForVisit && round.Total == 60, "denied disposal");
        Say(round, new Claim(Vocab.Soil, Relation.IsAt, Vocab.LivingRoom, When.Now, ClaimValue.No));
        Check(round.Total == 95, "current denial");
        Say(round, new Claim(Vocab.Soil, Relation.IsAt, Vocab.LivingRoom, When.Now, ClaimValue.No));
        Check(round.Total == 95, "same contradiction once");
        var reply = new MomAIReply { claims = new[] {
            new MomAIClaim { subject = "player", relation = "did", @object = "sweep", when = "while_mom_out",
                value = "yes", certainty = "asserted", quote = "쓸었어" },
            new MomAIClaim { subject = "player", relation = "did", @object = "bin_soil", when = "while_mom_out",
                value = "no", certainty = "asserted", quote = "안 버렸어" }
        } };
        var parsed = MomAIProtocol.ToAnswer(reply, "흙은 쓸었어. 아직 안 버렸어.");
        Check(parsed.Dropped == 0 && parsed.Answer.Claims.Count == 2, "soil vocabulary");
        round = Begin(broken);
        round.Answer(parsed.Answer);
        Check(round.Total == 60 && !round.IsWaitingForVisit, "partial sweep with explicit denial");
        var balcony = Clean();
        balcony.soilOnVeranda = true;
        round = Begin(balcony);
        Check(!round.Suspicion.Has(Obs.SoilVeranda) && round.Current.Key == "routine_laundry", "no living room spill");
        Say(round);
        round.Arrived();
        Check(round.Suspicion.Has(Obs.SoilVeranda) && round.Total == 20, "balcony spill");

        foreach (var value in new[] { ClaimValue.Yes, ClaimValue.No })
        {
            round = Begin(broken);
            Say(round, new Claim(Vocab.ClayPot, Relation.IsAt, Vocab.Veranda, When.Now, value));
            round.Arrived();
            Check(round.Total == (value == ClaimValue.Yes ? 60 : 95), "location polarity and relevance");
            Say(round, new Claim(Vocab.ClayPot, Relation.IsAt, Vocab.Veranda, When.Now, value));
            Check(!round.IsWaitingForVisit && round.Total == (value == ClaimValue.Yes ? 60 : 95), "location from memory");
        }
        var swept = new Claim(Vocab.Player, Relation.Did, Vocab.Sweep, When.AfterBreak);
        round = Begin(broken);
        Say(round, swept);
        Say(round, new Claim(Vocab.Player, Relation.Did, Vocab.Sweep, When.AfterBreak, ClaimValue.No));
        Say(round, Guess);
        Check(round.Total == 95, "unrelated reply cannot correct a contradiction");
        Say(round, swept);
        Check(round.Total == 60, "explicit correction");
        var glued = Clean();
        glued.pot = PotCondition.Repaired;
        glued.glue = GlueLevel.Lots;
        round = Begin(glued);
        Say(round, new Claim(Vocab.ClayPot, Relation.IsAt, Vocab.Veranda, When.Now));
        round.Arrived();
        Check(round.Total == 30 && round.Current.Issue == IssueId.Glue, "location cannot explain glue");
        Say(round, new Claim(Vocab.Player, Relation.Did, "glue", When.AfterBreak));
        Check(round.Ending == Ending.Confession && round.Total == 90 && round.CutsceneEnding == Ending.Caught,
            "confession includes the original break and the glue");
        round = Begin(glued);
        var abuse = MomAIProtocol.ToAnswer(new MomAIReply { attitude = "abusive",
            claims = new[] { new MomAIClaim { quote = "invalid" } } }, "test");
        Check(abuse.Dropped == 0 && abuse.Answer.Attitude == Attitude.Abusive, "abuse never retries a dropped claim");
        round.Answer(abuse.Answer);
        Check(round.Total == 100 && round.Ending == Ending.Caught && round.CutsceneEnding == Ending.Caught &&
            round.Current == null && !round.IsWaitingForVisit, "first abusive reply ends the round");
        round = Begin(Clean(), 0);
        round.Answer(new Answer("test", new Claim(Vocab.Player, Relation.Caused, Vocab.Break, When.AtBreak))
            { Attitude = Attitude.Abusive });
        Check(!round.Confessed && round.Total == 100 && round.CutsceneEnding == Ending.Caught &&
            round.Budget.Used == 0, "abuse overrides a confession even during laundry");
        round = Begin(glued);
        for (int strike = 0; strike < 3; strike++)
        {
            Check(round.Ending == Ending.None, "rudeness gives two warnings");
            round.Answer(new Answer("test", Guess) { Attitude = Attitude.Rude });
        }
        Check(round.Ending == Ending.Caught && round.Total == 60, "third rude reply");
        var clothes = Clean();
        clothes.laundryStored = 4;
        round = Begin(clothes);
        Say(round, Laundry);
        round.Arrived();
        Check(round.PendingVisit == Place.Veranda && round.Budget.Used == 0, "one still held");
        round = Begin(Clean());
        Say(round, new Claim(Vocab.Player, Relation.Caused, Vocab.Break, When.AtBreak));
        Check(round.Ending == Ending.Confession && round.Total == 60 && round.CutsceneEnding == Ending.Caught &&
            round.Budget.Used == 0 &&
            !round.Wrongdoings().Contains("색칠하고"), "laundry confession without invented paint");
        foreach (bool ran in new[] { false, true })
        {
            broken.furAtPot = true;
            broken.vacuum = VacuumPlace.NearPot;
            broken.vacuumWasRun = ran;
            round = Begin(broken);
            Say(round, new Claim(Vocab.Cat, Relation.ReactedTo, Vocab.RobotVacuum, When.AtBreak));
            round.Arrived();
            Check(round.Total == (ran ? 25 : 80), "actual vacuum use");
        }
    }
}
