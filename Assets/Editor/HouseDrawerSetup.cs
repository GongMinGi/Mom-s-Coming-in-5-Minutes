using System;
using System.Collections.Generic;
using System.Linq;
using Home;
using MomsComing.PlanterPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Builds the two-piece hiding space behind each existing storage opening.</summary>
public static class HouseDrawerSetup
{
    public static void Configure(HouseStorage storage)
    {
        if (!storage || Application.isPlaying)
            throw new InvalidOperationException("Configure drawer storage in an open House scene in Edit Mode.");

        var drawers = new List<HouseShardDrawer>();
        var previous = storage.drawers ?? Array.Empty<HouseShardDrawer>();
        foreach (var opening in storage.panels)
        {
            if (!opening || opening.panels == null || opening.panels.Length == 0)
                throw new InvalidOperationException("Every storage opening needs its existing panel.");

            bool wasOpen = opening.IsOpen;
            opening.SetOpen(false, true);
            Physics.SyncTransforms();
            try
            {
                var panel = opening.panels[0].part;
                var box = panel.GetComponent<BoxCollider>();
                if (!box) throw new InvalidOperationException("Missing panel collider on " + opening.name);
                var bounds = box.bounds;
                var front = Vector3.ProjectOnPlane(panel.TransformDirection(Vector3.down), Vector3.up).normalized;
                var right = Vector3.Cross(Vector3.up, front);
                float width = Mathf.Abs(right.x) * bounds.size.x + Mathf.Abs(right.z) * bounds.size.z;
                bool sliding = Vector3.Distance(opening.panels[0].closedPosition,
                    opening.panels[0].openPosition) > .01f;
                var size = new Vector3(Mathf.Max(.25f, width - .06f), .18f, .30f);
                var center = bounds.center - front * (.035f + size.z * .5f);
                center.y = bounds.min.y + .035f;

                switch (panel.parent.name)
                {
                    case "Wardrobe":
                        size = new Vector3(.65f, .18f, .40f);
                        center = bounds.center - front * (.035f + size.z * .5f);
                        var spot = storage.spots.FirstOrDefault(s => s.opening == opening);
                        center.y = spot.anchor ? spot.anchor.position.y : bounds.min.y + .38f;
                        break;
                    case "TVStand":
                        size = new Vector3(Mathf.Min(.47f, width - .06f), .18f, .30f);
                        break;
                    case "ShoeCabinet":
                        size = new Vector3(.40f, .18f, .28f);
                        center = bounds.center - front * (.045f + size.z * .5f);
                        center.y = bounds.min.y + .10f;
                        if (sliding)
                        {
                            size = new Vector3(.78f, .13f, .15f);
                            // Reserve the middle/front of the drawer for the randomized glue bottle.
                            center = bounds.center - front * .325f;
                            center.y = bounds.min.y + .025f;
                        }
                        break;
                    case "Bookcase":
                        size = new Vector3(.36f, .14f, .28f);
                        center = bounds.center - front * (.035f + size.z * .5f);
                        center.y = bounds.min.y + .035f;
                        break;
                    case "ArtDesk":
                        size = new Vector3(.38f, .09f, .25f);
                        // The glue spot is at the front-left. Store pieces in the back of the tray.
                        center = bounds.center - front * .365f;
                        center.y = bounds.min.y + .025f;
                        break;
                }

                var drawer = previous.FirstOrDefault(d => d && d.opening == opening);
                string label = "Shard storage " + drawers.Count.ToString("00") + " " + opening.name;
                var parent = sliding ? panel : panel.parent;
                if (!drawer)
                {
                    var existing = parent.Find(label);
                    var root = existing ? existing.gameObject : new GameObject(label);
                    drawer = root.GetComponent<HouseShardDrawer>();
                    if (!drawer) drawer = root.AddComponent<HouseShardDrawer>();
                }

                drawer.name = label;
                drawer.transform.SetParent(parent, false);
                drawer.transform.SetPositionAndRotation(center, Quaternion.LookRotation(front, Vector3.up));
                drawer.transform.localScale = Vector3.one;
                drawer.opening = opening;
                drawer.interiorSize = size;
                drawer.limit = 2;
                drawer.surface = drawer.GetComponent<PlanterPlacementSurface>();
                if (!drawer.surface) drawer.surface = drawer.gameObject.AddComponent<PlanterPlacementSurface>();
                drawer.surface.actionName = "서랍에 화분 조각 숨기기";
                drawer.surface.allowRepair = false;
                drawer.surface.repairController = null;
                var slots = new Transform[9];
                for (int i = 0; i < slots.Length; i++)
                {
                    string slotName = "Shard " + i;
                    slots[i] = drawer.transform.Find(slotName);
                    if (!slots[i])
                    {
                        slots[i] = new GameObject(slotName).transform;
                        slots[i].SetParent(drawer.transform, false);
                    }
                    slots[i].SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    slots[i].localScale = Vector3.one;
                }
                drawer.surface.slots = slots;
                drawer.access = drawer.GetComponent<BoxCollider>();
                if (!drawer.access) drawer.access = drawer.gameObject.AddComponent<BoxCollider>();
                drawer.access.isTrigger = true;
                // Reach the opening before the furniture's coarse collision volume.
                // The closed panel still occludes this trigger, and runtime checks the opening state.
                drawer.access.center = Vector3.up * (size.y * .5f) + Vector3.forward * .02f;
                drawer.access.size = size + Vector3.forward * .04f;
                drawer.access.enabled = true;
                EditorUtility.SetDirty(drawer);
                EditorUtility.SetDirty(drawer.surface);
                EditorUtility.SetDirty(drawer.access);
                drawers.Add(drawer);
            }
            finally
            {
                opening.SetOpen(wasOpen, true);
            }
        }

        storage.drawers = drawers.ToArray();
        EditorUtility.SetDirty(storage);
        EditorSceneManager.MarkSceneDirty(storage.gameObject.scene);
        Physics.SyncTransforms();
    }
}
