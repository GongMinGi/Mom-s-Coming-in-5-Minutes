using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MomsComing.PlanterPrototype.Editor
{
    /// <summary>Real Play-mode smoke check, callable from the Unity command line.</summary>
    [InitializeOnLoad]
    public static class PlanterPrototypeValidation
    {
        private const string ActiveKey = "PlanterPrototype.Verify";
        private const string StageKey = "PlanterPrototype.Stage";
        private const string StartKey = "PlanterPrototype.Start";
        private static readonly string Output = Path.GetFullPath("Logs/PlanterPrototype");

        static PlanterPrototypeValidation()
        {
            EditorApplication.update += Tick;
        }

        [MenuItem("Tools/Planter Prototype/Verify Play Mode")]
        public static void Begin()
        {
            Directory.CreateDirectory(Output);
            File.Delete(Path.Combine(Output, "failure.txt"));
            File.Delete(Path.Combine(Output, "validation.json"));
            SessionState.SetBool(ActiveKey, true);
            SessionState.SetInt(StageKey, 0);
            SessionState.SetFloat(StartKey, (float)EditorApplication.timeSinceStartup);
            EditorApplication.isPlaying = true;
        }

        private static void Tick()
        {
            if (!SessionState.GetBool(ActiveKey, false)) return;
            try
            {
                if (EditorApplication.timeSinceStartup - SessionState.GetFloat(StartKey, 0f) > 120f)
                    throw new Exception("Timed out while verifying the planter in Play mode.");
                if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
                var planter = Object.FindFirstObjectByType<BreakablePlanter>();
                if (planter == null) return;
                int stage = SessionState.GetInt(StageKey, 0);
                if (stage == 0 && Time.time > 0.4f)
                {
                    Require(!planter.IsBroken && planter.ShardCount == 17, "Initial assembled pot has 17 ceramic pieces.");
                    Capture("01-ready.png");
                    planter.Release();
                    SessionState.SetInt(StageKey, 1);
                }
                else if (stage == 1 && planter.IsBroken && Time.time - planter.BrokenAt > 0.32f)
                {
                    Require(planter.spill.IsPouring && planter.spill.ActiveParticleCount > 80, "Soil is a continuous visible stream after impact.");
                    Require(!planter.plantBody.isKinematic && planter.plantBody.transform.parent == planter.debrisRoot, "Plant is a separate dynamic rigidbody.");
                    Capture("02-pouring.png");
                    SessionState.SetInt(StageKey, 2);
                }
                else if (stage == 2 && planter.IsBroken && Time.time - planter.BrokenAt > 4f)
                {
                    Capture("03-settled.png");
                    Require(!planter.spill.IsPouring && planter.spill.EmittedParticleCount > 1000, "Finite sand stream emitted more than 1000 grains and stopped.");
                    Require(planter.spill.DepositedAmount > 0.95f && planter.spill.MoundCount > 0,
                        $"Spilled soil remains in ground mounds (fraction={planter.spill.DepositedAmount}, mounds={planter.spill.MoundCount}, plant={planter.plantBody.position}, outlet={planter.outlet.position}).");
                    foreach (Rigidbody piece in planter.ceramicShards)
                    {
                        Require(!piece.isKinematic && piece.transform.parent == planter.debrisRoot, "Ceramic pieces are independent physics objects.");
                        // A rotated renderer AABB includes empty corners around a
                        // curved shard. Check the actual surface vertices instead.
                        float bottom = float.PositiveInfinity;
                        foreach (Vector3 vertex in piece.GetComponent<MeshFilter>().sharedMesh.vertices)
                            bottom = Mathf.Min(bottom, piece.transform.TransformPoint(vertex).y);
                        Require(bottom > -0.025f,
                            $"{piece.name} remains above the floor (position={piece.position}, bottom={bottom}, velocity={piece.linearVelocity}).");
                    }
                    var report = new Report
                    {
                        passed = true,
                        unityVersion = Application.unityVersion,
                        ceramicPieces = planter.ShardCount,
                        emittedGrains = planter.spill.EmittedParticleCount,
                        depositedFraction = planter.spill.DepositedAmount,
                        persistentMounds = planter.spill.MoundCount,
                        separatePlant = true
                    };
                    SessionState.SetString("PlanterPrototype.Report", JsonUtility.ToJson(report, true));
                    planter.ResetPrototype();
                    Require(!planter.IsBroken && !planter.IsReleased && planter.body.isKinematic, "Replay restores the intact pot.");
                    Require(planter.spill.ActiveParticleCount == 0 && planter.spill.MoundCount == 0 && planter.looseSoil.gameObject.activeSelf,
                        "Replay clears spilled soil and restores the internal fill.");
                    planter.Release();
                    SessionState.SetInt(StageKey, 3);
                }
                else if (stage == 3 && planter.IsBroken && Time.time - planter.BrokenAt > 0.25f)
                {
                    // Reset during emission as well: pending deposits must not appear on the next attempt.
                    planter.ResetPrototype();
                    Require(planter.spill.MoundCount == 0 && !planter.spill.IsPouring, "Mid-pour reset cancels all pending deposits.");
                    SessionState.SetFloat("PlanterPrototype.ResetAt", Time.time);
                    SessionState.SetInt(StageKey, 4);
                }
                else if (stage == 4 && Time.time - SessionState.GetFloat("PlanterPrototype.ResetAt", 0f) > 0.7f)
                {
                    Require(planter.spill.MoundCount == 0 && planter.spill.ActiveParticleCount == 0, "No delayed effects leak after reset.");
                    File.WriteAllText(Path.Combine(Output, "validation.json"), SessionState.GetString("PlanterPrototype.Report", ""));
                    Debug.Log("[PlanterPrototype] PASS: impact fracture, separate plant, continuous grains, ground deposition, replay and mid-pour reset.");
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

        private static void Capture(string filename)
        {
            Camera camera = Camera.main;
            Require(camera != null, "Scene contains the first-person camera.");
            var target = new RenderTexture(1280, 900, 24, RenderTextureFormat.ARGB32);
            var texture = new Texture2D(1280, 900, TextureFormat.RGB24, false);
            RenderTexture previous = RenderTexture.active;
            RenderTexture previousTarget = camera.targetTexture;
            try
            {
                camera.targetTexture = target;
                camera.Render();
                RenderTexture.active = target;
                texture.ReadPixels(new Rect(0, 0, 1280, 900), 0, 0);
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

        private static void Require(bool condition, string message)
        {
            if (!condition) throw new Exception("[PlanterPrototype] FAIL: " + message);
        }

        private static void Finish(int exitCode)
        {
            SessionState.SetBool(ActiveKey, false);
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode)
                EditorApplication.delayCall += () => EditorApplication.Exit(exitCode);
        }

        [Serializable]
        private class Report
        {
            public bool passed;
            public string unityVersion;
            public int ceramicPieces;
            public int emittedGrains;
            public float depositedFraction;
            public int persistentMounds;
            public bool separatePlant;
        }
    }
}
