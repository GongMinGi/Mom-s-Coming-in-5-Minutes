using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace MomsComing.PlanterPrototype.Editor
{
    /// <summary>Wires the repair prototype in the existing room without rebuilding its furniture or planter.</summary>
    public static class PlanterRepairSceneSetup
    {
        public const string ScenePath = "Assets/Scenes/VaseRepairMinigame.unity";
        public const string AssetRoot = "Assets/PlanterPrototype/Repair";

        [MenuItem("Tools/Planter Prototype/Setup VaseRepairMinigame")]
        public static void Build()
        {
            if (EditorApplication.isPlaying)
                throw new InvalidOperationException("Stop Play mode before configuring the repair scene.");
            if (SceneManager.GetActiveScene().path != ScenePath)
            {
                if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            var demo = Object.FindAnyObjectByType<PlanterDemoController>();
            var table = GameObject.Find("Table top");
            var tableSurface = GameObject.Find("Table placement")?.GetComponent<PlanterPlacementSurface>();
            if (!demo || !demo.planter || !demo.viewCamera || !table || !tableSurface)
                throw new InvalidOperationException("The existing room, planter, player, and table placement are required.");
            var tableCollider = table.GetComponent<Collider>();
            if (!tableCollider) throw new InvalidOperationException("Table top needs its physical collider.");

            EnsureFolder(AssetRoot);
            EnsureTextResources();
            TMP_FontAsset font = EnsureKoreanFont();
            int repairLayer = EnsureRepairLayer();
            Bounds bounds = tableCollider.bounds;
            Vector3 baseCenter = new Vector3(bounds.center.x, bounds.max.y + .005f, bounds.center.z);
            var root = GameObject.Find("PlanterRepairRoot") ?? new GameObject("PlanterRepairRoot");
            root.transform.SetParent(null, false);
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            root.transform.localScale = Vector3.one;

            Transform assemblyAnchor = Child(root.transform, "AssemblyAnchor");
            assemblyAnchor.position = baseCenter + Vector3.left * .32f;
            Transform assemblyRoot = Child(assemblyAnchor, "AssemblyRoot");
            Transform guideRoot = Child(assemblyRoot, "GuideRoot");
            Transform snappedRoot = Child(assemblyRoot, "SnappedPiecesRoot");
            Transform pileRoot = Child(root.transform, "PiecePileRoot");
            pileRoot.position = baseCenter + Vector3.right * .32f;
            Transform draggingRoot = Child(root.transform, "DraggingRoot");
            Transform collapseAnchor = Child(root.transform, "CollapseAnchor");
            collapseAnchor.SetPositionAndRotation(assemblyAnchor.position, Quaternion.Euler(0f, 180f, 0f));
            Transform oldPose = root.transform.Find("RepairCameraPos");
            if (oldPose) oldPose.name = "RepairCameraPose";
            Transform cameraPose = Child(root.transform, "RepairCameraPose");
            Vector3 lookAt = baseCenter + Vector3.up * .20f;
            cameraPose.position = lookAt + new Vector3(0f, 1.9f, -.83f);
            cameraPose.rotation = Quaternion.LookRotation(lookAt - cameraPose.position, Vector3.up);

            var repair = Component<PlanterRepairController>(root);
            var camera = Component<PlanterRepairCamera>(root);
            var assembly = Component<PlanterRepairAssembly>(root);
            var input = Component<PlanterRepairInput>(root);
            var visual = Component<PlanterRepairVisual>(root);
            var collapse = Component<PlanterRepairCollapse>(root);
            var view = BuildView(font);
            Material guideMaterial = MaterialAsset("Ghost guide", new Color(.65f, .86f, 1f, .14f), true);

            SetReferences(camera, ("viewCamera", demo.viewCamera), ("repairCameraPose", cameraPose));
            SetFloat(camera, "orthographicSize", .65f);
            SetFloat(camera, "minimumHorizontalSize", .88f);
            SetReferences(assembly, ("assemblyRoot", assemblyRoot), ("guideRoot", guideRoot),
                ("snappedPiecesRoot", snappedRoot), ("piecePileRoot", pileRoot),
                ("draggingRoot", draggingRoot), ("guideMaterial", guideMaterial));
            SetFloat(assembly, "snapDistance", 60f);
            SetReferences(input, ("viewCamera", demo.viewCamera), ("repair", repair),
                ("assembly", assembly), ("visual", visual));
            var inputData = new SerializedObject(input);
            inputData.FindProperty("pieceLayer").intValue = 1 << repairLayer;
            inputData.ApplyModifiedPropertiesWithoutUndo();
            SetReferences(collapse, ("collapseAnchor", collapseAnchor), ("tableCollider", tableCollider));
            SetFloat(collapse, "outwardSpeed", .38f);
            SetFloat(collapse, "slideSpeed", 1.4f);
            SetFloat(collapse, "collapseDuration", 2.4f);
            SetReferences(repair, ("planter", demo.planter), ("player", demo), ("repairCamera", camera),
                ("assembly", assembly), ("collapse", collapse), ("view", view), ("visual", visual));
            tableSurface.allowRepair = true;
            tableSurface.repairController = repair;
            EditorUtility.SetDirty(tableSurface);
            var tableTarget = Component<PlanterPlacementTarget>(table);
            tableTarget.surface = tableSurface;
            tableTarget.allowPlacement = true;
            tableTarget.allowRetrieval = true;
            EditorUtility.SetDirty(tableTarget);
            foreach (var surface in Object.FindObjectsByType<PlanterPlacementSurface>())
            {
                if (surface == tableSurface) continue;
                surface.allowRepair = false;
                surface.repairController = null;
                EditorUtility.SetDirty(surface);
            }

            var gluePickup = BuildGlue(repair, baseCenter + new Vector3(.52f, 0f, .36f));
            if (demo.interaction)
            {
                demo.interaction.gluePickups = new[] { gluePickup };
                EditorUtility.SetDirty(demo.interaction);
            }
            ValidateScene();
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            if (!EditorSceneManager.SaveScene(SceneManager.GetActiveScene(), ScenePath))
                throw new InvalidOperationException("Could not save " + ScenePath);
            Directory.CreateDirectory("Logs/PlanterRepair");
            File.WriteAllText("Logs/PlanterRepair/setup.txt",
                $"scene={ScenePath}\nshards={demo.planter.ShardCount}\nrepairLayer={repairLayer}\n" +
                $"assemblyBase={assemblyAnchor.position}\npileBase={pileRoot.position}\n" +
                $"camera={cameraPose.position}\nfont={AssetDatabase.GetAssetPath(font)}\nvalidation=passed\n");
            File.WriteAllText("Logs/PlanterRepair/setup-validation.json", JsonUtility.ToJson(new SetupReport
            {
                scene = ScenePath, shardCount = demo.planter.ShardCount, gluePickups = 1, pieceLayer = repairLayer,
                requiredReferences = true, tableRetrieval = tableTarget.allowRetrieval, tableRepair = tableSurface.allowRepair,
                assemblyBase = assemblyAnchor.position, pileBase = pileRoot.position, cameraPosition = cameraPose.position,
                font = AssetDatabase.GetAssetPath(font), validation = "passed"
            }, true));
            Debug.Log("[PlanterRepair] Saved the repair scene with wired camera, assembly, Korean UI, glue pickup, and table interaction.");
        }

        [MenuItem("Tools/Planter Prototype/Validate VaseRepairMinigame Wiring")]
        public static void ValidateScene()
        {
            if (SceneManager.GetActiveScene().path != ScenePath)
                throw new InvalidOperationException("Open VaseRepairMinigame to validate its wiring.");
            var repair = Object.FindAnyObjectByType<PlanterRepairController>();
            if (!repair) throw new InvalidOperationException("Repair controller is missing.");
            RequireReferences(repair, "planter", "player", "repairCamera", "assembly", "collapse", "view", "visual");
            RequireReferences(repair.GetComponent<PlanterRepairCamera>(), "viewCamera", "repairCameraPose");
            RequireReferences(repair.GetComponent<PlanterRepairAssembly>(), "assemblyRoot", "guideRoot", "snappedPiecesRoot", "piecePileRoot", "draggingRoot");
            RequireReferences(repair.GetComponent<PlanterRepairInput>(), "viewCamera", "repair", "assembly", "visual");
            RequireReferences(repair.GetComponent<PlanterRepairCollapse>(), "collapseAnchor", "tableCollider");
            RequireReferences(Object.FindAnyObjectByType<PlanterRepairView>(), "repairPanel", "pieceCountText", "resultText");
            if (LayerMask.NameToLayer("RepairPiece") < 0)
                throw new InvalidOperationException("RepairPiece layer is missing.");
            var inputData = new SerializedObject(repair.GetComponent<PlanterRepairInput>());
            if (inputData.FindProperty("pieceLayer").intValue != (1 << LayerMask.NameToLayer("RepairPiece")))
                throw new InvalidOperationException("Repair input must only raycast the RepairPiece layer.");
            var target = GameObject.Find("Table top").GetComponent<PlanterPlacementTarget>();
            if (!target || !target.surface || !target.surface.allowRepair || !target.allowRetrieval || target.surface.repairController != repair)
                throw new InvalidOperationException("Table repair interaction is not connected.");
            var demo = Object.FindAnyObjectByType<PlanterDemoController>();
            if (!demo || !demo.planter || demo.planter.ShardCount != 9 || !demo.interaction)
                throw new InvalidOperationException("The nine-piece planter and its player interaction must be present.");
            for (int i = 0; i < demo.planter.ShardCount; i++)
            {
                var shard = demo.planter.ceramicShards[i].GetComponent<PlanterShardInteractable>();
                if (!shard || shard.planter != demo.planter || shard.shardIndex != i)
                    throw new InvalidOperationException("Planter shard index " + i + " is not connected to its original planter.");
            }
            if (demo.interaction.gluePickups == null || demo.interaction.gluePickups.Length != 1 || !demo.interaction.gluePickups[0])
                throw new InvalidOperationException("The glue pickup must be connected to player interaction.");
            RequireReferences(demo.interaction.gluePickups[0], "repair", "pickupCollider");
        }

        private static PlanterRepairView BuildView(TMP_FontAsset font)
        {
            GameObject canvasObject = GameObject.Find("RepairCanvas");
            if (!canvasObject) canvasObject = new GameObject("RepairCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            var canvas = Component<Canvas>(canvasObject);
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;
            var scaler = Component<CanvasScaler>(canvasObject);
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;
            var view = Component<PlanterRepairView>(canvasObject);
            Transform panel = UiChild(canvasObject.transform, "RepairPanel", Vector2.zero, Vector2.one);
            ImageBar(panel, "Top bar", new Vector2(0f, .88f), Vector2.one, new Color(.04f, .055f, .07f, .86f));
            ImageBar(panel, "Bottom bar", Vector2.zero, new Vector2(1f, .16f), new Color(.04f, .055f, .07f, .86f));
            Text(panel, "LeftTitle", font, "수리할 화분", new Vector2(.08f, .90f), new Vector2(.44f, .96f), 32f);
            Text(panel, "RightTitle", font, "모아 둔 조각", new Vector2(.56f, .90f), new Vector2(.92f, .96f), 32f);
            var count = Text(panel, "PieceCountText", font, "조립한 조각 0 / 0", new Vector2(.04f, .07f), new Vector2(.32f, .14f), 26f);
            var glue = Text(panel, "GlueText", font, "본드 없음", new Vector2(.73f, .07f), new Vector2(.96f, .14f), 26f);
            var instructions = Text(panel, "InstructionsText", font,
                "조각 클릭 · 드래그해서 조립  |  오른쪽 버튼을 누른 채 화분 회전  |  ESC 취소",
                new Vector2(.03f, .015f), new Vector2(.97f, .07f), 23f);
            var result = Text(panel, "ResultText", font, "", new Vector2(.15f, .43f), new Vector2(.85f, .57f), 42f);
            result.color = new Color(1f, .88f, .65f);
            SetReferences(view, ("repairPanel", panel.gameObject), ("pieceCountText", count), ("resultText", result),
                ("instructionsText", instructions), ("glueText", glue));
            panel.gameObject.SetActive(false);
            return view;
        }

        private static PlanterGluePickup BuildGlue(PlanterRepairController repair, Vector3 position)
        {
            GameObject bottle = GameObject.Find("Repair glue") ?? new GameObject("Repair glue");
            bottle.transform.SetPositionAndRotation(position, Quaternion.identity);
            bottle.transform.localScale = Vector3.one;
            var collider = Component<BoxCollider>(bottle);
            collider.center = new Vector3(0f, .13f, 0f);
            collider.size = new Vector3(.14f, .26f, .14f);
            var body = PrimitiveChild(bottle.transform, "Glue bottle", PrimitiveType.Cylinder,
                new Vector3(0f, .1f, 0f), new Vector3(.11f, .10f, .11f));
            body.GetComponent<Renderer>().sharedMaterial = MaterialAsset("Glue ivory", new Color(.91f, .94f, .91f));
            var cap = PrimitiveChild(bottle.transform, "Glue cap", PrimitiveType.Cylinder,
                new Vector3(0f, .23f, 0f), new Vector3(.06f, .03f, .06f));
            cap.GetComponent<Renderer>().sharedMaterial = MaterialAsset("Glue blue", new Color(.08f, .34f, .63f));
            var label = PrimitiveChild(bottle.transform, "Glue label", PrimitiveType.Cube,
                new Vector3(0f, .11f, -.055f), new Vector3(.09f, .07f, .006f));
            label.GetComponent<Renderer>().sharedMaterial = MaterialAsset("Glue label", new Color(.93f, .65f, .16f));
            var pickup = Component<PlanterGluePickup>(bottle);
            pickup.repair = repair;
            pickup.pickupCollider = collider;
            pickup.bottleRenderers = bottle.GetComponentsInChildren<Renderer>();
            EditorUtility.SetDirty(pickup);
            return pickup;
        }

        private static TMP_FontAsset EnsureKoreanFont()
        {
            string path = AssetRoot + "/Repair Korean SDF.asset";
            var existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(path);
            if (existing) return existing;
            var font = TMP_FontAsset.CreateFontAsset("Malgun Gothic", "Regular", 48);
            if (!font) font = TMP_FontAsset.CreateFontAsset("Apple SD Gothic Neo", "Regular", 48);
            if (!font) throw new InvalidOperationException("A Korean system font is required to generate the repair UI font.");
            string characters = new string(Enumerable.Range(32, 95).Select(c => (char)c).ToArray()) +
                "수리할 화분 모아 둔 조각 립한 전체 부족하다 본드가 없다 완료 보유 없음 있음" +
                "클릭 드래그해서 오른쪽 버튼을 누른 채 회전 취소 맞출 위치 선택 정답 남은 개" +
                "조립 중 모은 윤곽으로 왼쪽 마우스 ESC 취소 좌우 픽업 테이블 부족 · / …!";
            if (!font.TryAddCharacters(characters, out string missing))
                throw new InvalidOperationException("The generated Korean font is missing: " + missing);
            font.name = "Repair Korean SDF";
            font.atlasPopulationMode = AtlasPopulationMode.Static;
            AssetDatabase.CreateAsset(font, path);
            font.material.name = "Repair Korean SDF Material";
            AssetDatabase.AddObjectToAsset(font.material, font);
            foreach (Texture2D atlas in font.atlasTextures)
            {
                atlas.name = "Repair Korean SDF Atlas";
                AssetDatabase.AddObjectToAsset(atlas, font);
            }
            EditorUtility.SetDirty(font);
            return font;
        }

        private static void EnsureTextResources()
        {
            if (Resources.Load<TMP_Settings>("TMP Settings") && Shader.Find("TextMeshPro/Mobile/Distance Field")) return;
            UnityEditor.PackageManager.PackageInfo package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(TMP_Text).Assembly);
            string path = Path.Combine(package.resolvedPath, "Package Resources", "TMP Essential Resources.unitypackage");
            if (!File.Exists(path)) throw new FileNotFoundException("TextMesh Pro essential resources are missing.", path);
            AssetDatabase.ImportPackage(path, false);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            if (!Resources.Load<TMP_Settings>("TMP Settings") || !Shader.Find("TextMeshPro/Mobile/Distance Field"))
                throw new InvalidOperationException("TextMesh Pro essentials were imported. Run the repair setup again after import completes.");
        }

        private static int EnsureRepairLayer()
        {
            int layer = LayerMask.NameToLayer("RepairPiece");
            if (layer < 0)
            {
                var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
                var layers = tags.FindProperty("layers");
                for (int i = 8; i < layers.arraySize; i++)
                {
                    if (!string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue)) continue;
                    layers.GetArrayElementAtIndex(i).stringValue = "RepairPiece";
                    layer = i;
                    break;
                }
                if (layer < 0) throw new InvalidOperationException("No free user layer is available for repair pieces.");
                tags.ApplyModifiedPropertiesWithoutUndo();
            }
            for (int other = 0; other < 32; other++) Physics.IgnoreLayerCollision(layer, other, true);
            return layer;
        }

        private static Material MaterialAsset(string name, Color color, bool transparent = false)
        {
            string path = AssetRoot + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
                if (!shader) throw new InvalidOperationException("URP Unlit shader is required.");
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", transparent ? 1f : 0f);
            material.SetFloat("_ZWrite", transparent ? 0f : 1f);
            material.SetFloat("_SrcBlend", (float)(transparent ? BlendMode.SrcAlpha : BlendMode.One));
            material.SetFloat("_DstBlend", (float)(transparent ? BlendMode.OneMinusSrcAlpha : BlendMode.Zero));
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.renderQueue = (int)(transparent ? RenderQueue.Transparent : RenderQueue.Geometry);
            material.SetOverrideTag("RenderType", transparent ? "Transparent" : "Opaque");
            if (transparent) material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            else material.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Transform Child(Transform parent, string name)
        {
            Transform result = parent.Find(name);
            if (!result) result = parent.root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);
            if (!result) result = new GameObject(name).transform;
            result.SetParent(parent, false);
            result.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            result.localScale = Vector3.one;
            return result;
        }

        private static Transform UiChild(Transform parent, string name, Vector2 minimum, Vector2 maximum)
        {
            Transform child = parent.Find(name);
            if (!child) child = new GameObject(name, typeof(RectTransform)).transform;
            child.SetParent(parent, false);
            var rect = (RectTransform)child;
            rect.anchorMin = minimum;
            rect.anchorMax = maximum;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            rect.localScale = Vector3.one;
            return child;
        }

        private static void ImageBar(Transform parent, string name, Vector2 min, Vector2 max, Color color)
        {
            var image = Component<Image>(UiChild(parent, name, min, max).gameObject);
            image.color = color;
            image.raycastTarget = false;
        }

        private static TextMeshProUGUI Text(Transform parent, string name, TMP_FontAsset font, string value, Vector2 min, Vector2 max, float size)
        {
            var text = Component<TextMeshProUGUI>(UiChild(parent, name, min, max).gameObject);
            text.font = font;
            text.fontSize = size;
            text.text = value;
            text.alignment = TextAlignmentOptions.Center;
            text.color = new Color(.91f, .95f, .97f);
            text.raycastTarget = false;
            return text;
        }

        private static GameObject PrimitiveChild(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale)
        {
            Transform child = parent.Find(name);
            if (!child)
            {
                var created = GameObject.CreatePrimitive(type);
                created.name = name;
                child = created.transform;
            }
            child.SetParent(parent, false);
            child.localPosition = position;
            child.localRotation = Quaternion.identity;
            child.localScale = scale;
            foreach (Collider collider in child.GetComponents<Collider>()) Object.DestroyImmediate(collider);
            return child.gameObject;
        }

        private static T Component<T>(GameObject target) where T : Component
        {
            var result = target.GetComponent<T>();
            return result ? result : target.AddComponent<T>();
        }

        private static void SetReferences(Object target, params (string name, Object value)[] references)
        {
            var data = new SerializedObject(target);
            foreach (var reference in references)
            {
                var property = data.FindProperty(reference.name);
                if (property != null) property.objectReferenceValue = reference.value;
            }
            data.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(target);
        }

        private static void SetFloat(Object target, string name, float value)
        {
            var data = new SerializedObject(target);
            var property = data.FindProperty(name);
            if (property == null) return;
            property.floatValue = value;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void RequireReferences(Object target, params string[] names)
        {
            if (!target) throw new InvalidOperationException("A repair scene component is missing.");
            var data = new SerializedObject(target);
            foreach (string name in names)
            {
                var property = data.FindProperty(name);
                if (property == null || !property.objectReferenceValue)
                    throw new InvalidOperationException(target.GetType().Name + "." + name + " is not connected.");
            }
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
            AssetDatabase.CreateFolder(Path.GetDirectoryName(path).Replace('\\', '/'), Path.GetFileName(path));
        }

        [Serializable]
        private sealed class SetupReport
        {
            public string scene, font, validation;
            public int shardCount, gluePickups, pieceLayer;
            public bool requiredReferences, tableRetrieval, tableRepair;
            public Vector3 assemblyBase, pileBase, cameraPosition;
        }
    }
}
