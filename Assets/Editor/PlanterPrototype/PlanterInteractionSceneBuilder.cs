using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MomsComing.PlanterPrototype.Editor
{
    public static class PlanterInteractionSceneBuilder
    {
        public const string ScenePath = "Assets/Scenes/VaseModifying.unity";
        public const string AssetRoot = "Assets/PlanterPrototype/Interaction";

        [MenuItem("Tools/Planter Prototype/Inspect VaseModifying Geometry")]
        public static void Inspect()
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            Directory.CreateDirectory("Logs/PlanterInteraction");
            var sofa = GameObject.Find("FN_Sofa_Loveseat");
            var info = new System.Text.StringBuilder();
            foreach (var renderer in sofa.GetComponentsInChildren<Renderer>())
            {
                info.AppendLine(renderer.name + " bounds=" + renderer.bounds.ToString("F4") + " transform=" + renderer.transform.localToWorldMatrix);
                var filter = renderer.GetComponent<MeshFilter>();
                if (filter != null) info.AppendLine("mesh=" + AssetDatabase.GetAssetPath(filter.sharedMesh));
            }
            var sofaFilter = sofa.GetComponentInChildren<MeshFilter>();
            var sofaCollider = sofaFilter.gameObject.AddComponent<MeshCollider>();
            sofaCollider.sharedMesh = sofaFilter.sharedMesh;
            Physics.SyncTransforms();
            Bounds sofaBounds = sofa.GetComponentInChildren<Renderer>().bounds;
            for (int xi = 1; xi <= 5; xi++)
            {
                float x = Mathf.Lerp(sofaBounds.min.x, sofaBounds.max.x, xi / 6f);
                for (int zi = 1; zi <= 5; zi++)
                {
                    float z = Mathf.Lerp(sofaBounds.min.z, sofaBounds.max.z, zi / 6f);
                    if (sofaCollider.Raycast(new Ray(new Vector3(x, 0.006f, z), Vector3.up), out RaycastHit hit, 1f))
                        info.AppendLine($"underside {xi},{zi}: x={x:F4} z={z:F4} y={hit.point.y:F4}");
                }
            }
            Object.DestroyImmediate(sofaCollider);
            File.WriteAllText("Logs/PlanterInteraction/inspection.txt", info.ToString());
            Capture("Logs/PlanterInteraction/inspection.png", new Vector3(1.5f, 1.8f, -4.5f), new Vector3(-2.3f, 0.6f, -1.5f));
        }

        [MenuItem("Tools/Planter Prototype/Setup VaseModifying Interactions")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before configuring VaseModifying.");
            if (UnityEngine.SceneManagement.SceneManager.GetActiveScene().path != ScenePath)
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            var demo = Object.FindAnyObjectByType<PlanterDemoController>();
            if (demo == null || demo.planter == null) throw new InvalidOperationException("The existing planter prototype is required.");
            EnsureFolder(AssetRoot);
            EnsureFolder(AssetRoot + "/Meshes");
            EnsureFolder(AssetRoot + "/Prefabs");
            BreakablePlanter planter = demo.planter;
            GameObject assembly = planter.transform.parent.gameObject;
            if (PrefabUtility.IsPartOfPrefabInstance(assembly))
                PrefabUtility.UnpackPrefabInstance(assembly, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);

            Material[] ceramicMaterials = planter.ceramicShards[0].GetComponent<Renderer>().sharedMaterials;
            PhysicsMaterial ceramicPhysics = planter.ceramicShards[0].GetComponent<Collider>().sharedMaterial;
            foreach (Rigidbody oldShard in planter.ceramicShards) Object.DestroyImmediate(oldShard.gameObject);
            var bodies = new List<Rigidbody>();
            for (int sector = 0; sector < 4; sector++)
            for (int band = 0; band < 2; band++)
                bodies.Add(CreateShard($"Ceramic 9-piece {sector + 1:00} {(band == 0 ? "body" : "rim")}",
                    PlanterMeshFactory.CreatePotShard(sector, band, 4, 4), planter, bodies.Count, ceramicMaterials, ceramicPhysics));
            bodies.Add(CreateShard("Ceramic 9-piece base", PlanterMeshFactory.CreatePotBase(), planter, 8, ceramicMaterials, ceramicPhysics));
            planter.ceramicShards = bodies.ToArray();
            assembly.name = "Breakable planter - 9 pieces";
            PrefabUtility.SaveAsPrefabAssetAndConnect(assembly, AssetRoot + "/Prefabs/BreakablePlanter9.prefab", InteractionMode.AutomatedAction);

            var previousPlacement = GameObject.Find("Fragment placement");
            if (previousPlacement != null) Object.DestroyImmediate(previousPlacement);
            var placementRoot = new GameObject("Fragment placement");
            placementRoot.transform.SetParent(demo.transform, false);
            // Slot roots stay unscaled: furniture import transforms can include scale 100 and axis conversions.
            placementRoot.transform.SetParent(null, true);
            placementRoot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            placementRoot.transform.localScale = Vector3.one;
            var table = GameObject.Find("Table top");
            var sofa = GameObject.Find("FN_Sofa_Loveseat");
            if (table == null || sofa == null) throw new InvalidOperationException("Table top and the supplied FN_Sofa_Loveseat are required.");
            var tableSurface = MakeSurface("Table placement", "Place", placementRoot.transform);
            var sofaSurface = MakeSurface("Sofa placement", "Hide", placementRoot.transform);
            AddTarget(table, tableSurface, false);
            foreach (MeshFilter filter in sofa.GetComponentsInChildren<MeshFilter>())
            {
                var collider = filter.GetComponent<MeshCollider>();
                if (collider == null) collider = filter.gameObject.AddComponent<MeshCollider>();
                collider.sharedMesh = filter.sharedMesh;
                collider.convex = false;
                AddTarget(filter.gameObject, sofaSurface, false);
            }
            Physics.SyncTransforms();

            // Keep every physical shard at its original size. If the original small furniture cannot
            // hold them, enlarge its usable footprint slightly rather than shrinking the ceramics.
            Pose[] tablePoses = null;
            float originalTableDepth = 0.8f;
            bool tableFit = false;
            foreach (float depth in new[] { originalTableDepth, 0.95f, 1.1f, 1.25f })
            {
                Vector3 scale = table.transform.localScale;
                scale.z = depth;
                table.transform.localScale = scale;
                Physics.SyncTransforms();
                Bounds bounds = table.GetComponent<Collider>().bounds;
                Bounds volume = new Bounds(new Vector3(bounds.center.x, bounds.max.y + 0.19f, bounds.center.z),
                    new Vector3(bounds.size.x - 0.05f, 0.375f, bounds.size.z - 0.05f));
                if (!PlanterPlacementLayout.TryCreate(planter.ceramicShards, volume, out tablePoses))
                {
                    Debug.Log($"[PlanterInteraction] Table {volume.size}: {PlanterPlacementLayout.LastFailure}");
                    continue;
                }
                tableFit = true;
                break;
            }
            if (!tableFit) throw new InvalidOperationException("Nine original-size pieces could not be fitted safely on the table. " + PlanterPlacementLayout.LastFailure);
            WriteSlots(tableSurface, tablePoses);

            Pose[] sofaPoses = null;
            Bounds sofaBounds = default;
            float ceiling = 0f;
            bool sofaFit = false;
            Vector3 sofaImportScale = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PlanterPrototype/Meshes/FN_Sofa_Loveseat.fbx").transform.localScale;
            foreach (float scale in new[] { 1f, 1.1f, 1.2f, 1.3f, 1.4f })
            {
                sofa.transform.localScale = sofaImportScale * scale;
                // Its back stays clear of the left wall when the supplied compact model is enlarged.
                Vector3 position = sofa.transform.position;
                position.x = Mathf.Max(-2.8f, -3.3f + 0.396f * scale);
                sofa.transform.position = position;
                Physics.SyncTransforms();
                sofaBounds = CombinedBounds(sofa);
                ceiling = SofaUnderside(sofa, sofaBounds);
                float floor = 0.006f;
                float top = ceiling - 0.008f;
                Bounds volume = new Bounds(new Vector3(sofaBounds.center.x, (floor + top) * 0.5f, sofaBounds.center.z),
                    new Vector3(sofaBounds.size.x - 0.10f, top - floor, sofaBounds.size.z - 0.14f));
                if (!PlanterPlacementLayout.TryCreate(planter.ceramicShards, volume, out sofaPoses))
                {
                    Debug.Log($"[PlanterInteraction] Sofa {volume.size}: {PlanterPlacementLayout.LastFailure}");
                    continue;
                }
                sofaFit = true;
                break;
            }
            if (!sofaFit) throw new InvalidOperationException("Nine original-size pieces could not be fitted within the sofa clearance.");
            WriteSlots(sofaSurface, sofaPoses);
            var access = new GameObject("Sofa low retrieval area", typeof(BoxCollider), typeof(PlanterPlacementTarget));
            access.transform.SetParent(sofaSurface.transform, false);
            access.transform.position = new Vector3(sofaBounds.max.x + 0.006f, ceiling * 0.5f, sofaBounds.center.z);
            var accessCollider = access.GetComponent<BoxCollider>();
            accessCollider.isTrigger = true;
            accessCollider.size = new Vector3(0.065f, Mathf.Max(0.09f, ceiling - 0.01f), sofaBounds.size.z - 0.12f);
            var accessTarget = access.GetComponent<PlanterPlacementTarget>();
            accessTarget.surface = sofaSurface;
            accessTarget.allowPlacement = true;
            accessTarget.allowRetrieval = true;

            var interaction = demo.GetComponent<PlanterInteractionController>();
            if (interaction == null) interaction = demo.gameObject.AddComponent<PlanterInteractionController>();
            interaction.planter = planter;
            interaction.viewCamera = demo.viewCamera;
            interaction.playerRoot = demo.player.transform;
            interaction.shards = planter.ceramicShards.Select(body => body.GetComponent<PlanterShardInteractable>()).ToArray();
            interaction.surfaces = new[] { tableSurface, sofaSurface };
            interaction.interactionDistance = 2.5f;
            demo.firstPersonInteractionMode = true;
            demo.interaction = interaction;
            Vector3 planterPosition = planter.transform.position;
            planterPosition.z = table.GetComponent<Collider>().bounds.min.z + 0.13f;
            planter.transform.position = planterPosition;
            Physics.SyncTransforms();
            VerifyPreparedPoses(planter, tableSurface, table.GetComponent<Collider>().bounds, float.PositiveInfinity, null);
            VerifyPreparedPoses(planter, sofaSurface, sofaBounds, ceiling, sofa.GetComponentsInChildren<Collider>());
            EditorUtility.SetDirty(demo);
            EditorUtility.SetDirty(interaction);
            PrefabUtility.SaveAsPrefabAssetAndConnect(assembly, AssetRoot + "/Prefabs/BreakablePlanter9.prefab", InteractionMode.AutomatedAction);
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);
            Directory.CreateDirectory("Logs/PlanterInteraction");
            File.WriteAllText("Logs/PlanterInteraction/setup.txt", $"ceramicPieces=9\ntableSize={table.GetComponent<Collider>().bounds.size}\nsofaScale={sofa.transform.localScale}\nsofaBounds={sofaBounds}\nsofaUnderside={ceiling}\n");
            Debug.Log("[PlanterInteraction] VaseModifying configured with nine isolated ceramic meshes, FPS controls, and reusable sofa/table placements.");
        }

        private static Rigidbody CreateShard(string name, Mesh mesh, BreakablePlanter planter, int index, Material[] materials, PhysicsMaterial physics)
        {
            Vector3 center = mesh.bounds.center;
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] -= center;
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            mesh.name = name;
            string path = AssetRoot + "/Meshes/" + name + ".asset";
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null) { AssetDatabase.CreateAsset(mesh, path); saved = mesh; }
            else { EditorUtility.CopySerialized(mesh, saved); Object.DestroyImmediate(mesh); EditorUtility.SetDirty(saved); }
            var shard = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer), typeof(Rigidbody), typeof(MeshCollider), typeof(PlanterShardInteractable));
            shard.transform.SetParent(planter.transform, false);
            shard.transform.localPosition = center;
            shard.GetComponent<MeshFilter>().sharedMesh = saved;
            shard.GetComponent<MeshRenderer>().sharedMaterials = materials;
            Rigidbody body = shard.GetComponent<Rigidbody>();
            body.mass = index == 8 ? 0.065f : 0.13f;
            body.isKinematic = true;
            body.useGravity = false;
            body.linearDamping = 0.08f;
            body.angularDamping = 0.24f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.solverIterations = 10;
            body.sleepThreshold = 0.025f;
            var collider = shard.GetComponent<MeshCollider>();
            collider.sharedMesh = saved;
            collider.convex = true;
            collider.sharedMaterial = physics;
            collider.contactOffset = 0.002f;
            collider.enabled = false;
            var interactable = shard.GetComponent<PlanterShardInteractable>();
            interactable.planter = planter;
            interactable.shardIndex = index;
            return body;
        }

        private static PlanterPlacementSurface MakeSurface(string name, string action, Transform parent)
        {
            var obj = new GameObject(name, typeof(PlanterPlacementSurface));
            obj.transform.SetParent(parent, false);
            var surface = obj.GetComponent<PlanterPlacementSurface>();
            surface.actionName = action;
            return surface;
        }

        private static void AddTarget(GameObject target, PlanterPlacementSurface surface, bool retrieval)
        {
            var component = target.GetComponent<PlanterPlacementTarget>();
            if (component == null) component = target.AddComponent<PlanterPlacementTarget>();
            component.surface = surface;
            component.allowPlacement = true;
            component.allowRetrieval = retrieval;
        }

        private static void WriteSlots(PlanterPlacementSurface surface, Pose[] poses)
        {
            surface.slots = new Transform[poses.Length];
            for (int i = 0; i < poses.Length; i++)
            {
                var obj = new GameObject($"Piece {i + 1:00} pose");
                obj.transform.SetParent(surface.transform, false);
                obj.transform.SetPositionAndRotation(poses[i].position, poses[i].rotation);
                surface.slots[i] = obj.transform;
            }
        }

        private static Bounds CombinedBounds(GameObject root)
        {
            var renderers = root.GetComponentsInChildren<Renderer>();
            Bounds bounds = renderers[0].bounds;
            foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
            return bounds;
        }

        private static float SofaUnderside(GameObject sofa, Bounds bounds)
        {
            float underside = bounds.max.y;
            foreach (Collider collider in sofa.GetComponentsInChildren<Collider>())
                if (collider.Raycast(new Ray(new Vector3(bounds.center.x, 0.006f, bounds.center.z), Vector3.up), out RaycastHit hit, bounds.size.y))
                    underside = Mathf.Min(underside, hit.point.y);
            return underside;
        }

        private static void VerifyPreparedPoses(BreakablePlanter planter, PlanterPlacementSurface surface, Bounds footprint, float ceiling, Collider[] furniture)
        {
            for (int i = 0; i < planter.ceramicShards.Length; i++)
            {
                Rigidbody body = planter.ceramicShards[i];
                Transform slot = surface.slots[i];
                Mesh mesh = body.GetComponent<MeshFilter>().sharedMesh;
                foreach (Vector3 vertex in mesh.vertices)
                {
                    Vector3 world = slot.position + slot.rotation * vertex;
                    if (world.x < footprint.min.x || world.x > footprint.max.x || world.z < footprint.min.z || world.z > footprint.max.z || world.y >= ceiling)
                        throw new InvalidOperationException($"Unsafe prepared pose for {body.name} at {surface.name}.");
                }
                if (furniture == null) continue;
                foreach (Collider collider in furniture)
                    if (Physics.ComputePenetration(body.GetComponent<Collider>(), slot.position, slot.rotation,
                        collider, collider.transform.position, collider.transform.rotation, out _, out float depth) && depth > 0.003f)
                        throw new InvalidOperationException($"{body.name} intersects the supplied sofa by {depth:F4}m.");
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        [MenuItem("Tools/Planter Prototype/Capture Prepared Placement Previews")]
        public static void CapturePlacementPreviews()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before previewing prepared poses.");
            var interaction = Object.FindAnyObjectByType<PlanterInteractionController>();
            if (interaction == null) throw new InvalidOperationException("Configure VaseModifying first.");
            Directory.CreateDirectory("Logs/PlanterInteraction");
            var hidden = interaction.planter.GetComponentsInChildren<Renderer>();
            bool[] enabled = hidden.Select(renderer => renderer.enabled).ToArray();
            var previews = new List<GameObject>();
            try
            {
                foreach (Renderer renderer in hidden) renderer.enabled = false;
                foreach (PlanterPlacementSurface surface in interaction.surfaces)
                {
                    foreach (PlanterShardInteractable shard in interaction.shards)
                    {
                        Transform slot = surface.GetSlot(shard);
                        var preview = new GameObject("Placement preview", typeof(MeshFilter), typeof(MeshRenderer));
                        preview.hideFlags = HideFlags.HideAndDontSave;
                        preview.GetComponent<MeshFilter>().sharedMesh = shard.GetComponent<MeshFilter>().sharedMesh;
                        preview.GetComponent<MeshRenderer>().sharedMaterials = shard.GetComponent<MeshRenderer>().sharedMaterials;
                        preview.transform.SetPositionAndRotation(slot.position, slot.rotation);
                        previews.Add(preview);
                    }
                    if (surface.actionName == "Place")
                        Capture("Logs/PlanterInteraction/table-layout.png", new Vector3(1.9f, 2.25f, -1.0f), new Vector3(0f, 1.12f, 0.99f));
                    else
                    {
                        Bounds sofa = CombinedBounds(GameObject.Find("FN_Sofa_Loveseat"));
                        Capture("Logs/PlanterInteraction/sofa-layout.png", new Vector3(sofa.max.x + 1.4f, 0.15f, sofa.center.z), new Vector3(sofa.center.x, 0.10f, sofa.center.z));
                    }
                    foreach (GameObject preview in previews) Object.DestroyImmediate(preview);
                    previews.Clear();
                }
                Capture("Logs/PlanterInteraction/scene-overview.png", new Vector3(2.6f, 2.6f, -4.7f), new Vector3(-1.2f, 0.7f, -0.2f));
            }
            finally
            {
                foreach (GameObject preview in previews) if (preview != null) Object.DestroyImmediate(preview);
                for (int i = 0; i < hidden.Length; i++) hidden[i].enabled = enabled[i];
            }
        }

        private static void Capture(string path, Vector3 position, Vector3 lookAt)
        {
            var cameraObject = new GameObject("Inspection camera", typeof(Camera));
            var camera = cameraObject.GetComponent<Camera>();
            camera.transform.position = position;
            camera.transform.LookAt(lookAt);
            camera.fieldOfView = 55f;
            var target = new RenderTexture(1000, 700, 24);
            var texture = new Texture2D(1000, 700, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1000, 700), 0, 0);
                texture.Apply();
                File.WriteAllBytes(path, texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = null;
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(texture);
                Object.DestroyImmediate(cameraObject);
            }
        }
    }
}
