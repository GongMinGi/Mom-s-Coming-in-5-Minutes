using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;
using Phase = MomsComing.PlanterPrototype.PlanterCountdown.Phase;

namespace MomsComing.PlanterPrototype.Editor
{
    /// <summary>Exercises the same raycast and interaction path used by E, in a real Play-mode scene.</summary>
    [InitializeOnLoad]
    public static class PlanterInteractionValidation
    {
        private const string Key = "PlanterInteraction.Verify";
        private static readonly string Output = Path.GetFullPath("Logs/PlanterInteraction");
        private static readonly Vector3[] Directions =
        {
            Vector3.up, Vector3.forward, Vector3.back, Vector3.right, Vector3.left,
            new Vector3(1f, 1f, 1f).normalized, new Vector3(-1f, 1f, 1f).normalized,
            new Vector3(1f, 1f, -1f).normalized, new Vector3(-1f, 1f, -1f).normalized,
            Vector3.down
        };

        static PlanterInteractionValidation()
        {
            EditorApplication.update += Tick;
        }

        [MenuItem("Tools/Planter Prototype/Build and Verify Interaction Scene")]
        public static void BuildAndVerify()
        {
            PlanterInteractionSceneBuilder.Build();
            Begin();
        }

        [MenuItem("Tools/Planter Prototype/Verify Interaction Play Mode")]
        public static void Begin()
        {
            if (EditorApplication.isPlaying)
                throw new InvalidOperationException("Stop Play mode before starting interaction validation.");
            if (Application.isBatchMode)
            {
                string[] args = Environment.GetCommandLineArgs();
                int index = Array.IndexOf(args, "-planterScene");
                EditorSceneManager.OpenScene(index >= 0 && index + 1 < args.Length
                    ? args[index + 1] : "Assets/Scenes/VaseModifying_Countdown.unity");
            }
            Directory.CreateDirectory(Output);
            File.Delete(Path.Combine(Output, "failure.txt"));
            File.Delete(Path.Combine(Output, "validation.json"));
            SessionState.SetBool(Key, true);
            SessionState.SetInt(Key + ".Stage", 0);
            SessionState.SetInt(Key + ".Checks", 0);
            SessionState.SetFloat(Key + ".Start", (float)EditorApplication.timeSinceStartup);
            EditorApplication.isPlaying = true;
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(Key, false)) return;
            try
            {
                RequireTimeout();
                if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
                var interaction = Object.FindAnyObjectByType<PlanterInteractionController>();
                if (interaction == null)
                {
                    if (Time.time > 0.4f) throw new InvalidOperationException("Configure VaseModifying interactions before validating.");
                    return;
                }
                BreakablePlanter planter = interaction.planter;
                var demo = interaction.GetComponent<PlanterDemoController>();
                PlanterCountdown clock = demo.countdown;
                int stage = SessionState.GetInt(Key + ".Stage", 0);
                if (stage == 0 && Time.time > 0.4f)
                {
                    CheckInitialScene(interaction);
                    Require(clock.Current == Phase.Waiting, "No countdown before impact.");
                    CheckClock();
                    planter.Release();
                    SessionState.SetInt(Key + ".Stage", 1);
                }
                else if (stage == 1 && planter.IsBroken && !demo.enableCountdown)
                {
                    Require(!interaction.IntroActive && clock.Current == Phase.Waiting,
                        "Original scenes keep controls available after impact without a countdown.");
                    SessionState.SetInt(Key + ".Stage", 5);
                }
                else if (stage == 1 && clock.Current == Phase.Reaction && clock.Progress > 0.25f)
                {
                    Require(planter.IsBroken && interaction.IntroActive, "Only impact starts the intro and locks interaction.");
                    CaptureHud("03-reaction.png");
                    SessionState.SetInt(Key + ".Stage", 2);
                }
                else if (stage == 2 && clock.Current == Phase.Message && clock.Progress > 0.25f)
                {
                    Require(interaction.IntroActive && clock.Remaining == 300, "Reading the message costs no play time.");
                    CaptureHud("04-message.png");
                    SessionState.SetInt(Key + ".Stage", 3);
                }
                else if (stage == 3 && clock.Current == Phase.Reveal && clock.Progress > 0.55f)
                {
                    CaptureHud("05-reveal.png");
                    SessionState.SetInt(Key + ".Stage", 4);
                }
                else if (stage == 4 && clock.Current == Phase.Playing)
                {
                    Require(!interaction.IntroActive && clock.Remaining == 300, "Docking restores controls at 05:00.");
                    CaptureHud("06-timer.png");
                    demo.SetSlowMotion(true);
                    SessionState.SetFloat(Key + ".Docked", Time.realtimeSinceStartup);
                    SessionState.SetInt(Key + ".Stage", 5);
                }
                else if (stage == 5 && (demo.enableCountdown
                    ? Time.realtimeSinceStartup - SessionState.GetFloat(Key + ".Docked", 0f) > 10.1f
                    : Time.time - planter.BrokenAt > 3f))
                {
                    if (demo.enableCountdown)
                    {
                        Require(clock.Remaining == 290, "Ten real seconds in slow motion leave 04:50.");
                        demo.SetSlowMotion(false);
                        clock.Tick(Time.realtimeSinceStartupAsDouble + 300);
                        Require(clock.Remaining == 0 && !interaction.IntroActive, "Zero leaves interaction enabled.");
                    }
                    else Require(!interaction.IntroActive && clock.Current == Phase.Waiting, "No delayed intro in originals.");
                    CheckFracture(interaction);
                    ExerciseInteraction(interaction);
                    demo.ResetPlanter();
                    CheckReset(interaction);
                    Require(clock.Current == Phase.Waiting, "Reset clears the expired clock.");
                    planter.Release();
                    SessionState.SetInt(Key + ".Stage", 6);
                }
                else if (stage == 6 && (demo.enableCountdown ? clock.Current == Phase.Message :
                    planter.IsBroken && Time.time - planter.BrokenAt > 0.3f))
                {
                    Require(planter.ShardCount == 9, "A second impact still creates all nine pieces.");
                    demo.ResetPlanter();
                    Require(clock.Current == Phase.Waiting && !interaction.IntroActive, "Reset cancels the message and input lock.");
                    CheckReset(interaction);
                    SessionState.SetFloat(Key + ".ResetAt", Time.time);
                    SessionState.SetInt(Key + ".Stage", 7);
                }
                else if (stage == 7 && Time.time - SessionState.GetFloat(Key + ".ResetAt", 0f) > 0.5f)
                {
                    Require(clock.Current == Phase.Waiting, "No delayed UI after reset.");
                    Require(planter.spill.MoundCount == 0 && planter.spill.ActiveParticleCount == 0,
                        "Reset cancels pending soil deposits.");
                    File.WriteAllText(Path.Combine(Output, "validation.json"), JsonUtility.ToJson(new Report
                    {
                        passed = true,
                        scene = interaction.gameObject.scene.name,
                        unityVersion = Application.unityVersion,
                        ceramicPieces = planter.ShardCount,
                        checks = SessionState.GetInt(Key + ".Checks", 0),
                        originalSeventeenPieceAssetsPreserved = true,
                        tablePlaceAndRetrieve = true,
                        sofaHideAndRetrieve = true,
                        rangeAndOcclusion = true,
                        slotReuse = true,
                        heldAndPlacedReset = true,
                        impactReplay = true,
                        realtimeCountdown = demo.enableCountdown
                    }, true));
                    Debug.Log($"[PlanterInteraction] PASS: {interaction.gameObject.scene.name}, countdown={demo.enableCountdown}");
                    Finish(0);
                }
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                File.WriteAllText(Path.Combine(Output, "failure.txt"), exception.ToString());
                Finish(1);
            }
        }

