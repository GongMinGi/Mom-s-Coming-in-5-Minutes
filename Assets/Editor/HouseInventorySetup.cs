using System;
using System.Collections.Generic;
using System.IO;
using Home;
using MomsComing.PlanterPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Adds the one-slot HUD without rebuilding the house or changing its pickup.</summary>
public static class HouseInventorySetup
{
    public const string IconPath = "Assets/UI/GlueInventoryIcon.png";

    [MenuItem("Tools/Mom's Coming/Set Up Glue Inventory")]
    public static void Install()
    {
        var storage = Object.FindAnyObjectByType<HouseStorage>();
        Configure(storage);
        EditorSceneManager.SaveScene(storage.gameObject.scene);
        Debug.Log("HOUSE_INVENTORY_SETUP_PASS " + storage.gameObject.scene.path);
    }

    public static HouseInventoryView Configure(HouseStorage storage)
    {
        if (!storage || !storage.glue || !storage.glue.repair)
            throw new InvalidOperationException("The house needs its configured glue pickup before adding the inventory.");

        HouseInventoryView view = null;
        foreach (var root in storage.gameObject.scene.GetRootGameObjects())
        {
            view = root.GetComponentInChildren<HouseInventoryView>(true);
            if (view) break;
        }
        if (!view)
        {
            var root = new GameObject("InventoryCanvas", typeof(RectTransform), typeof(Canvas),
                typeof(CanvasScaler), typeof(CanvasGroup), typeof(HouseInventoryView));
            SceneManager.MoveGameObjectToScene(root, storage.gameObject.scene);
            view = root.GetComponent<HouseInventoryView>();
        }

        var canvas = Component<Canvas>(view.gameObject);
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 20;
        var scaler = Component<CanvasScaler>(view.gameObject);
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = .5f;
        var group = Component<CanvasGroup>(view.gameObject);
        group.interactable = false;
        group.blocksRaycasts = false;

        var shadow = Image("Slot shadow", view.transform, new Color32(13, 24, 30, 95));
        TopRight(shadow.rectTransform, new Vector2(-36f, -114f), new Vector2(128f, 128f));
        var frame = Image("Inventory slot", view.transform, view.emptyFrame);
        TopRight(frame.rectTransform, new Vector2(-36f, -108f), new Vector2(128f, 128f));
        var inset = Image("Slot inset", frame.transform, new Color32(255, 250, 232, 255));
        Stretch(inset.rectTransform, 4f);
        var well = Image("Slot background", inset.transform, new Color32(235, 236, 218, 255));
        Stretch(well.rectTransform, 6f);
        var icon = Image("Glue icon", inset.transform, Color.white);
        Stretch(icon.rectTransform, 15f);
        icon.sprite = AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
        if (!icon.sprite) icon.sprite = BakeGlueIcon(storage.glue);
        icon.preserveAspect = true;

        view.repair = storage.glue.repair;
        view.slotFrame = frame;
        view.glueImage = icon;
        view.Refresh();
        EditorUtility.SetDirty(view);
        EditorSceneManager.MarkSceneDirty(storage.gameObject.scene);
        return view;
    }

    static T Component<T>(GameObject owner) where T : Component
    {
        var component = owner.GetComponent<T>();
        return component ? component : owner.AddComponent<T>();
    }

