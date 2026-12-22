using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Home;
using MomsComing.PlanterPrototype;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>Exercises one pickup across a successful repair, a failed repair and another retry.</summary>
public static class HouseGlueInventoryValidation
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("GLUE_INVENTORY_FAIL " + message);
    }

    public static IEnumerator Check(HouseInteractionController house)
    {
        Require(house && house.planters && house.planters.repair && !house.IntroActive,
            "requires the playable house after its intro");
        var pots = house.planters;
        var repair = pots.repair;
        var controller = repair.Controller;
        var bottle = repair.storage.glue;
        var inventory = Object.FindAnyObjectByType<HouseInventoryView>();
        var assembly = repair.GetComponent<PlanterRepairAssembly>();
        var minigame = (PlanterGlueMinigame)typeof(PlanterRepairController)
            .GetField("glueMinigame", Private).GetValue(controller);
        var paint = (PlanterGluePaint)typeof(PlanterGlueMinigame)
            .GetField("paint", Private).GetValue(minigame);
        var collapse = repair.GetComponent<PlanterRepairCollapse>();
        var sequence = Object.FindAnyObjectByType<MomsComing.MomAI.HouseMomSequence>();
        bool sequenceWasEnabled = sequence && sequence.enabled;
        Require(inventory && inventory.repair == controller, "inventory binding");
        var saved = new List<(object owner, FieldInfo field, object value)>();
        var timeLimit = typeof(PlanterGlueMinigame).GetField("timeLimit", Private);

        string Status() => $"state={controller.State}, running={minigame.IsRunning}, " +
            $"outcome={minigame.Outcome}, coverage={minigame.FinalCoverage01:F3}, " +
            $"liveCoverage={paint.Coverage01:F3}, stopped={minigame.StoppedEarly}, " +
            $"remaining={minigame.RemainingSeconds:F3}, broken={pots.Hero.IsBroken}, " +
            $"hasGlue={controller.HasGlue}";

        void Override(object owner, string name, object value)
        {
            var field = owner.GetType().GetField(name, Private);
            saved.Add((owner, field, field.GetValue(owner)));
            field.SetValue(owner, value);
        }

        void Ownership(bool expected, string stage)
        {
            inventory.Refresh();
            Require(controller.HasGlue == expected && inventory.ShowsGlue == expected,
                "ownership and icon " + stage);
            Require(bottle.IsAvailable != expected, "single pickup state " + stage);
        }

        void BeginAttempt()
        {
            Require(!controller.IsActive && !house.IntroActive, "ready for another repair");
            // Deliberately avoid the developer shortcut: it restarts the round and could recollect glue.
            var hero = pots.Hero;
            hero.Fracture(hero.transform.position, Vector3.zero);
            hero.spill.Clear();
            var rest = typeof(HouseRepair).GetMethod("RestShard", Private);
            var store = typeof(PlanterPlacementSurface).GetMethod("Store", Private);
            foreach (var body in hero.ceramicShards)
            {
                var shard = body.GetComponent<PlanterShardInteractable>();
                rest.Invoke(repair, new object[] { shard, repair.surface });
                Require((bool)store.Invoke(repair.surface, new object[] { shard }), "store actual shard");
            }
            typeof(HouseRepair).GetField("batch", Private).SetValue(repair, hero);
            typeof(HouseRepair).GetProperty("CanStart").GetSetMethod(true)
                .Invoke(repair, new object[] { true });
            Require(repair.TryStart(), "begin actual repair");
            assembly.SnapAllPiecesForTesting();
            controller.EvaluateRepair();
        }

        IEnumerator WaitFor(Func<bool> predicate, string stage)
        {
            float until = Time.realtimeSinceStartup + 6f;
            while (!predicate() && Time.realtimeSinceStartup < until) yield return null;
            Require(predicate(), "timeout " + stage);
        }

        try
        {
            // Resetting the fixture starts another intro; keep that sequence from taking its controls.
            if (sequenceWasEnabled) sequence.enabled = false;
            Override(controller, "resultDelay", 0f);
            Override(controller, "successDelay", 0f);
            Override(minigame, "moveDuration", 0f);
            Override(minigame, "instructionDuration", 0f);
            // Nested IEnumerator waits can resume their parent a frame after the predicate succeeds.
            // Leave enough budget for the success fixture even when the Editor stalls for a frame.
            Override(minigame, "timeLimit", 5f);
            Override(collapse, "collapseDuration", .1f);
            pots.RestartRound();
            yield return null;
            Ownership(false, "before pickup");
            Require(bottle.TryCollect(), "first and only pickup");
            Ownership(true, "after pickup");
            var sameHero = pots.Hero;

            BeginAttempt();
            yield return WaitFor(() => minigame.IsRunning, "first glue stage");
            Require(controller.State == PlanterRepairState.Gluing && minigame.IsRunning,
                "first stage is still accepting input: " + Status());
            var total = typeof(PlanterGluePaint).GetField("totalLength", Private);
            var covered = typeof(PlanterGluePaint).GetField("coveredLength", Private);
            float length = (float)total.GetValue(paint);
            Require(length > 0f && paint.SampleCount > 0, "actual seam preparation");
            // Control only the result input; run the real successful repair and restoration pipeline.
            covered.SetValue(paint, length * .5f);
            Require(Mathf.Abs(paint.Coverage01 - .5f) < .001f,
                "deterministic success coverage: " + Status());
            minigame.FinishEarly();
            yield return WaitFor(() => !controller.IsActive, "successful repair");
            Require(pots.Hero == sameHero && !sameHero.IsBroken && pots.At(0) == sameHero &&
                minigame.Outcome == PlanterGlueOutcome.Glued, "successful physical repair: " + Status());
            Ownership(true, "after success");

            timeLimit.SetValue(minigame, .25f);
            BeginAttempt();
            yield return WaitFor(() => !controller.IsActive, "failed repair");
            Require(pots.Hero == sameHero && sameHero.IsBroken && minigame.RanOutOfGlue &&
                minigame.Outcome == PlanterGlueOutcome.Failed && repair.surface.OccupiedCount == 0,
                "real timeout failure and collapse: " + Status());
            Ownership(true, "after failure");

            timeLimit.SetValue(minigame, 5f);
            BeginAttempt();
            yield return WaitFor(() => minigame.IsRunning, "third glue stage without recollecting");
            Require(controller.State == PlanterRepairState.Gluing && assembly.SnappedCount == 9 &&
                pots.Hero == sameHero, "third attempt accepts the same owned glue");
            Ownership(true, "third attempt");
            controller.AbortRepair();
            pots.RestartRound();
            yield return null;
            Ownership(false, "new round");
            Debug.Log("GLUE_INVENTORY_PASS one pickup; success, timeout failure, third retry; reset clears slot");
        }
        finally
        {
            controller.AbortRepair();
            foreach (var entry in saved) entry.field.SetValue(entry.owner, entry.value);
            if (sequenceWasEnabled && sequence) sequence.enabled = true;
        }
    }
}