        private static void CaptureHud(string filename)
        {
            if (!Application.isBatchMode && SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null)
                ScreenCapture.CaptureScreenshot(Path.Combine(Output, filename));
        }

        private static void CheckClock()
        {
            var timer = new PlanterCountdown();
            timer.SkipIntro(99);
            Require(timer.Current == Phase.Waiting, "Skip before impact cannot start a round.");
            foreach (double elapsed in new[] { 0.5, 3.0, 6.5, 7.5 })
            {
                timer.Reset();
                timer.Tick(0);
                timer.Tick(elapsed);
                Require(timer.InIntro, "Skip test starts inside the intro.");
                timer.SkipIntro(elapsed);
                Require(timer.Current == Phase.Playing && timer.Progress == 1f && timer.Remaining == 300,
                    "Skipping any intro phase docks the timer at 05:00.");
                timer.Tick(elapsed + 1);
                timer.SkipIntro(elapsed + 1);
                timer.Tick(elapsed + 2);
                Require(timer.Remaining == 298, "Repeated skip cannot restart the active timer.");
            }
            timer.Reset();
            timer.Tick(100);
            timer.Tick(102.2);
            Require(timer.Current == Phase.Reaction, "The reaction lasts 2.25 seconds.");
            timer.Tick(105.9);
            Require(timer.Current == Phase.Message, "The message is visible until six seconds.");
            timer.Tick(107.1);
            Require(timer.Current == Phase.Reveal, "The central timer stays until 7.2 seconds.");
            timer.Tick(108.09);
            Require(timer.Current == Phase.Docking && timer.InIntro, "The moving timer still blocks input.");
            const double playable = 108.125;
            timer.Tick(playable);
            Require(timer.Current == Phase.Playing && timer.Remaining == 300, "The first playable frame has 300 seconds.");
            foreach (int elapsed in new[] { 1, 60, 299, 300, 360 })
            {
                timer.Tick(playable + elapsed);
                Require(timer.Remaining == Math.Max(0, 300 - elapsed) && !timer.InIntro,
                    "Real-time remaining seconds at t=" + elapsed);
            }
            timer.Reset();
            timer.Tick(500);
            Require(timer.Current == Phase.Reaction && timer.Remaining == 300, "Replay starts with a new reaction and clock.");
        }

