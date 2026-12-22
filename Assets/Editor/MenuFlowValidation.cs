using System;
using System.Collections;
using System.IO;
using System.Linq;
using Home;
using MomsComing;
using MomsComing.PlanterPrototype;
using StarterAssets;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Batch-mode check of title -> game -> menu -> title with real keyboard and mouse events. Nothing is saved.
[InitializeOnLoad]
public static class MenuFlowValidation
{
    const string Key = "MenuFlowValidation.Active";
    static readonly string[] Prefs = { "Settings.MasterVolume", "Settings.BGMVolume", "Settings.SFXVolume", "Settings.LookSensitivity" };
    static IEnumerator test;
    static int last = -1, wait;
    static Keyboard keys;
    static Mouse mouse;

    static MenuFlowValidation() => EditorApplication.update += Tick;

    public static void Run()
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use -batchmode -executeMethod MenuFlowValidation.Run");
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity");
        foreach (string pref in Prefs) SessionState.SetFloat(pref, PlayerPrefs.GetFloat(pref, -1));
        foreach (string pref in Prefs) PlayerPrefs.DeleteKey(pref);
        SessionState.SetBool(Key, true);
        SessionState.SetFloat(Key + "Time", (float)EditorApplication.timeSinceStartup);
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        try
        {
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Key + "Time", 0) > 150)
                throw new TimeoutException("Menu flow timed out");
            if (!EditorApplication.isPlaying || last == Time.frameCount) return;
            last = Time.frameCount;
            if (wait-- > 0) return;
            test ??= Check();
            if (test.MoveNext()) { wait = test.Current is int frames ? frames : 0; return; }
            Debug.Log("MENU_FLOW_PASS");
            Finish(0);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            Finish(1);
        }
    }

    static void Finish(int code)
    {
        SessionState.SetBool(Key, false);
        foreach (string pref in Prefs)
        {
            float value = SessionState.GetFloat(pref, -1);
            if (value < 0) PlayerPrefs.DeleteKey(pref); else PlayerPrefs.SetFloat(pref, value);
        }
        PlayerPrefs.Save();
        EditorApplication.Exit(code);
    }

    static void Require(bool result, string label)
    {
        if (!result) throw new InvalidOperationException("MENU_FAIL " + label);
        Debug.Log("MENU_OK " + label);
    }

    static T Find<T>() where T : Object => Object.FindAnyObjectByType<T>(FindObjectsInactive.Include);
    static bool Near(float a, float b) => Mathf.Abs(a - b) < .02f;

    static IEnumerator Press(Key key)
    {
        InputSystem.QueueStateEvent(keys, new KeyboardState(key));
        yield return 1;
        InputSystem.QueueStateEvent(keys, new KeyboardState());
        yield return 2;
    }

    static Vector2 ScreenPoint(Component c)
    {
        var rect = (RectTransform)c.transform;
        return RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
    }

    static IEnumerator ClickAt(Vector2 point, string label)
    {
        InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
        yield return 2;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = point }.WithButton(MouseButton.Left));
        yield return 2;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = point });
        yield return 2;
        Debug.Log("MENU_CLICK " + label);
    }

    // The button must be the topmost thing under the pointer, so a covered button fails here.
    static IEnumerator Click(Component root, string name)
    {
        Button button = root.GetComponentsInChildren<Button>().Single(b => b.name == name);
        Vector2 point = ScreenPoint(button);
        var hits = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = point }, hits);
        if (hits.Count == 0 || hits[0].gameObject != button.gameObject)
            throw new InvalidOperationException($"{name} is covered by {(hits.Count > 0 ? hits[0].gameObject.name : "nothing")} at {point}, screen {Screen.width}x{Screen.height}");
        return ClickAt(point, name);
    }

    static IEnumerator WaitForScene(string name)
    {
        while (SceneManager.GetActiveScene().name != name) yield return null;
        yield return 10;
    }

    // Overlay canvases never reach a camera, so render them through one for the screenshot.
    static void Shot(string name)
    {
        string folder = Environment.GetEnvironmentVariable("MENU_SHOTS");
        if (string.IsNullOrEmpty(folder) || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var canvas = Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude).First(c => c.GetComponent<MainMenu>() || c.GetComponent<GameMenu>());
        Camera main = Camera.main;
        var target = new RenderTexture(1600, 900, 24);
        var go = new GameObject("Shot");
        var cam = go.AddComponent<Camera>();
        cam.CopyFrom(main);
        cam.cullingMask = main.cullingMask | 1 << canvas.gameObject.layer;
        cam.nearClipPlane = .03f;
        cam.targetTexture = target;
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = cam;
        canvas.planeDistance = .5f;
        Canvas.ForceUpdateCanvases();
        // TextMeshPro keeps the overlay scale until its mesh is rebuilt.
        foreach (var text in canvas.GetComponentsInChildren<TMPro.TMP_Text>()) text.ForceMeshUpdate();
        cam.Render();
        RenderTexture.active = target;
        var image = new Texture2D(1600, 900, TextureFormat.RGB24, false);
        image.ReadPixels(new Rect(0, 0, 1600, 900), 0, 0);
        File.WriteAllBytes(Path.Combine(folder, name + ".png"), image.EncodeToPNG());
        RenderTexture.active = null;
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        cam.targetTexture = null;
        Object.DestroyImmediate(go);
        Object.DestroyImmediate(target);
        Canvas.ForceUpdateCanvases();
        foreach (var text in canvas.GetComponentsInChildren<TMPro.TMP_Text>()) text.ForceMeshUpdate();
    }

    static IEnumerator Check()
    {
        IEnumerator flow = Flow();
        var stack = new System.Collections.Generic.Stack<IEnumerator>();
        stack.Push(flow);
        while (stack.Count > 0)
        {
            if (!stack.Peek().MoveNext()) { stack.Pop(); continue; }
            if (stack.Peek().Current is IEnumerator inner) stack.Push(inner);
            else yield return stack.Peek().Current;
        }
    }

    static void CheckAudio(string track)
    {
        var sound = SoundManager.Instance;
        var sources = sound.GetComponentsInChildren<AudioSource>();
        var music = sources.Single(s => s.name == "BGM");
        var ui = sources.Single(s => s.name == "UI");
        var world = sources.Single(s => s.name == "SFX");
        Require(music.clip && music.clip.name == track && music.loop, "music " + track);
        Require(ui.ignoreListenerPause && music.ignoreListenerPause && !world.ignoreListenerPause, "audio pause routing");
        Require(!AudioListener.pause && Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Length == 1,
            "one active listener after scene change");
    }

    static IEnumerator Flow()
    {
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        keys = InputSystem.AddDevice<Keyboard>("Menu test keyboard");
        mouse = InputSystem.AddDevice<Mouse>("Menu test mouse");
        yield return 5;

        // Title
        var title = Find<MainMenu>();
        CheckAudio("bgm_title");
        var bank = Resources.Load<CueBank>("GameSounds");
        Require(bank && bank.effects.All(e => e.clip && e.volume > 0) &&
            bank.effects.Select(e => e.cue).Distinct().Count() == Enum.GetValues(typeof(Cue)).Length,
            "sound bank covers every cue");
        var settings = title.GetComponentInChildren<SettingsPanel>(true);
        Require(EditorBuildSettings.scenes[0].path.EndsWith("/MainMenu.unity"), "title is the first build scene");
        Require(Cursor.lockState == CursorLockMode.None, "title frees the cursor");
        Require(GameSettings.MasterVolume == 1 && GameSettings.BGMVolume == 1 && GameSettings.SFXVolume == 1 &&
            GameSettings.LookSensitivity == 2, "default settings");
        Shot("1_title_a");
        var floating = title.GetComponentsInChildren<FloatingTitle>();
        Require(floating.Length == 1, "only the title art floats");
        var art = (RectTransform)floating[0].transform;
        Vector2 start = art.anchoredPosition;
        float low = start.y, high = start.y, until = Time.unscaledTime + 4;
        while (Time.unscaledTime < until)
        {
            Vector2 now = art.anchoredPosition;
            if (now.x != start.x || art.localRotation != Quaternion.identity || art.localScale != Vector3.one)
                throw new InvalidOperationException("MENU_FAIL the title moved in another way than up and down");
            low = Mathf.Min(low, now.y);
            high = Mathf.Max(high, now.y);
            yield return null;
        }
        Require(high > 14 && low < -14, $"title floats up and down only {low:F1} to {high:F1}");
        Shot("1_title_b");
        yield return Click(title, "Settings");
        Require(settings.IsOpen, "title settings open");
        yield return CheckSettings(settings);
        Shot("2_settings");
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        Require(!settings.IsOpen, "Esc closes title settings");
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        Require(SceneManager.GetActiveScene().name == "MainMenu", "Esc does nothing more on the title");
        yield return Click(title, "Start");
        yield return WaitForScene("House");

        // Game
        var menu = Find<GameMenu>();
        CheckAudio("bgm_gameplay");
        var inputs = Find<StarterAssetsInputs>();
        var movement = Find<FirstPersonController>();
        settings = menu.GetComponentInChildren<SettingsPanel>(true);
        Require(menu && !menu.IsOpen && Time.timeScale == 1, "game starts running");
        while (!movement.enabled) yield return null;
        yield return TurnCheck(movement, inputs);

        yield return Press(UnityEngine.InputSystem.Key.Escape);
        Require(menu.IsOpen && AudioListener.pause && Time.timeScale == 0 && Cursor.lockState == CursorLockMode.None, "Esc opens the menu and pauses");
        Require(!movement.enabled && !inputs.cursorInputForLook, "player input is blocked");
        Quaternion before = movement.transform.rotation;
        InputSystem.QueueStateEvent(mouse, new MouseState { position = new Vector2(5, 5), delta = new Vector2(300, 40) });
        yield return 3;
        Require(before == movement.transform.rotation, "mouse cannot turn the view while paused");
        string[] labels = menu.transform.Find("Overlay/Menu").GetComponentsInChildren<Button>()
            .OrderByDescending(b => ScreenPoint(b).y).Select(b => b.GetComponentInChildren<TMPro.TMP_Text>().text).ToArray();
        Require(labels.SequenceEqual(new[] { "재개", "설정", "재시작", "종료" }), "menu order " + string.Join(" ", labels));
        Shot("3_menu");
        yield return Click(menu, "Settings");
        Require(settings.IsOpen && Near(GameSettings.BGMVolume, .5f), "game settings share the title values");
        yield return CheckSettings(settings);
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        Require(!settings.IsOpen && menu.IsOpen, "Esc steps back from settings to the menu");
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        Require(!menu.IsOpen && !AudioListener.pause && Time.timeScale == 1 && movement.enabled && inputs.cursorLocked && inputs.cursorInputForLook, "Esc resumes");
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        yield return Click(menu, "Resume");
        Require(!menu.IsOpen && Time.timeScale == 1 && movement.enabled, "resume button resumes");

        // Repair consumes Esc before the menu does.
        var repair = Find<PlanterRepairController>();
        var house = Find<HouseRepair>();
        var glueTest = typeof(HouseRepair).GetMethod("PrepareGlueTest", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        Require((bool)glueTest.Invoke(house, null) && repair.State == PlanterRepairState.Assembling, "repair screen opens");
        yield return 5;
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        Require(!menu.IsOpen && repair.State != PlanterRepairState.Assembling, "first Esc only leaves the repair");
        while (repair.IsActive) yield return null;
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        Require(menu.IsOpen, "next Esc opens the menu");

        // Confirmations
        yield return Click(menu, "Restart");
        Shot("4_confirm");
        Require(menu.transform.Find("Overlay/Confirm").gameObject.activeSelf, "restart asks first");
        yield return Click(menu, "Cancel");
        Require(menu && menu.IsOpen && !menu.transform.Find("Overlay/Confirm").gameObject.activeSelf, "cancel keeps the menu");
        yield return Click(menu, "Restart");
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        Require(menu.IsOpen && !menu.transform.Find("Overlay/Confirm").gameObject.activeSelf, "Esc cancels the confirmation");
        yield return Click(menu, "Restart");
        yield return Click(menu.transform.Find("Overlay/Confirm"), "Confirm");
        while (menu) yield return null;
        yield return 10;
        menu = Find<GameMenu>();
        CheckAudio("bgm_gameplay");
        Require(SceneManager.GetActiveScene().name == "House" && !menu.IsOpen && Time.timeScale == 1, "restart reloads a running game");
        yield return Press(UnityEngine.InputSystem.Key.Escape);
        yield return Click(menu, "Quit");
        Shot("5_quit");
        yield return Click(menu.transform.Find("Overlay/Confirm"), "Confirm");
        yield return WaitForScene("MainMenu");
        title = Find<MainMenu>();
        CheckAudio("bgm_title");
        Require(Time.timeScale == 1 && Cursor.lockState == CursorLockMode.None, "quit returns to a usable title");
        yield return Click(title, "Start");
        yield return WaitForScene("House");
        Require(Find<GameMenu>() && Time.timeScale == 1, "the loop can start again");
    }

    static IEnumerator CheckSettings(SettingsPanel panel)
    {
        var sliders = panel.GetComponentsInChildren<Slider>().OrderByDescending(s => ScreenPoint(s).y).ToArray();
        Require(sliders.Length == 4, "four sliders");
        // Click the middle of every track, then compare the stored and applied values.
        foreach (Slider slider in sliders) yield return ClickAt(ScreenPoint(slider), slider.transform.parent.name);
        SoundManager sound = SoundManager.Instance;
        Require(Near(GameSettings.MasterVolume, .5f) && Near(sound.MasterVolume, .5f), "master volume");
        Require(Near(GameSettings.BGMVolume, .5f) && Near(sound.BGMVolume, .5f), "music volume");
        Require(Near(GameSettings.SFXVolume, .5f) && Near(sound.SFXVolume, .5f), "effects volume");
        var sources = sound.GetComponentsInChildren<AudioSource>();
        Require(sources.Where(s => s.name == "UI" || s.name == "SFX").All(s =>
            Near(s.volume, sound.MasterVolume * sound.SFXVolume)), "UI and world effects volume");
        Require(Mathf.Abs(GameSettings.LookSensitivity - 1.55f) < .05f, "look sensitivity " + GameSettings.LookSensitivity);
    }

    static IEnumerator TurnCheck(FirstPersonController movement, StarterAssetsInputs inputs)
    {
        float[] turned = new float[2];
        for (int i = 0; i < 2; i++)
        {
            GameSettings.LookSensitivity = i + 1;
            float from = movement.transform.eulerAngles.y;
            inputs.look = new Vector2(4, 0);
            // LateUpdate consumes the value once per frame.
            yield return null;
            inputs.look = Vector2.zero;
            turned[i] = Mathf.DeltaAngle(from, movement.transform.eulerAngles.y);
            yield return 1;
        }
        Require(turned[0] > .01f && Mathf.Abs(turned[1] / turned[0] - 2) < .1f, $"sensitivity scales the turn {turned[0]:F2} -> {turned[1]:F2}");
    }
}
