using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Home;
using UnityEditor;
using UnityEngine;

/// <summary>모든 상호작용에 짧은 안내가 있고, 정답을 드러내는 낱말이 화면 안내에 남지 않았는지 확인한다.</summary>
public static class HouseHintValidation
{
    const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly string[] Sources = { "Household", "CatAI/HouseCatInteraction.cs", "CatAI/CatCapture.cs", "PlanterPrototype/Repair/PlanterGluePickup.cs" };
    static readonly string[] Spoilers = { "소파", "본드", "조각", "화분", "숨기", "털", "빨래통", "쓰레기통", "츄르" };

    [MenuItem("Tools/Mom's Coming/Check Hint Text")]
    static void Check()
    {
        var label = typeof(ChildMonologue).GetMethod("Label", Hidden);
        var files = Sources.Select(s => "Assets/Scripts/" + s)
            .SelectMany(p => Directory.Exists(p) ? Directory.GetFiles(p, "*.cs") : new[] { p })
            .Where(p => !p.EndsWith("ChildMonologue.cs", StringComparison.Ordinal));
        var prompts = files.SelectMany(p => Regex.Matches(File.ReadAllText(p), "\"(\\[E\\] [^\"]+)\"").Select(m => m.Groups[1].Value)).Distinct().ToArray();
        Require(prompts.Length > 20, "found the interaction prompts");
        foreach (string prompt in prompts)
        {
            var shown = (string)label.Invoke(null, new object[] { prompt });
            // 소파 밑에 숨기기만 일부러 키만 보여 준다.
            Require(shown != "[E]" || prompt == "[E] 소파 밑에 화분 조각 숨기기", "no label for " + prompt);
            Require(!Spoilers.Any(shown.Contains), prompt + " still reveals its use as " + shown);
        }
        var lines = (IDictionary)typeof(ChildMonologue).GetField("Lines", Hidden).GetValue(null);
        foreach (var thought in Enum.GetValues(typeof(ChildMonologue).Assembly.GetType("Home.Thought")))
            Require(lines.Contains(thought) && !string.IsNullOrEmpty((string)lines[thought]), "no line for " + thought);
        Require(lines.Count <= 4, "only essential hints");
        var guide = (Array)typeof(ControlsGuide).GetField("Rows", Hidden).GetValue(null);
        Require(guide.Cast<(string, string)>().Count(r => r == ("F9", "엄마 긴급 호출")) == 1, "F9 guide");
        Debug.Log($"HOUSE_HINT_PASS {prompts.Length} prompts, {lines.Count} thoughts");
    }

    public static void Run()
    {
        try { Check(); EditorApplication.Exit(0); }
        catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
    }

    static void Require(bool ok, string label)
    {
        if (!ok) throw new InvalidOperationException("HOUSE_HINT_FAIL " + label);
    }
}