        private static void CheckInitialScene(PlanterInteractionController interaction)
        {
            string scene = interaction.gameObject.scene.path;
            bool copy = scene == "Assets/Scenes/VaseModifying_Countdown.unity" ||
                        scene == "Assets/Scenes/VaseRepairMinigame_Countdown.unity";
            Require(copy || scene == PlanterInteractionSceneBuilder.ScenePath || scene == PlanterRepairSceneSetup.ScenePath,
                "Validation runs in an original planter interaction scene or its countdown copy.");
            Require(interaction.planter != null && interaction.planter.ShardCount == 9, "Configured planter contains nine physical ceramic shards.");
            Require(interaction.shards.Length == 9, "All nine pieces are registered for interaction.");
            Require(interaction.HeldShard == null && !interaction.planter.IsBroken, "Initial pot is assembled and hands are empty.");
            var original = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/PlanterPrototype/Prefabs/BreakablePlanter.prefab");
            Require(original != null && original.GetComponentInChildren<BreakablePlanter>(true).ShardCount == 17,
                "Original shared seventeen-piece prefab remains intact.");
            var demo = Object.FindAnyObjectByType<PlanterDemoController>();
            Require(demo != null && demo.firstPersonInteractionMode && demo.enableCountdown == copy,
                "Only countdown scene copies enable the intro.");
            Require(interaction.surfaces.Length == 2, "Only the designated sofa and table are placement surfaces.");
            foreach (PlanterPlacementSurface surface in interaction.surfaces)
                Require(surface.Capacity == 9 && surface.OccupiedCount == 0, "Each furniture item can accept all nine pieces.");
        }

        private static void CheckFracture(PlanterInteractionController interaction)
        {
            Require(interaction.planter.IsReleased && interaction.planter.IsBroken, "A physical release and impact break the pot.");
            Require(!interaction.planter.plantBody.isKinematic, "Plant remains a separate simulated object.");
            foreach (PlanterShardInteractable shard in interaction.shards)
            {
                Require(shard.Body != null && !shard.Body.isKinematic, "Each ceramic shard becomes an independent dynamic body.");
                float bottom = float.PositiveInfinity;
                ForEachVertex(shard, point => bottom = Mathf.Min(bottom, point.y));
                Require(bottom > -0.035f, shard.name + " has not fallen through the floor.");
            }
        }

