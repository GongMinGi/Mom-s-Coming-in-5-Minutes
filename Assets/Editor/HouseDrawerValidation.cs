using System;
using System.Linq;
using System.Reflection;
using Home;
using MomsComing.MomAI;
using MomsComing.PlanterPrototype;
using UnityEngine;

/// <summary>Play-mode checks using the same occluded E-interaction rays as the player.</summary>
public static class HouseDrawerValidation
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("DRAWER FAIL " + message);
    }

    public static void Check(HouseInteractionController house)
    {
        Require(Application.isPlaying && house && !house.IntroActive,
            "requires active first-person play mode");
        var pots = house.planters;
        var repair = pots.repair;
        var storage = repair.storage;
        var openings = UnityEngine.Object.FindAnyObjectByType<HouseOpenings>();
        MomHouseState Snapshot() => HouseMomStateCapture.Capture(pots, repair, openings, null, Vector3.zero, false, false);
        var held = typeof(HouseRepair).GetField("<Held>k__BackingField", PrivateInstance);
        var carry = typeof(PlanterShardInteractable).GetMethod("Carry", PrivateInstance);
        var drop = typeof(HouseRepair).GetMethod("DropAt", PrivateInstance);
        Require(held != null && carry != null && drop != null, "fixture methods");
        Require(storage.drawers != null && storage.drawers.Length == storage.panels.Length,
            "every storage opening has a drawer");
        int checkedDrawers = 0;

        void Hold(PlanterShardInteractable shard)
        {
            Require(!repair.Held && shard.CanPickUp, "fixture hand is free");
            carry.Invoke(shard, new object[] { house.viewCamera.transform,
                new Vector3(.20f, -.145f, .49f), house.holdEulerAngles, .21f });
            held.SetValue(repair, shard);
            Physics.SyncTransforms();
        }

        void PutAside()
        {
            var shard = repair.Held;
            Require(shard, "retrieved piece is held");
            Require((bool)drop.Invoke(repair, new object[] {
                new Vector3(100 + shard.shardIndex, .05f, 100) }), "return piece to floor");
            Require(!repair.Held && !shard.IsHeld && !shard.PlacedSurface &&
                Vector3.Distance(shard.transform.lossyScale, shard.OriginalWorldScale) < .001f,
                "retrieved piece restores original world scale");
        }

        Ray FindRay(HouseShardDrawer drawer, string action)
        {
            var bounds = drawer.access.bounds;
            var front = drawer.transform.forward;
            var directions = new[] { front, Vector3.up, -front, Vector3.right, Vector3.left,
                Vector3.forward, Vector3.back, (front + Vector3.up).normalized,
                (front + Vector3.right).normalized, (front + Vector3.left).normalized };
            foreach (float distance in new[] { .6f, .9f, .35f, 1.2f })
            foreach (var direction in directions)
            foreach (float offset in new[] { 0f, -.65f, .65f })
            {
                var point = bounds.center + drawer.transform.right * bounds.extents.magnitude * offset * .4f;
                var ray = new Ray(point + direction * distance, -direction);
                if (house.ResolveFocus(ray) && house.FocusPrompt.Contains("서랍") &&
                    house.FocusPrompt.Contains(action)) return ray;
            }
            throw new InvalidOperationException("DRAWER FAIL no " + action + " ray for " + drawer.opening.name +
                " at " + bounds.center + "; last prompt=" + house.FocusPrompt);
        }

        void VerifyFit(HouseShardDrawer drawer)
        {
            var boxes = drawer.surface.GetStoredShards().Select(shard =>
            {
                var vertices = shard.GetComponent<MeshFilter>().sharedMesh.vertices;
                var bounds = new Bounds(drawer.transform.InverseTransformPoint(
                    shard.transform.TransformPoint(vertices[0])), Vector3.zero);
                foreach (var vertex in vertices)
                    bounds.Encapsulate(drawer.transform.InverseTransformPoint(shard.transform.TransformPoint(vertex)));
                return bounds;
            }).ToArray();
            foreach (var bounds in boxes)
                Require(bounds.min.x >= -drawer.interiorSize.x * .5f - .001f &&
                    bounds.max.x <= drawer.interiorSize.x * .5f + .001f &&
                    bounds.min.y >= -.001f && bounds.max.y <= drawer.interiorSize.y + .001f &&
                    bounds.min.z >= -drawer.interiorSize.z * .5f - .001f &&
                    bounds.max.z <= drawer.interiorSize.z * .5f + .001f,
                    "piece fits inside " + drawer.opening.name);
            if (boxes.Length == 2)
                Require(!boxes[0].Intersects(boxes[1]), "pieces do not overlap in " + drawer.opening.name);
        }

        try
        {
            pots.RestartRound();
            Require(storage.glue.TryCollect(), "collect reusable glue before testing shard-only drawer prompts");
            var shell = pots.Hero;
            shell.Fracture(shell.transform.position, Vector3.zero);
            var pieces = shell.ceramicShards.Select(body => body.GetComponent<PlanterShardInteractable>()).ToArray();
            Require(pieces.Length >= 3, "three distinct shards");
            foreach (var piece in pieces)
            {
                var body = piece.Body;
                body.linearVelocity = body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
                body.useGravity = false;
                body.position = new Vector3(100 + piece.shardIndex, .5f, 100);
            }
            Physics.SyncTransforms();

            foreach (var drawer in storage.drawers)
            {
                Require(drawer && drawer.opening && drawer.surface && drawer.access && drawer.limit == 2,
                    "configured two-piece drawer");
                Require(drawer.surface.OccupiedCount == 0 && !drawer.IsAccessible,
                    "starts closed and empty " + drawer.opening.name);
                drawer.opening.SetOpen(true, true);
                Physics.SyncTransforms();

                Ray hideRay = default;
                for (int i = 0; i < 2; i++)
                {
                    Hold(pieces[i]);
                    hideRay = FindRay(drawer, "숨기기");
                    Require(house.TryInteract(hideRay) && !repair.Held &&
                        drawer.surface.OccupiedCount == i + 1 && drawer.Contains(pieces[i]) &&
                        pieces[i].PlacedSurface == drawer.surface && !pieces[i].IsHeld &&
                        pieces[i].Body.isKinematic, "store " + (i + 1) + " in " + drawer.opening.name);
                }
                VerifyFit(drawer);
                bool living = drawer.opening.name.StartsWith("TV") || drawer.opening.name.StartsWith("Books");
                var open = Snapshot();
                Require(open.openDrawerShards == (living ? 2 : 0) && !open.OnFloor,
                    "only open living room storage is visible " + drawer.name);

                Hold(pieces[2]);
                Require(!drawer.CanStore(pieces[2]) && !drawer.TryStore(pieces[2]),
                    "third piece rejected " + drawer.opening.name);
                house.TryInteract(hideRay);
                Require(repair.Held == pieces[2] && pieces[2].IsHeld && drawer.surface.OccupiedCount == 2,
                    "full drawer preserves held third piece " + drawer.opening.name);
                PutAside();

                drawer.opening.SetOpen(true, true);
                Physics.SyncTransforms();
                var retrieveRay = FindRay(drawer, "꺼내기");
                drawer.opening.SetOpen(false, true);
                Physics.SyncTransforms();
                Require(!drawer.IsAccessible && !drawer.TryRetrieve(drawer.access.bounds.center),
                    "closed drawer hides pieces " + drawer.opening.name);
                var closed = Snapshot();
                Require(closed.openDrawerShards == 0 && !closed.OnFloor, "closed storage hides pieces from Mom " + drawer.name);
                house.TryInteract(retrieveRay);
                Require(!repair.Held && drawer.surface.OccupiedCount == 2,
                    "closed drawer ray cannot take pieces " + drawer.opening.name);
                drawer.opening.SetOpen(true, true);
                Physics.SyncTransforms();

                for (int remaining = 1; remaining >= 0; remaining--)
                {
                    Require(house.TryInteract(FindRay(drawer, "꺼내기")) && repair.Held &&
                        repair.Held.IsHeld && !repair.Held.PlacedSurface &&
                        drawer.surface.OccupiedCount == remaining,
                        "retrieve after reopening " + drawer.opening.name);
                    var recovered = repair.Held;
                    PutAside();
                    if (remaining == 1)
                    {
                        Hold(recovered);
                        Require(house.TryInteract(FindRay(drawer, "숨기기")) &&
                            drawer.surface.OccupiedCount == 2, "reuse vacant cell " + drawer.opening.name);
                        VerifyFit(drawer);
                        Require(house.TryInteract(FindRay(drawer, "꺼내기")) && repair.Held &&
                            drawer.surface.OccupiedCount == 1, "retrieve from reused cell " + drawer.opening.name);
                        PutAside();
                    }
                }
                drawer.opening.SetOpen(false, true);
                checkedDrawers++;
            }

            var last = storage.drawers[storage.drawers.Length - 1];
            last.opening.SetOpen(true, true);
            Physics.SyncTransforms();
            Hold(pieces[0]);
            Require(house.TryInteract(FindRay(last, "숨기기")), "store before round reset");
            Hold(pieces[1]);
            pots.RestartRound();
            Require(!repair.Held && storage.drawers.All(drawer => drawer.surface.OccupiedCount == 0 &&
                !drawer.opening.IsOpen) && pieces.All(piece => !piece.gameObject.activeInHierarchy &&
                !piece.transform.IsChildOf(house.viewCamera.transform)),
                "reset clears hidden and held pieces and closes drawers");
            Debug.Log("DRAWER_PASS " + checkedDrawers +
                " drawers; two-piece capacity, full/closed guards, E hide/retrieve, restored scale, round reset");
        }
        finally
        {
            pots.RestartRound();
            Physics.SyncTransforms();
        }
    }
}
