using System;
using System.Linq;
using MomsComing;
using MomsComing.CatAI;
using MomsComing.MomAI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

public static class HouseCutSetup
{
    const string Folder = "Assets/HouseCuts/";

    static T Asset<T>(string file) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(Folder + file);
        if (!asset) throw new InvalidOperationException(file);
        return asset;
    }

    static Material Paint(string name, string palette = null, string hex = "FFFFFF", string shader = "Universal Render Pipeline/Lit")
    {
        var path = Folder + name + ".mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!mat)
        {
            mat = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(mat, path);
        }
        if (mat.HasProperty("_BaseColor") && ColorUtility.TryParseHtmlString("#" + hex, out var color)) mat.color = color;
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", .19f);
        if (palette != null)
        {
            var map = (TextureImporter)AssetImporter.GetAtPath(Folder + palette + ".png");
            if (map.mipmapEnabled || map.textureCompression != TextureImporterCompression.Uncompressed)
            {
                map.mipmapEnabled = false;
                map.textureCompression = TextureImporterCompression.Uncompressed;
                map.npotScale = TextureImporterNPOTScale.None;
                map.wrapMode = TextureWrapMode.Clamp;
                map.filterMode = FilterMode.Point;
                map.SaveAndReimport();
            }
            mat.SetTexture("_BaseMap", Asset<Texture2D>(palette + ".png"));
        }
        EditorUtility.SetDirty(mat);
        return mat;
    }

    static HouseCutPlayer.Cut Build(string label, params string[] cast)
    {
        var cut = new HouseCutPlayer.Cut
        {
            timeline = Asset<TextAsset>(label + ".json"),
            sound = Asset<AudioClip>(label == "Happy" ? "HappyFoley.wav" : label + ".wav"),
            set = Asset<GameObject>(label + "Set.fbx"),
            scenery = Paint(label + "Set", label + "Set"),
            glow = Paint(label + "Light", label + "Set", shader: "Universal Render Pipeline/Unlit"),
            cast = new GameObject[cast.Length],
            costumes = new Material[cast.Length],
            clips = new AnimationClip[cast.Length]
        };
        cut.glow.SetFloat("_Cull", 0);
        var timeline = JsonUtility.FromJson<HouseCutPlayer.Timeline>(cut.timeline.text);
        for (int j = 0; j < cast.Length; j++)
        {
            string id = cast[j] + label;
            string path = Folder + id + ".fbx";
            var importer = (ModelImporter)AssetImporter.GetAtPath(path);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.importBlendShapes = true;
            importer.optimizeGameObjects = false;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.weldVertices = false;
            var clips = importer.defaultClipAnimations;
            clips[0].name = id;
            clips[0].lockRootRotation = clips[0].lockRootHeightY = clips[0].lockRootPositionXZ = true;
            clips[0].loopTime = false;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            cut.costumes[j] = Paint(id, id);
            cut.cast[j] = Asset<GameObject>(id + ".fbx");
            cut.clips[j] = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().Single(x => !x.name.StartsWith("__"));
            var mesh = cut.cast[j].GetComponentInChildren<SkinnedMeshRenderer>();
            Debug.Log($"CAST {id} {cut.clips[j].length} {mesh.bones.Length} bones {mesh.sharedMesh.triangles.Length / 3} triangles");
            if (Math.Abs(cut.clips[j].length * timeline.fps - timeline.camera.Length + 1) > .1f)
                throw new InvalidOperationException(id + " duration");
        }
        return cut;
    }

    public static void InstallAndValidate()
    {
        Install();
        HouseMomSequenceValidation.RunDuringRepair();
    }

    public static void Install()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/House.unity");
        var seq = Object.FindAnyObjectByType<HouseMomSequence>();
        var cuts = seq.GetComponent<HouseCutPlayer>();
        if (!cuts) cuts = seq.gameObject.AddComponent<HouseCutPlayer>();
        cuts.arrival = Build("Arrival", "Mom");
        cuts.happy = Build("Happy", "Mom", "Kid");
        cuts.happyMusic = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/BGM/bgm_happy_ending.mp3");
        if (!cuts.happyMusic) throw new InvalidOperationException("Missing happy ending music.");
        cuts.failure = Build("Failure", "Mom", "Kid", "Smirk");
        cuts.steam = Paint("LiftSteam", shader: "House/LiftSteam");
        var intro = seq.GetComponent<HouseKickoff>();
        if (!intro) intro = seq.gameObject.AddComponent<HouseKickoff>();
        seq.planters.kickoff = intro;
        intro.legsPrefab = Asset<GameObject>("Kick.fbx");
        intro.kickMotion = AssetDatabase.LoadAllAssetsAtPath(Folder + "Kick.fbx").OfType<AnimationClip>().Single(x => !x.name.StartsWith("__"));
        intro.tap = Asset<AudioClip>("BallTap.wav");
        intro.kit = cuts.happy.costumes[1];
        intro.cat = Object.FindAnyObjectByType<CatRoaming>();
        if (!intro.ball)
        {
            var ball = new GameObject("Football");
            var visual = Object.Instantiate(Asset<GameObject>("Football.fbx"), ball.transform, false);
            visual.name = "Leather panels";
            var renderer = visual.GetComponentInChildren<MeshRenderer>();
            renderer.sharedMaterials = renderer.sharedMaterials.Select(m => Paint(m.name, hex: m.name == "Cream" ? "F9EDE4" : m.name == "Plum" ? "443B51" : "998790")).ToArray();
            ball.transform.position = seq.repair.movement.transform.position + new Vector3(-.19f, .06f, .37f);
            var leather = new PhysicsMaterial("Leather") { bounciness = .61f, bounceCombine = PhysicsMaterialCombine.Maximum, dynamicFriction = .4f };
            AssetDatabase.CreateAsset(leather, Folder + "Leather.physicMaterial");
            var sphere = ball.AddComponent<SphereCollider>();
            sphere.radius = .11f;
            sphere.enabled = false;
            sphere.sharedMaterial = leather;
            intro.ball = ball.AddComponent<Rigidbody>();
            intro.ball.isKinematic = true;
            intro.ball.mass = .43f;
            intro.ball.angularDamping = .82f;
            intro.ball.linearDamping = .18f;
            Debug.Log("FOOTBALL " + renderer.bounds.size.ToString("F4") + " " + string.Join(",", renderer.sharedMaterials.Select(m => m.name)));
        }
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("House save");
        AssetDatabase.SaveAssets();
        Debug.Log("HOUSE_SETUP_PASS");
    }
}