        private static void ExerciseInteraction(PlanterInteractionController interaction)
        {
            PlanterPlacementSurface table = null;
            PlanterPlacementSurface sofa = null;
            foreach (PlanterPlacementSurface surface in interaction.surfaces)
            {
                if (string.Equals(surface.actionName, "Hide", StringComparison.OrdinalIgnoreCase)) sofa = surface;
                else if (string.Equals(surface.actionName, "Place", StringComparison.OrdinalIgnoreCase)) table = surface;
            }
            Require(table != null && sofa != null, "Furniture actions are Hide and Place.");

            // Once the actual fall has been checked, isolate free pieces for deterministic aiming tests.
            for (int i = 0; i < interaction.shards.Length; i++)
            {
                Rigidbody body = interaction.shards[i].Body;
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
                body.isKinematic = true;
                body.useGravity = false;
                body.position = new Vector3(20f + i, 2f, -4f);
            }
            Physics.SyncTransforms();

            PlanterShardInteractable probe = interaction.shards[0];
            probe.Body.position = new Vector3(20f, 2f, 0f);
            probe.Body.rotation = Quaternion.identity;
            Physics.SyncTransforms();
            Ray pickupRay = FindShardRay(interaction, probe);
            Vector3 center = probe.Body.GetComponent<Collider>().bounds.center;
            var farRay = new Ray(center + Vector3.forward * (interaction.interactionDistance + 1f), Vector3.back);
            interaction.ResolveFocus(farRay);
            Require(interaction.FocusedShard == null && !interaction.TryInteract(farRay), "Pieces beyond interaction distance cannot be picked up.");

            GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.name = "Interaction validation occluder";
            blocker.transform.position = pickupRay.origin + pickupRay.direction * 0.4f;
            blocker.transform.rotation = Quaternion.LookRotation(pickupRay.direction);
            blocker.transform.localScale = new Vector3(0.8f, 0.8f, 0.15f);
            Physics.SyncTransforms();
            interaction.ResolveFocus(pickupRay);
            Require(interaction.FocusedShard == null && !interaction.TryInteract(pickupRay), "An opaque physical blocker prevents pickup through it.");
            Object.DestroyImmediate(blocker);
            Physics.SyncTransforms();

            for (int i = 0; i < interaction.shards.Length; i++)
            {
                PlanterShardInteractable shard = interaction.shards[i];
                shard.Body.position = new Vector3(20f, 2f, 0f);
                shard.Body.rotation = Quaternion.identity;
                Physics.SyncTransforms();
                Pick(interaction, shard);
                Require(!interaction.TryInteract(new Ray(new Vector3(20f, 4f, 0f), Vector3.up)) && interaction.HeldShard == shard,
                    "Aiming at empty space keeps the piece held rather than dropping it.");
                Place(interaction, table);
                Require(table.GetOccupant(shard.shardIndex) == shard, "Table records each shard in its prepared pose.");
            }
            Require(table.OccupiedCount == 9 && sofa.OccupiedCount == 0, "Table accepts every piece without losing previous pieces.");
            CheckPlacementGeometry(interaction, table, false);
            Capture(interaction.viewCamera, "01-table.png");

            PlanterShardInteractable middle = interaction.shards[4];
            Pick(interaction, middle);
            Require(table.OccupiedCount == 8 && table.GetOccupant(middle.shardIndex) == null, "Re-picking a middle slot frees that slot.");
            Place(interaction, table);
            Require(table.OccupiedCount == 9 && table.GetOccupant(middle.shardIndex) == middle, "A freed slot can be used again.");

            foreach (PlanterShardInteractable shard in interaction.shards)
            {
                Pick(interaction, shard);
                Place(interaction, sofa);
                Require(sofa.GetOccupant(shard.shardIndex) == shard, "Sofa records every hidden piece in its prepared pose.");
            }
            Require(table.OccupiedCount == 0 && sofa.OccupiedCount == 9, "All pieces can transfer from table to sofa.");
            CheckPlacementGeometry(interaction, sofa, true);
            Capture(interaction.viewCamera, "02-sofa.png");

            var seen = new bool[9];
            for (int i = 0; i < interaction.shards.Length; i++)
            {
                Ray retrievalRay = FindSurfaceRay(interaction, sofa, true);
                PlanterShardInteractable selected = interaction.FocusedShard;
                Require(selected != null && selected.PlacedSurface == sofa && !seen[selected.shardIndex],
                    "The sofa access region selects an existing, distinct hidden piece.");
                seen[selected.shardIndex] = true;
                SetCamera(interaction, retrievalRay);
                Require(interaction.TryInteract(retrievalRay) && interaction.HeldShard == selected, "E can retrieve a piece hidden under the sofa.");
                Require(sofa.GetOccupant(selected.shardIndex) == null, "Sofa retrieval frees its slot.");
                Place(interaction, table);
            }
            Require(sofa.OccupiedCount == 0 && table.OccupiedCount == 9, "Every hidden piece remains retrievable and transferable.");
            Pick(interaction, interaction.shards[3]);
            Require(interaction.HeldShard != null && table.OccupiedCount == 8, "Reset test starts while a piece is held and other slots remain occupied.");
        }

