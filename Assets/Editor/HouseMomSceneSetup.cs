using System;
using Home;
using MomsComing.MomAI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Adds the round director without rebuilding or replacing any furnished house objects.</summary>
public static class HouseMomSceneSetup
{
    public const string ScenePath = "Assets/Scenes/House_MomAdded.unity";

    [MenuItem("Tools/Mom's Coming/Set Up House Mom Sequence")]
    public static void Install()
    {
        var planters = UnityEngine.Object.FindAnyObjectByType<HousePlanters>();
        var openings = UnityEngine.Object.FindAnyObjectByType<HouseOpenings>();
        if (!planters || !planters.repair || !openings)
            throw new InvalidOperationException("Open House_MomAdded before installing the Mom sequence.");
        var sequence = UnityEngine.Object.FindAnyObjectByType<HouseMomSequence>();
        if (!sequence) sequence = new GameObject("Mom homecoming sequence").AddComponent<HouseMomSequence>();
        sequence.planters = planters;
        sequence.repair = planters.repair;
        sequence.openings = openings;
        sequence.momPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/MomExpressions/Mom_Expressions.prefab");
        if (!sequence.momPrefab) throw new InvalidOperationException("Mom_Expressions prefab was not found.");
        sequence.dialogue = sequence.GetComponent<MomCinematicDialogueView>();
        if (!sequence.dialogue) sequence.dialogue = sequence.gameObject.AddComponent<MomCinematicDialogueView>();
        // This scene is a full round; it must not automatically enter the glue developer shortcut on Start.
        var repair = new SerializedObject(planters.repair.Controller);
        repair.FindProperty("startAtGlueStageForTesting").boolValue = false;
        repair.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(sequence);
        EditorSceneManager.MarkSceneDirty(sequence.gameObject.scene);
        EditorSceneManager.SaveScene(sequence.gameObject.scene);
        Debug.Log("HOUSE_MOM_SETUP_PASS " + sequence.gameObject.scene.path);
    }

    public static void InstallBatch()
    {
        EditorSceneManager.OpenScene(ScenePath);
        Install();
    }
}