    static Image Image(string name, Transform parent, Color color)
    {
        var child = parent.Find(name);
        if (!child)
        {
            child = new GameObject(name, typeof(RectTransform), typeof(Image)).transform;
            child.SetParent(parent, false);
        }
        var image = Component<Image>(child.gameObject);
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    static void TopRight(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * inset;
        rect.offsetMax = Vector2.one * -inset;
    }

    readonly struct Triangle
    {
        public readonly Vector3 a, b, c;
        public readonly Color32 color;
        public Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        { this.a = a; this.b = b; this.c = c; this.color = color; }
    }

    /// <summary>Bakes the actual bottle's front view once; gameplay only needs the imported sprite.</summary>
    public static Sprite BakeGlueIcon(PlanterGluePickup source)
    {
        const int width = 256, height = 512;
        var triangles = new List<Triangle>();
        var bounds = new Bounds();
        bool first = true;
        var renderers = source.bottleRenderers;
        if (renderers == null || renderers.Length == 0)
            renderers = source.GetComponentsInChildren<Renderer>(true);
        foreach (var renderer in renderers)
        {
            if (!renderer) continue;
            var filter = renderer.GetComponent<MeshFilter>();
            var mesh = filter ? filter.sharedMesh : null;
            if (!mesh || !mesh.isReadable) continue;
            var matrix = source.transform.worldToLocalMatrix * renderer.transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                vertices[i] = matrix.MultiplyPoint3x4(vertices[i]);
                if (first) { bounds = new Bounds(vertices[i], Vector3.zero); first = false; }
                else bounds.Encapsulate(vertices[i]);
            }
            var materials = renderer.sharedMaterials;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                var material = materials.Length > 0 ? materials[Mathf.Min(sub, materials.Length - 1)] : null;
                Color color = material && material.HasProperty("_BaseColor") ? material.GetColor("_BaseColor") :
                    material && material.HasProperty("_Color") ? material.GetColor("_Color") : Color.white;
                var indices = mesh.GetTriangles(sub);
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    var a = vertices[indices[i]];
                    var b = vertices[indices[i + 1]];
                    var c = vertices[indices[i + 2]];
                    var normal = Vector3.Cross(b - a, c - a).normalized;
                    float shade = .74f + .26f * Mathf.Max(0f,
                        Vector3.Dot(normal, new Vector3(-.4f, .6f, -1f).normalized));
                    triangles.Add(new Triangle(a, b, c, new Color(color.r * shade,
                        color.g * shade, color.b * shade, color.a)));
                }
            }
        }
        if (first) throw new InvalidOperationException("The glue pickup has no readable bottle meshes to make its inventory image.");

        var pixels = new Color32[width * height];
        var depth = new float[pixels.Length];
        for (int i = 0; i < depth.Length; i++) depth[i] = float.PositiveInfinity;
        float scale = Mathf.Min((width - 16f) / Mathf.Max(.001f, bounds.size.x),
            (height - 16f) / Mathf.Max(.001f, bounds.size.y));
        var offset = new Vector2(width * .5f - bounds.center.x * scale,
            (height - bounds.size.y * scale) * .5f - bounds.min.y * scale);
        foreach (var triangle in triangles) Rasterize(triangle, pixels, depth, width, height, scale, offset);

        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            texture.SetPixels32(pixels);
            texture.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(IconPath));
            File.WriteAllBytes(IconPath, texture.EncodeToPNG());
        }
        finally { Object.DestroyImmediate(texture); }
        AssetDatabase.ImportAsset(IconPath, ImportAssetOptions.ForceSynchronousImport);
        var importer = (TextureImporter)AssetImporter.GetAtPath(IconPath);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(IconPath);
    }

    static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    static void Rasterize(Triangle triangle, Color32[] pixels, float[] depth,
        int width, int height, float scale, Vector2 offset)
    {
        Vector2 a = (Vector2)triangle.a * scale + offset;
        Vector2 b = (Vector2)triangle.b * scale + offset;
        Vector2 c = (Vector2)triangle.c * scale + offset;
        float area = Cross(b - a, c - a);
        if (Mathf.Abs(area) < .0001f) return;
        int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x))), 0, width - 1);
        int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x))), 0, width - 1);
        int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y))), 0, height - 1);
        int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y))), 0, height - 1);
        for (int y = minY; y <= maxY; y++)
        for (int x = minX; x <= maxX; x++)
        {
            var p = new Vector2(x + .5f, y + .5f);
            float wa = Cross(b - p, c - p) / area;
            float wb = Cross(c - p, a - p) / area;
            float wc = 1f - wa - wb;
            if (wa < -.0001f || wb < -.0001f || wc < -.0001f) continue;
            float z = triangle.a.z * wa + triangle.b.z * wb + triangle.c.z * wc;
            int index = y * width + x;
            if (z > depth[index]) continue;
            depth[index] = z;
            pixels[index] = triangle.color;
        }
    }
}