        private static void Pick(PlanterInteractionController interaction, PlanterShardInteractable shard)
        {
            Ray ray = FindShardRay(interaction, shard);
            SetCamera(interaction, ray);
            Require(interaction.TryInteract(ray) && interaction.HeldShard == shard, "Aimed piece can be picked up: " + shard.name);
            Require(shard.IsHeld && shard.Body.isKinematic && !shard.Body.useGravity, "Held pieces remain stable near the camera.");
            CheckShadows(shard, false);
            foreach (Collider collider in shard.Body.GetComponents<Collider>())
                Require(!collider.enabled, "Held piece cannot obstruct the interaction ray or push the player.");
        }

        private static void Place(PlanterInteractionController interaction, PlanterPlacementSurface surface)
        {
            PlanterShardInteractable shard = interaction.HeldShard;
            Require(shard != null, "A piece is held before placing.");
            Ray ray = FindSurfaceRay(interaction, surface, false);
            SetCamera(interaction, ray);
            Require(interaction.TryInteract(ray) && interaction.HeldShard == null, "Aimed furniture accepts the held piece: " + surface.actionName);
            Require(shard.PlacedSurface == surface && !shard.IsHeld && shard.Body.isKinematic && !shard.Body.useGravity,
                "Placed pieces are fixed in position and remain available for retrieval.");
            CheckShadows(shard, true);
            Require(Vector3.Distance(shard.transform.lossyScale, shard.OriginalWorldScale) < 0.001f,
                "Placing restores the physical shard size.");
        }

        private static void CheckShadows(PlanterShardInteractable shard, bool inWorld)
        {
            foreach (var mesh in shard.GetComponentsInChildren<MeshRenderer>(true))
                Require((mesh.shadowCastingMode != ShadowCastingMode.Off) == inWorld && mesh.receiveShadows == inWorld,
                    "Only world pieces cast and receive shadows.");
        }

        private static Ray FindShardRay(PlanterInteractionController interaction, PlanterShardInteractable shard)
        {
            Physics.SyncTransforms();
            Vector3 center = shard.Body.GetComponent<Collider>().bounds.center;
            foreach (Vector3 direction in Directions)
            {
                var ray = new Ray(center + direction * 1f, -direction);
                interaction.ResolveFocus(ray);
                if (interaction.FocusedShard == shard) return ray;
            }
            throw new Exception("[PlanterInteraction] No unobstructed pickup ray reaches " + shard.name);
        }

        private static Ray FindSurfaceRay(PlanterInteractionController interaction, PlanterPlacementSurface surface, bool retrieve)
        {
            Physics.SyncTransforms();
            foreach (var target in Object.FindObjectsByType<PlanterPlacementTarget>())
            {
                if (target.surface != surface || (retrieve ? !target.allowRetrieval : !target.allowPlacement)) continue;
                Collider collider = target.GetComponent<Collider>();
                if (collider == null || !collider.enabled) continue;
                Bounds bounds = collider.bounds;
                for (int x = -1; x <= 1; x++)
                for (int z = -1; z <= 1; z++)
                {
                    Vector3 point = bounds.center + new Vector3(bounds.extents.x * x * 0.7f, 0f, bounds.extents.z * z * 0.7f);
                    foreach (Vector3 direction in Directions)
                    {
                        var ray = new Ray(point + direction * 1.25f, -direction);
                        interaction.ResolveFocus(ray);
                        if (retrieve ? interaction.FocusedShard != null && interaction.FocusedShard.PlacedSurface == surface
                                     : interaction.FocusedSurface == surface)
                            return ray;
                    }
                }
            }
            throw new Exception("[PlanterInteraction] No unobstructed " + (retrieve ? "retrieval" : "placement") + " ray reaches " + surface.name);
        }

