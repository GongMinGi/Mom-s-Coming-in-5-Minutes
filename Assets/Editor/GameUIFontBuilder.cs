using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using MomsComing;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>이서윤체 원본에서 캔버스용 SDF와 공용 UI 설정을 만든다. 코드에 새 문구를 넣은 뒤 다시 실행한다.</summary>
public static class GameUIFontBuilder
{
    public const string TextFontPath = "Assets/PlanterPrototype/Repair/Repair Korean SDF.asset";
    const string SourcePath = "Assets/UI/Fonts/LeeSeoyun.ttf";
    const string ThemePath = "Assets/Resources/GameUITheme.asset";

    [MenuItem("Tools/Mom's Coming/Rebuild UI Font")]
    static void RebuildFromMenu() => Rebuild();

    public static TMP_FontAsset Rebuild()
    {
        var source = AssetDatabase.LoadAssetAtPath<Font>(SourcePath);
        if (!source) throw new InvalidOperationException("Missing " + SourcePath);
        var built = TMP_FontAsset.CreateFontAsset(source, 64, 7, GlyphRenderMode.SDFAA, 1024, 1024);
        // 스크립트의 문자열에 나오는 글자를 모두 담는다.
        var literals = Directory.GetFiles("Assets/Scripts", "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => Regex.Matches(File.ReadAllText(file), "\"[^\"\\n]*\"").Select(m => m.Value));
        string characters = new string(Enumerable.Range(32, 95).Select(c => (char)c)
            .Concat(string.Concat(literals).Where(c => c > 126)).Distinct().OrderBy(c => c).ToArray());
        built.TryAddCharacters(characters, out string missing);
        if (!string.IsNullOrEmpty(missing)) Debug.LogWarning("이서윤체에 없는 글자: " + missing);
        built.atlasPopulationMode = AtlasPopulationMode.Static;

        // 여러 씬이 이 폰트와 재질을 가리키므로 파일은 그대로 두고 내용만 바꾼다.
        var saved = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TextFontPath);
        Material material;
        if (saved)
        {
            material = saved.material;
            var oldAtlases = AssetDatabase.LoadAllAssetsAtPath(TextFontPath).OfType<Texture2D>().ToArray();
            EditorUtility.CopySerialized(built, saved);
            material.shader = built.material.shader;
            material.CopyPropertiesFromMaterial(built.material);
            foreach (var atlas in oldAtlases) UnityEngine.Object.DestroyImmediate(atlas, true);
        }
        else
        {
            saved = built;
            material = built.material;
            AssetDatabase.CreateAsset(saved, TextFontPath);
            AssetDatabase.AddObjectToAsset(material, saved);
        }
        saved.name = "Repair Korean SDF";
        material.name = saved.name + " Material";
        var atlases = built.atlasTextures.Where(atlas => atlas).ToArray();
        foreach (var atlas in atlases)
        {
            atlas.name = saved.name + " Atlas";
            AssetDatabase.AddObjectToAsset(atlas, saved);
        }
        material.mainTexture = atlases[0];
        saved.material = material;
        saved.atlasTextures = atlases;
        EditorUtility.SetDirty(material);
        EditorUtility.SetDirty(saved);

        var theme = AssetDatabase.LoadAssetAtPath<GameUITheme>(ThemePath);
        if (!theme) AssetDatabase.CreateAsset(theme = ScriptableObject.CreateInstance<GameUITheme>(), ThemePath);
        theme.font = source;
        theme.textFont = saved;
        theme.panel = Art("Panel");
        theme.button = Art("Button");
        theme.barTrack = Art("Slider_Track");
        theme.barFill = Art("Slider_Fill");
        EditorUtility.SetDirty(theme);
        AssetDatabase.SaveAssets();
        Debug.Log($"UI_FONT_OK {saved.characterTable.Count} characters, {atlases.Length} atlas");
        return saved;
    }

    static Sprite Art(string name) => AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/UI/Menu/{name}.png");
}
