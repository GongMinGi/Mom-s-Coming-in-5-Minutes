using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace MomsComing.PlanterPrototype.Editor
{
    /// <summary>Bakes the prototype into ordinary editable meshes, materials, a prefab and a scene.</summary>
    public static class PlanterPrototypeBuilder
    {
        public const string ScenePath = "Assets/Scenes/VaseTest.unity";
        private const string AssetRoot = "Assets/PlanterPrototype";
        private const string GeneratedRoot = "VaseTest - Planter Prototype";

        [MenuItem("Tools/Planter Prototype/Rebuild VaseTest")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play mode before rebuilding VaseTest.");
            EnsureFolder(AssetRoot);
            EnsureFolder(AssetRoot + "/Meshes");
            EnsureFolder(AssetRoot + "/Materials");
            EnsureFolder(AssetRoot + "/Prefabs");
            if (SceneManagerPath() != ScenePath)
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            GameObject previous = GameObject.Find(GeneratedRoot);
            if (previous != null) Object.DestroyImmediate(previous);

            var root = new GameObject(GeneratedRoot);
            var room = Child("Room", root.transform);
            Material floor = Mat("Warm oak", new Color(0.56f, 0.38f, 0.23f));
            Material floorLight = Mat("Oak light", new Color(0.62f, 0.44f, 0.28f));
            Material floorDark = Mat("Oak dark", new Color(0.49f, 0.32f, 0.20f));
            Material sage = Mat("Sage plaster", new Color(0.31f, 0.44f, 0.39f));
            Material cream = Mat("Warm plaster", new Color(0.79f, 0.76f, 0.66f));
            Material trim = Mat("Ivory trim", new Color(0.88f, 0.83f, 0.71f));
            Material wood = Mat("Table oak", new Color(0.69f, 0.50f, 0.31f));
            Material woodDark = Mat("Table legs", new Color(0.34f, 0.24f, 0.16f));
            Material clay = Mat("Terracotta outside", new Color(0.66f, 0.245f, 0.125f));
            Material clayInside = Mat("Terracotta broken edges", new Color(0.86f, 0.48f, 0.29f));
            Material soil = Mat("Dark potting soil", new Color(0.18f, 0.105f, 0.060f));
            Material stem = Mat("Plant stems", new Color(0.28f, 0.36f, 0.13f));
            Material leaf = Mat("Plant leaves", new Color(0.22f, 0.43f, 0.16f));
            Material grains = Mat("Soil grains", new Color(0.29f, 0.18f, 0.095f), true);
            PhysicsMaterial ceramicPhysics = PhysicsMat("Ceramic", 0.6f, 0.08f);
            PhysicsMaterial plantPhysics = PhysicsMat("Root ball", 0.78f, 0.025f);

            int ground = LayerMask.NameToLayer("Ground");
            if (ground < 0) throw new InvalidOperationException("The existing Ground layer is required.");
            Cube("Floor - receiving surface", room.transform, new Vector3(0f, -0.10f, 0f), new Vector3(7f, 0.2f, 7f), floor, true, ground);
            for (int i = 0; i < 20; i++)
                Cube($"Oak plank {i + 1:00}", room.transform, new Vector3(-3.32f + i * 0.35f, 0.001f, 0f),
                    new Vector3(0.343f, 0.004f, 7f), i % 3 == 0 ? floorDark : floorLight, false);
            Cube("Back wall", room.transform, new Vector3(0f, 1.5f, 2.65f), new Vector3(7f, 3f, 0.16f), sage);
            Cube("Left wall", room.transform, new Vector3(-3.5f, 1.5f, -0.42f), new Vector3(0.16f, 3f, 6.3f), cream);
            Cube("Back skirting", room.transform, new Vector3(0f, 0.075f, 2.53f), new Vector3(7f, 0.15f, 0.06f), trim, false);
            Cube("Left skirting", room.transform, new Vector3(-3.38f, 0.075f, -0.4f), new Vector3(0.06f, 0.15f, 6.1f), trim, false);
            Cube("Table top", room.transform, new Vector3(0f, 1.02f, 0.99f), new Vector3(1.4f, 0.10f, 0.8f), wood);
            for (int x = -1; x <= 1; x += 2)
            for (int z = -1; z <= 1; z += 2)
                Cube($"Table leg {x} {z}", room.transform, new Vector3(x * 0.57f, 0.48f, 0.99f + z * 0.28f),
                    new Vector3(0.075f, 0.96f, 0.075f), woodDark);
            Cube("Table apron", room.transform, new Vector3(0f, 0.90f, 0.99f), new Vector3(1.22f, 0.16f, 0.63f), woodDark);
            // Simple wall art supplies scale without competing with the falling planter.
            Cube("Picture frame", room.transform, new Vector3(-1.55f, 1.85f, 2.51f), new Vector3(0.72f, 0.92f, 0.06f), woodDark, false);
            Cube("Picture paper", room.transform, new Vector3(-1.55f, 1.85f, 2.472f), new Vector3(0.62f, 0.82f, 0.015f), trim, false);
            Cube("Picture block", room.transform, new Vector3(-1.62f, 1.76f, 2.457f), new Vector3(0.27f, 0.39f, 0.008f), sage, false);

            var assembly = Child("Breakable planter", root.transform);
            var debris = Child("Separated pieces", assembly.transform);
            var spillObject = Child("Soil spill", assembly.transform);
            var spill = spillObject.AddComponent<SoilSpillEffect>();
            spill.grainMesh = MeshAsset("Soil grain", PlanterMeshFactory.CreateGrain());
            spill.moundMesh = MeshAsset("Soil mound", PlanterMeshFactory.CreateSoilMound());
            spill.grainMaterial = grains;
            spill.moundMaterial = soil;
            spill.groundMask = 1 << ground;

            var pot = Child("Planter body", assembly.transform);
            pot.transform.position = new Vector3(0f, 1.075f, 0.72f);
            var breakable = pot.AddComponent<BreakablePlanter>();
            var body = pot.AddComponent<Rigidbody>();
            body.mass = 1.35f;
            body.isKinematic = true;
            body.useGravity = false;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.centerOfMass = new Vector3(0f, 0.25f, 0f);
            var hull = pot.AddComponent<MeshCollider>();
            hull.sharedMesh = MeshAsset("Whole pot collision hull", PlanterMeshFactory.CreatePotHull());
            hull.convex = true;
            hull.contactOffset = 0.003f;
            hull.sharedMaterial = ceramicPhysics;
            var shards = new List<Rigidbody>();
            for (int sector = 0; sector < 8; sector++)
            for (int band = 0; band < 2; band++)
                shards.Add(CreateShard($"Ceramic {sector + 1:00} {(band == 0 ? "body" : "rim")}",
                    pot.transform, PlanterMeshFactory.CreatePotShard(sector, band), clay, clayInside, ceramicPhysics));
            shards.Add(CreateShard("Ceramic base", pot.transform, PlanterMeshFactory.CreatePotBase(), clay, clayInside, ceramicPhysics));

            GameObject loose = MeshObject("Loose soil inside pot", pot.transform,
                MeshAsset("Loose soil volume", PlanterMeshFactory.CreateSoilVolume()), soil);
            var plant = Child("Plant and root ball", pot.transform);
            plant.transform.localPosition = new Vector3(0f, 0.42f, 0f);
            Mesh foliage = Shift(PlanterMeshFactory.CreatePlant(), -Vector3.up * 0.42f);
            MeshObject("Stems and leaves", plant.transform, MeshAsset("Plant foliage", foliage), stem, leaf);
            Mesh roots = Shift(PlanterMeshFactory.CreateRootBall(), -Vector3.up * 0.42f);
            MeshObject("Earth around roots", plant.transform, MeshAsset("Plant root ball", roots), soil);
            var plantBody = plant.AddComponent<Rigidbody>();
            plantBody.mass = 0.34f;
            plantBody.isKinematic = true;
            plantBody.useGravity = false;
            plantBody.angularDamping = 0.7f;
            plantBody.interpolation = RigidbodyInterpolation.Interpolate;
            plantBody.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            plantBody.solverIterations = 10;
            var rootCollider = plant.AddComponent<SphereCollider>();
            rootCollider.radius = 0.157f;
            rootCollider.sharedMaterial = plantPhysics;
            rootCollider.enabled = false;
            var stemCollider = plant.AddComponent<CapsuleCollider>();
            stemCollider.center = new Vector3(0f, 0.29f, 0f);
            stemCollider.height = 0.62f;
            stemCollider.radius = 0.055f;
            stemCollider.sharedMaterial = plantPhysics;
            stemCollider.enabled = false;
            var outlet = Child("Loose earth outlet", plant.transform);
            outlet.transform.localPosition = new Vector3(0.09f, -0.035f, -0.035f);
            breakable.body = body;
            breakable.intactCollider = hull;
            breakable.ceramicShards = shards.ToArray();
            breakable.plantBody = plantBody;
            breakable.looseSoil = loose.transform;
            breakable.outlet = outlet.transform;
            breakable.debrisRoot = debris.transform;
            breakable.spill = spill;
            PrefabUtility.SaveAsPrefabAssetAndConnect(assembly, AssetRoot + "/Prefabs/BreakablePlanter.prefab", InteractionMode.AutomatedAction);

            Camera camera = Camera.main;
            if (camera == null)
            {
                var cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
                camera = cameraObject.GetComponent<Camera>();
                cameraObject.tag = "MainCamera";
            }
            var playerObject = Child("First person observer", root.transform);
            playerObject.layer = LayerMask.NameToLayer("Character");
            playerObject.transform.position = new Vector3(1.22f, 0.025f, -2.55f);
            var character = playerObject.AddComponent<CharacterController>();
            character.height = 1.75f;
            character.radius = 0.22f;
            character.center = Vector3.up * 0.9f;
            character.stepOffset = 0.22f;
            camera.transform.SetParent(playerObject.transform, false);
            camera.transform.localPosition = Vector3.up * 1.64f;
            Vector3 look = new Vector3(0f, 0.92f, 0.45f) - camera.transform.position;
            playerObject.transform.rotation = Quaternion.Euler(0f, Quaternion.LookRotation(look).eulerAngles.y, 0f);
            camera.transform.LookAt(new Vector3(0f, 0.92f, 0.45f));
            camera.fieldOfView = 54f;
            camera.nearClipPlane = 0.025f;
            camera.farClipPlane = 50f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.24f, 0.33f, 0.29f);
            camera.allowHDR = true;
            var controller = root.AddComponent<PlanterDemoController>();
            controller.planter = breakable;
            controller.viewCamera = camera;
            controller.player = character;
            var light = Object.FindFirstObjectByType<Light>();
            if (light == null) light = new GameObject("Directional Light", typeof(Light)).GetComponent<Light>();
            light.type = LightType.Directional;
            light.transform.rotation = Quaternion.Euler(44f, -32f, 0f);
            light.color = new Color(1f, 0.92f, 0.80f);
            light.intensity = 1.65f;
            light.shadows = LightShadows.Soft;
            light.shadowBias = 0.025f;
            light.shadowNormalBias = 0.2f;
            RenderSettings.sun = light;
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.67f, 0.72f, 0.70f);
            RenderSettings.ambientEquatorColor = new Color(0.43f, 0.46f, 0.40f);
            RenderSettings.ambientGroundColor = new Color(0.26f, 0.22f, 0.16f);
            RenderSettings.fog = false;
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
            EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), ScenePath);
            Selection.activeGameObject = pot;
            if (SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.LookAt(new Vector3(0f, 0.8f, 0.4f), Quaternion.Euler(22f, -22f, 0f), 4.5f);
            Debug.Log("[PlanterPrototype] VaseTest built with baked meshes, a reusable prefab, floor, first-person observer and replay controls.");
        }

        [MenuItem("Tools/Planter Prototype/Rebuild and Verify")]
        public static void BuildAndVerify()
        {
            Build();
            PlanterPrototypeValidation.Begin();
        }

        private static string SceneManagerPath() => UnityEngine.SceneManagement.SceneManager.GetActiveScene().path;

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static Material Mat(string name, Color color, bool particle = false)
        {
            string path = AssetRoot + "/Materials/" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(particle ? "Universal Render Pipeline/Particles/Simple Lit" : "Universal Render Pipeline/Lit");
            if (shader == null) throw new InvalidOperationException("Required URP shader was not found.");
            if (material == null)
            {
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.12f);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static PhysicsMaterial PhysicsMat(string name, float friction, float bounce)
        {
            string path = AssetRoot + "/Materials/" + name + ".physicMaterial";
            PhysicsMaterial material = AssetDatabase.LoadAssetAtPath<PhysicsMaterial>(path);
            if (material == null)
            {
                material = new PhysicsMaterial(name);
                AssetDatabase.CreateAsset(material, path);
            }
            material.dynamicFriction = friction;
            material.staticFriction = friction;
            material.bounciness = bounce;
            material.frictionCombine = PhysicsMaterialCombine.Average;
            material.bounceCombine = PhysicsMaterialCombine.Minimum;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Mesh MeshAsset(string name, Mesh generated)
        {
            string path = AssetRoot + "/Meshes/" + name + ".asset";
            generated.name = name;
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing == null)
            {
                AssetDatabase.CreateAsset(generated, path);
                return generated;
            }
            EditorUtility.CopySerialized(generated, existing);
            Object.DestroyImmediate(generated);
            EditorUtility.SetDirty(existing);
            return existing;
        }

        private static Mesh Shift(Mesh mesh, Vector3 offset)
        {
            Vector3[] vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++) vertices[i] += offset;
            mesh.vertices = vertices;
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Rigidbody CreateShard(string name, Transform parent, Mesh mesh,
            Material outside, Material inside, PhysicsMaterial physics)
        {
            Vector3 center = mesh.bounds.center;
            Shift(mesh, -center);
            var shard = MeshObject(name, parent, MeshAsset(name, mesh), outside, inside);
            shard.transform.localPosition = center;
            var rb = shard.AddComponent<Rigidbody>();
            rb.mass = 0.065f;
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.linearDamping = 0.08f;
            rb.angularDamping = 0.24f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.solverIterations = 10;
            rb.sleepThreshold = 0.025f;
            var collider = shard.AddComponent<MeshCollider>();
            collider.sharedMesh = shard.GetComponent<MeshFilter>().sharedMesh;
            collider.convex = true;
            collider.sharedMaterial = physics;
            collider.contactOffset = 0.002f;
            collider.enabled = false;
            return rb;
        }

        private static GameObject MeshObject(string name, Transform parent, Mesh mesh, params Material[] materials)
        {
            var obj = Child(name, parent);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            obj.AddComponent<MeshRenderer>().sharedMaterials = materials;
            return obj;
        }

        private static GameObject Child(string name, Transform parent)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            return obj;
        }

        private static GameObject Cube(string name, Transform parent, Vector3 position, Vector3 scale,
            Material material, bool collide = true, int layer = 0)
        {
            GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obj.name = name;
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;
            obj.transform.localScale = scale;
            obj.layer = layer;
            obj.GetComponent<MeshRenderer>().sharedMaterial = material;
            if (!collide) Object.DestroyImmediate(obj.GetComponent<Collider>());
            return obj;
        }
    }
}