        private static void CheckPlacementGeometry(PlanterInteractionController interaction, PlanterPlacementSurface surface, bool hidden)
        {
            Collider table = GameObject.Find("Table top").GetComponent<Collider>();
            Collider floor = GameObject.Find("Floor - receiving surface").GetComponent<Collider>();
            Bounds footprint = table.bounds;
            float supportY = table.bounds.max.y;
            if (hidden)
            {
                GameObject sofa = GameObject.Find("FN_Sofa_Loveseat");
                Require(sofa != null, "The supplied FN_Sofa_Loveseat is used for hiding.");
                Renderer[] renderers = sofa.GetComponentsInChildren<Renderer>();
                Require(renderers.Length > 0, "Sofa has visible geometry.");
                footprint = renderers[0].bounds;
                foreach (Renderer renderer in renderers) footprint.Encapsulate(renderer.bounds);
                supportY = floor.bounds.max.y;
            }
            foreach (PlanterShardInteractable shard in interaction.shards)
            {
                Require(shard.PlacedSurface == surface, "Geometry check includes all nine placed pieces.");
                float bottom = float.PositiveInfinity;
                ForEachVertex(shard, point =>
                {
                    bottom = Mathf.Min(bottom, point.y);
                    Require(point.y >= supportY - 0.008f, shard.name + " remains above its support surface.");
                    Require(point.x >= footprint.min.x - 0.005f && point.x <= footprint.max.x + 0.005f &&
                            point.z >= footprint.min.z - 0.005f && point.z <= footprint.max.z + 0.005f,
                        shard.name + " stays inside the furniture footprint.");
                });
                Require(bottom <= supportY + 0.04f, shard.name + " rests close to the support rather than floating.");
            }
        }

        private static void CheckReset(PlanterInteractionController interaction)
        {
            BreakablePlanter planter = interaction.planter;
            Require(interaction.HeldShard == null && !planter.IsBroken && !planter.IsReleased && planter.intactCollider.enabled,
                "Reset empties hands and restores the intact pot.");
            foreach (PlanterPlacementSurface surface in interaction.surfaces)
                Require(surface.OccupiedCount == 0, "Reset releases every furniture slot.");
            foreach (PlanterShardInteractable shard in interaction.shards)
            {
                Require(!shard.IsHeld && shard.PlacedSurface == null && shard.transform.IsChildOf(planter.transform),
                    "Reset restores shard ownership and original parent.");
                CheckShadows(shard, true);
                Require(Vector3.Distance(shard.transform.lossyScale, shard.OriginalWorldScale) < 0.001f,
                    "Reset restores the original shard size.");
                foreach (Collider collider in shard.Body.GetComponents<Collider>())
                    Require(!collider.enabled, "Assembled shard colliders are disabled after reset.");
            }
        }

        private static void ForEachVertex(PlanterShardInteractable shard, Action<Vector3> action)
        {
            MeshFilter filter = shard.GetComponent<MeshFilter>();
            foreach (Vector3 vertex in filter.sharedMesh.vertices) action(filter.transform.TransformPoint(vertex));
        }

        private static void SetCamera(PlanterInteractionController interaction, Ray ray)
        {
            interaction.viewCamera.transform.SetPositionAndRotation(ray.origin, Quaternion.LookRotation(ray.direction));
            Physics.SyncTransforms();
        }

        private static void Capture(Camera camera, string filename)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            var target = new RenderTexture(960, 720, 24);
            var texture = new Texture2D(960, 720, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 960, 720), 0, 0);
                texture.Apply();
                File.WriteAllBytes(Path.Combine(Output, filename), texture.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = previousTarget;
                RenderTexture.active = previous;
                target.Release();
                Object.DestroyImmediate(target);
                Object.DestroyImmediate(texture);
            }
        }

        private static void RequireTimeout()
        {
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Key + ".Start", 0f) > 120f)
                throw new Exception("[PlanterInteraction] Timed out while entering Play mode, waiting for impact, or replaying.");
        }

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("[PlanterInteraction] FAIL: " + message);
            SessionState.SetInt(Key + ".Checks", SessionState.GetInt(Key + ".Checks", 0) + 1);
        }

        private static void Finish(int exitCode)
        {
            SessionState.SetBool(Key, false);
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode)
                EditorApplication.delayCall += () => EditorApplication.Exit(exitCode);
        }

        [Serializable]
        private class Report
        {
            public bool passed;
            public string scene;
            public string unityVersion;
            public int ceramicPieces;
            public int checks;
            public bool originalSeventeenPieceAssetsPreserved;
            public bool tablePlaceAndRetrieve;
            public bool sofaHideAndRetrieve;
            public bool rangeAndOcclusion;
            public bool slotReuse;
            public bool heldAndPlacedReset;
            public bool impactReplay;
            public bool realtimeCountdown;
        }
    }
}
