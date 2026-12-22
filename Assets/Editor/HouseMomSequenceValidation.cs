using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Home;
using MomsComing;
using MomsComing.CatAI;
using MomsComing.MomAI;
using MomsComing.PlanterPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

/// <summary>Runs the actual house arrival without a key, network request, or saved scene changes.</summary>
[InitializeOnLoad]
public static class HouseMomSequenceValidation
{
    const string Key = "HouseMomSequenceValidation.Active";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static IEnumerator test;
    static int lastFrame = -1;
    static EditorWindow gameView;

    static HouseMomSequenceValidation() => EditorApplication.update += Tick;

    public static void Run() => RunScene(false);
    public static void RunExperience()
    {
        RunScene(false);
        SessionState.SetBool(Key + ".Experience", true);
    }
    public static void RunCatArrival()
    {
        RunScene(false);
        SessionState.SetBool(Key + ".CatArrival", true);
    }
    public static void RunInteractions()
    {
        RunScene(false);
        SessionState.SetBool(Key + ".Interactions", true);
    }
    public static void RunStorage()
    {
        RunScene(false);
        SessionState.SetBool(Key + ".Storage", true);
    }
    public static void RunMeter()
    {
        RunScene(false, meter: true);
    }
    public static void RunPhysics()
    {
        RunScene(false);
        SessionState.SetBool(Key + ".Physics", true);
    }
    public static void RunCuts()
    {
        RunScene(false);
        SessionState.SetBool(Key + ".Cuts", true);
    }
    public static void RunOutcomes()
    {
        RunScene(false);
        SessionState.SetBool(Key + ".Outcomes", true);
    }
    public static void RunDuringRepair() => RunScene(true);
    [MenuItem("Tools/Mom's Coming/Preview Mom Sequence (Offline)")]
    public static void RunVisual() => RunScene(false, true);

    static void RunScene(bool duringRepair, bool visual = false, bool meter = false)
    {
        if (!Application.isBatchMode && !visual && !(meter && Environment.GetCommandLineArgs().Contains("HouseMomSequenceValidation.RunMeter")))
            throw new InvalidOperationException("Use -batchmode -executeMethod HouseMomSequenceValidation.Run or RunDuringRepair.");
        CheckClock();
        MomPreparationValidation.Run();
        Debug.Log("HOUSE_MOM_PREPARATION_PASS");
        SessionState.SetBool(Key + ".Experience", false);
        SessionState.SetBool(Key + ".CatArrival", false);
        SessionState.SetBool(Key + ".Interactions", false);
        SessionState.SetBool(Key + ".Storage", false);
        SessionState.SetBool(Key + ".Meter", meter);
        SessionState.SetBool(Key + ".Physics", false);
        SessionState.SetBool(Key + ".Cuts", false);
        SessionState.SetBool(Key + ".Outcomes", false);
        test = null;
        lastFrame = -1;
        EditorSceneManager.OpenScene("Assets/Scenes/House.unity");
        var sequence = Object.FindFirstObjectByType<HouseMomSequence>();
        Require(sequence && sequence.momPrefab, "saved house scene has an arrival sequence and Mom prefab");
        sequence.promptApiKeyOnStart = visual;
        sequence.dialogue.autoConnect = false;
        sequence.countdown.reactionSeconds = 2.25f;
        sequence.countdown.messageSeconds = 1.1f;
        sequence.countdown.revealSeconds = .5f;
        sequence.countdown.dockingSeconds = .5f;
        Directory.CreateDirectory("Logs");
        SessionState.SetBool(Key, true);
        SessionState.SetBool(Key + ".Repair", duringRepair);
        SessionState.SetBool(Key + ".Visual", visual);
        SessionState.SetFloat(Key + ".Started", (float)EditorApplication.timeSinceStartup);
        if (visual || (meter && !Application.isBatchMode)) ShowGameView();
        EditorApplication.EnterPlaymode();
    }

    static void ShowGameView()
    {
        var type = typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView");
        if (type == null) throw new InvalidOperationException("The Unity GameView window type is unavailable.");
        gameView = EditorWindow.GetWindow(type, false, "Game", true);
        gameView.autoRepaintOnSceneChange = true;
        // Editor navigation and physics gizmos are not part of the player's cinematic view.
        var drawGizmos = type.GetProperty("drawGizmos", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (drawGizmos != null && drawGizmos.CanWrite) drawGizmos.SetValue(gameView, false);
        gameView.maximized = true;
        gameView.Show();
        gameView.Focus();
        gameView.Repaint();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        try
        {
            bool visual = SessionState.GetBool(Key + ".Visual", false);
            if (visual || (!Application.isBatchMode && SessionState.GetBool(Key + ".Meter", false)))
            {
                if (!gameView) ShowGameView();
                gameView.Repaint();
                EditorApplication.QueuePlayerLoopUpdate();
            }
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Key + ".Started", 0) > 150)
                throw new TimeoutException("House mom sequence validation timed out.");
            if (!EditorApplication.isPlaying || Time.frameCount < 2 || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            test ??= SessionState.GetBool(Key + ".CatArrival", false) ? CheckCatArrival() :
                SessionState.GetBool(Key + ".Outcomes", false) ? CheckOutcomes() :
                SessionState.GetBool(Key + ".Cuts", false) ? CheckCuts() : Check();
            if (test.MoveNext()) return;
            SessionState.SetBool(Key, false);
            if (visual)
            {
                Debug.Log("HOUSE_MOM_VISUAL_READY — Play mode remains open with offline cinematic dialogue.");
                return;
            }
            Debug.Log(SessionState.GetBool(Key + ".Repair", false)
                ? "HOUSE_MOM_REPAIR_PASS" : "HOUSE_MOM_SEQUENCE_PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception exception)
        {
            SessionState.SetBool(Key, false);
            Debug.LogException(exception);
            if (!SessionState.GetBool(Key + ".Visual", false)) EditorApplication.Exit(1);
        }
    }

    static void Require(bool result, string message)
    {
        if (!result) throw new InvalidOperationException("HOUSE_MOM_FAIL " + message);
        Debug.Log("HOUSE_MOM_OK " + message);
    }

    static void CheckClock()
    {
        var clock = new PlanterCountdown();
        Require(clock.Current == PlanterCountdown.Phase.Waiting && clock.Remaining == 300 && !clock.IsExpired,
            "a new countdown waits at 05:00");
        const double start = 100;
        double playingAt = start + clock.reactionSeconds + clock.messageSeconds + clock.revealSeconds + clock.dockingSeconds + .01;
        clock.Tick(start);
        clock.Tick(playingAt);
        Require(clock.Current == PlanterCountdown.Phase.Playing && clock.Remaining == 300,
            "the introduction finishes before the five playable minutes begin");
        clock.Tick(playingAt + 299.5);
        Require(clock.Remaining == 1 && !clock.IsExpired, "natural countdown stays live until all 300 seconds elapse");
        clock.Tick(playingAt + 300.01);
        Require(clock.Remaining == 0 && clock.IsExpired, "natural 300-second expiry reaches 00:00");
        clock.Tick(playingAt + 5000);
        Require(clock.Remaining == 0 && clock.IsExpired, "natural expiry stays latched on later ticks");
        clock.Reset();
        Require(clock.Current == PlanterCountdown.Phase.Waiting && clock.Remaining == 300 && !clock.IsExpired,
            "reset restores the waiting 05:00 state");
        clock.FinishNow();
        clock.Tick(start);
        clock.Tick(start + 5000);
        Require(clock.Current == PlanterCountdown.Phase.Playing && clock.Remaining == 0 && clock.IsExpired,
            "forcing zero before the first tick stays expired");
    }

    static void SetField(object target, string name, object value) =>
        target.GetType().GetField(name, Private).SetValue(target, value);

    static T Field<T>(object target, string name) =>
        (T)target.GetType().GetField(name, Private).GetValue(target);

    static void Shot(string name)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        ScreenCapture.CaptureScreenshot(Path.GetFullPath("Logs/MomSequence-" + name + ".png"));
    }

    static IEnumerator Check()
    {
        bool visual = SessionState.GetBool(Key + ".Visual", false);
        var sequence = Object.FindFirstObjectByType<HouseMomSequence>();
        Require(sequence && sequence.enabled && sequence.planters && sequence.repair && sequence.openings && sequence.dialogue,
            "runtime house, player, entrance and dialogue references resolve");
        Require(Object.FindObjectsByType<HouseMomSequence>(FindObjectsSortMode.None).Length == 1,
            "only one arrival sequence is present");
        var kick = sequence.planters.kickoff;
        var cuts = sequence.GetComponent<HouseCutPlayer>();
        var repair = sequence.repair;
        Require(kick && kick.cat && kick.ball && cuts && !sequence.planters.Hero.IsReleased,
            "the ball, resting cat and unreleased planter share one opening");
        Require(kick.cat.IsRestingQuietly && Mathf.Abs(kick.cat.transform.position.y - sequence.planters.table.position.y) < .01f,
            "Smirk rests at tabletop height");
        var bankAsset = Resources.Load<CueBank>("GameSounds");
        foreach (var pair in new[] { (Cue.CatAnnoyed, "sfx_cat_annoyed"), (Cue.DoorUnlock, "sfx_doorlock_success"),
                     (Cue.MomSuspicious, "sfx_mom_suspicious"), (Cue.FinalScolding, "sfx_final_scolding") })
            Require(bankAsset.effects.Single(e => e.cue == pair.Item1).clip.name == pair.Item2, "sound binding " + pair.Item2);
        bool bank = false, jumped = false, tap = false;
        var eye = repair.movement.CinemachineCameraTarget.transform;
        var gaze = repair.house.viewCamera.transform;
        Render(repair.house.viewCamera, "Foot");
        var clock = sequence.countdown;
        if (visual)
            Debug.Log($"HOUSE_MOM_POSES player={sequence.playerWaitingPosition:F3} outside={sequence.momOutsidePosition:F3} inside={sequence.momInsidePosition:F3}");
        Require(sequence.MomInstance && !sequence.MomInstance.activeSelf && !sequence.ArrivalStarted,
            "Mom stays hidden before the countdown expires");
        Require(!sequence.dialogue.HasApiKey && !sequence.dialogue.IsLoading,
            "validation starts without an API key or network request");

        if (visual)
        {
            Require(sequence.dialogue.IsKeyPromptVisible && Time.timeScale == 0f && !repair.movement.enabled,
                "the upfront API modal pauses the real round and locks movement");
            float modalUntil = Time.realtimeSinceStartup + 1.2f;
            while (Time.realtimeSinceStartup < modalUntil) yield return null;
            Shot("ApiKey");
            modalUntil = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < modalUntil) yield return null;
            // Match a successful ConnectAI callback without supplying a key or contacting the API.
            SetField(sequence.dialogue, "apiReady", true);
            SetField(sequence.dialogue, "keyPrompt", false);
            modalUntil = Time.realtimeSinceStartup + 3f;
            while (sequence.dialogue.IsKeyPromptVisible && Time.realtimeSinceStartup < modalUntil)
                yield return null;
            yield return null;
            Require(Time.timeScale > 0f && kick.InProgress, "upfront key loading resumes the opening");
        }

        bool reaction = false, message = false, reveal = false, docking = false, phoneCaptured = false;
        MomHouseState pouring = null;
        float deadline = Time.realtimeSinceStartup + 32f;
        while (clock.Current != PlanterCountdown.Phase.Playing && Time.realtimeSinceStartup < deadline)
        {
            if (kick.InProgress && Vector3.Distance(gaze.position, eye.position) > .001f)
                throw new InvalidOperationException("Kickoff left first person at " + gaze.position);
            if (!kick.Hit && Field<float>(kick, "elapsed") >= 1 &&
                Vector3.Angle(gaze.forward, kick.ball.position - gaze.position) > .1f)
                throw new InvalidOperationException("Lost sight of the football before impact.");
            if (!sequence.planters.Hero.IsBroken && clock.Current != PlanterCountdown.Phase.Waiting)
                throw new InvalidOperationException("The countdown started before the real planter impact.");
            if (pouring == null && sequence.planters.Hero.spill.IsPouring)
                pouring = HouseMomStateCapture.Capture(sequence.planters, repair, sequence.openings,
                    null, Vector3.zero, false, false);
            if (!tap && Field<float>(kick, "elapsed") >= .5f)
            {
                tap = true;
                Render(repair.house.viewCamera, "Tap");
                CompareBall(kick);
            }
            if (kick.Rebounded && !kick.Hit && !bank)
            {
                bank = true;
                Render(repair.house.viewCamera, "Wall");
            }
            if (sequence.planters.Hero.IsBroken && !jumped && kick.cat.transform.position.y is > .12f and < .63f)
            {
                jumped = true;
                Render(repair.house.viewCamera, "Leap");
            }
            switch (clock.Current)
            {
                case PlanterCountdown.Phase.Reaction: reaction = true; break;
                case PlanterCountdown.Phase.Message:
                    if (!phoneCaptured && (!visual || clock.Progress > .25f))
                    {
                        Shot("Phone");
                        phoneCaptured = true;
                    }
                    message = true;
                    break;
                case PlanterCountdown.Phase.Reveal: reveal = true; break;
                case PlanterCountdown.Phase.Docking: docking = true; break;
            }
            if (clock.InIntro && (repair.movement.enabled || repair.cameraBrain.enabled || !repair.house.IntroActive))
                throw new InvalidOperationException("The phone intro did not lock the player controls.");
            yield return null;
        }
        Require(sequence.planters.Hero.IsBroken && sequence.planters.IncidentOccurred,
            "the scene's automatic planter fall creates the real accident");
        Require(sequence.planters.Hero.transform.position.y < sequence.planters.table.position.y - .25f,
            "the opening pot clears the table before fracturing");
        Require(bank && kick.Hit && !kick.ball.isKinematic && kick.ball.useGravity &&
            kick.ball.GetComponent<SphereCollider>().enabled && !kick.ball.GetComponent<NavMeshObstacle>(),
            "bank shot releases a dynamic ball without a navigation obstacle at " + kick.ball.position);
        Require(jumped && kick.cat.transform.position.y < .1f, "cat jumps off and lands at " + kick.cat.transform.position);
        Require(reaction && message && reveal && docking && clock.Current == PlanterCountdown.Phase.Playing,
            "reaction, phone message, timer reveal and docking run in order");
        Require(clock.Remaining >= 299 && clock.Remaining <= 300 && !clock.IsExpired,
            "the playable countdown starts at five minutes");
        Require(repair.movement.enabled && repair.cameraBrain.enabled && !repair.house.IntroActive,
            "movement and camera resume after the phone intro");
        if (visual) Require(Cursor.lockState == CursorLockMode.Locked,
            "the gameplay cursor stays locked after the phone intro");
        Shot("Countdown");
        yield return null;
        if (SessionState.GetBool(Key + ".Interactions", false))
        {
            CheckInteractions(sequence);
            Require(pouring != null && pouring.soilOnFloor && pouring.soilInPan == 0 && pouring.soilInBin == 0,
                "snapshot during pouring survives later collection and disposal");
            yield break;
        }
        if (SessionState.GetBool(Key + ".Storage", false))
        {
            foreach (var step in HouseRepairValidation.Play(repair.house, storageOnly: true)) yield return step;
            yield break;
        }
        if (SessionState.GetBool(Key + ".Physics", false))
        {
            var physics = CheckPhysics(sequence);
            while (physics.MoveNext()) yield return null;
            yield break;
        }

        if (SessionState.GetBool(Key + ".Repair", false))
        {
            repair.Controller.StartGlueStageForTesting();
            deadline = Time.realtimeSinceStartup + 8f;
            while (repair.Controller.State != PlanterRepairState.Gluing && Time.realtimeSinceStartup < deadline)
                yield return null;
            Require(repair.Controller.State == PlanterRepairState.Gluing && !repair.movement.enabled,
                "a real glue minigame is active when the timer is forced to zero");
            // The repair shortcut may create a new hero. Let the sequence recognize that round first.
            yield return null;
            yield return null;
        }

        var suspicion = GameplaySuspicionManager.Instance;
        suspicion.ResetRound();
        suspicion.AddSuspicion(int.MaxValue, "overflow check");
        suspicion.AddSuspicion(int.MaxValue, "overflow check");
        Require(suspicion.CurrentSuspicion == int.MaxValue, "suspicion additions cannot overflow below zero");
        suspicion.ReduceSuspicion(int.MaxValue);
        suspicion.ReduceSuspicion(int.MaxValue);
        Require(suspicion.CurrentSuspicion == 0, "cleanup cannot reduce suspicion below zero");
        Require(suspicion.RecordAction("validation-arrival", 37) &&
            !suspicion.RecordAction("validation-arrival", 37) && suspicion.CurrentSuspicion == 37,
            "one-time actions are deduplicated and seed the final score");

        bool experience = SessionState.GetBool(Key + ".Experience", false);
        if (experience)
        {
            // In batch mode there is no focused GameView. Feed a single key-down to the
            // player's dynamic update, without the editor consuming it in between.
            var settings = InputSystem.settings;
            var routing = settings.editorInputBehaviorInPlayMode;
            var background = settings.backgroundBehavior;
            settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            var keyboard = InputSystem.AddDevice<Keyboard>();
            void PressF9()
            {
                if (InputState.currentUpdateType != InputUpdateType.Dynamic) return;
                InputSystem.onBeforeUpdate -= PressF9;
                keyboard.MakeCurrent();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(UnityEngine.InputSystem.Key.F9));
            }
            try
            {
                InputSystem.onBeforeUpdate += PressF9;
                deadline = Time.realtimeSinceStartup + 3f;
                while (!clock.IsExpired && Time.realtimeSinceStartup < deadline) yield return null;
                Require(clock.IsExpired, "F9 via the input system ends the playable countdown");
            }
            finally
            {
                InputSystem.onBeforeUpdate -= PressF9;
                InputSystem.RemoveDevice(keyboard);
                settings.editorInputBehaviorInPlayMode = routing;
                settings.backgroundBehavior = background;
            }
        }
        else sequence.FinishCountdownNow();
        Require(clock.Remaining == 0 && clock.IsExpired, "the public testing action immediately sets 00:00");
        deadline = Time.realtimeSinceStartup + 3f;
        while (!sequence.ArrivalStarted && Time.realtimeSinceStartup < deadline) yield return null;
        Require(sequence.ArrivalStarted && sequence.FinalSuspicion == 37 && suspicion.IsFrozen,
            "expiry captures the final gameplay suspicion once");
        suspicion.AddSuspicion(100);
        suspicion.ReduceSuspicion(100);
        Require(suspicion.FinalSuspicion == 37 && suspicion.CurrentSuspicion == 37,
            "late gameplay callbacks cannot alter the captured persona score");
        Require(!repair.Controller.IsActive && !repair.movement.enabled && !repair.cameraBrain.enabled && repair.house.IntroActive,
            "arrival aborts any repair and owns movement and camera controls");
        Require(Vector3.Distance(repair.movement.transform.position, sequence.playerWaitingPosition) < .06f,
            "the player teleports to the entrance waiting position");
        Vector3 door = (sequence.momOutsidePosition + sequence.momInsidePosition) * .5f;
        var camera = repair.house.viewCamera;
        var toDoor = door + Vector3.up * 1.45f - camera.transform.position;
        Require(Vector3.Dot(camera.transform.forward, toDoor.normalized) > .995f,
            "the fixed camera looks toward the entrance");
        Require(!sequence.MomEntered, "conversation does not begin before Mom enters");

        bool doorOpened = false, walked = false, boundsLogged = false;
        Vector3 beforeDirector = sequence.MomInstance.transform.position;
        var animator = sequence.MomInstance.GetComponentInChildren<Animator>(true);
        Require(animator && animator.runtimeAnimatorController, "the supplied Mom model and animation controller are instantiated");
        int shot = 0;
        int[] marks = { 12, 36, 52, 92 };
        deadline = Time.realtimeSinceStartup + 36f;
        while (!sequence.MomEntered && Time.realtimeSinceStartup < deadline)
        {
            if (cuts.Playing && shot < marks.Length && cuts.Frame >= marks[shot])
                Render(cuts.ShotCamera, "Lift" + marks[shot++]);
            doorOpened |= sequence.openings.Entrance.IsOpen;
            beforeDirector = sequence.MomInstance.transform.position;
            if (visual && !boundsLogged && sequence.MomInstance.activeSelf)
            {
                var renderers = sequence.MomInstance.GetComponentsInChildren<Renderer>();
                if (renderers.Length > 0)
                {
                    Bounds bounds = renderers[0].bounds;
                    foreach (var renderer in renderers.Skip(1)) bounds.Encapsulate(renderer.bounds);
                    Debug.Log($"HOUSE_MOM_BOUNDS center={bounds.center:F3} size={bounds.size:F3} height={bounds.size.y:F3} rotation={sequence.MomInstance.transform.eulerAngles:F3} scale={sequence.MomInstance.transform.lossyScale:F3}");
                    boundsLogged = true;
                }
            }
            if (sequence.MomInstance.activeSelf && animator.GetCurrentAnimatorStateInfo(0).IsName("Walk"))
            {
                if (!walked && Vector3.Distance(sequence.MomInstance.transform.position, sequence.momOutsidePosition) > .04f)
                    Render(camera, "Entrance");
                walked |= Vector3.Distance(sequence.MomInstance.transform.position, sequence.momOutsidePosition) > .04f;
            }
            yield return null;
        }
        Require(shot == marks.Length && !cuts.Playing && camera.enabled, "elevator dolly restores gameplay camera");
        Require(doorOpened && walked && sequence.MomEntered,
            "the entrance opens and Mom crosses it while the FBX Walk animation plays");
        Require(Vector3.Distance(beforeDirector, sequence.momInsidePosition) < .03f,
            "Mom reaches her inside conversation position before navigation starts");
        // AttachAgent projects the entrance position onto the walkable floor after the door closes.
        var expected = sequence.momInsidePosition;
        if (sequence.momActsInHouse)
        {
            Require(NavMesh.SamplePosition(beforeDirector, out var hit, 1.5f, MomActionDirector.HumanPath),
                "the humanoid surface reaches the inside of the door");
            var agent = sequence.MomInstance.GetComponent<NavMeshAgent>();
            Require(agent && agent.isOnNavMesh, "Mom can navigate the house after entering");
            expected = hit.position;
        }
        Require(Vector3.Distance(sequence.MomInstance.transform.position, expected) < .03f,
            $"Mom stops at her conversation position (expected {expected:F3}, actual {sequence.MomInstance.transform.position:F3})");
        if (!visual)
        {
            deadline = Time.realtimeSinceStartup + 3f;
            while (!sequence.dialogue.IsKeyPromptVisible && Time.realtimeSinceStartup < deadline) yield return null;
            Require(sequence.dialogue.IsKeyPromptVisible && !sequence.dialogue.IsConversationActive && !sequence.dialogue.IsLoading,
                "the centered API key prompt gates conversation without sending a request");
            Shot("ApiKey");
            yield return null;
        }

        // Visual mode replaces the deferred real AI start only after Mom has arrived.
        sequence.dialogue.BeginPreviewForTesting();
        yield return null;
        var conversation = sequence.dialogue.Conversation;
        Require(sequence.dialogue.IsConversationActive && conversation != null && !sequence.dialogue.IsKeyPromptVisible,
            "the editor preview starts the real conversation through the new view");
        Require(CatStaysCalm(kick.cat), "the cat stays calm during Mom's conversation");
        Require(conversation.Suspicion.InitialSuspicion == 37 && conversation.Total >= 37 && conversation.Total >= 0,
            "the conversation receives the initial mood before inspection");
        // With house actions enabled, Mom may inspect a room before asking her first question.
        deadline = Time.realtimeSinceStartup + 60f;
        while (conversation.Current == null && conversation.Ending == Ending.None && Time.realtimeSinceStartup < deadline)
            yield return null;
        Require(!sequence.dialogue.IsLoading && conversation.Current != null && conversation.Log.Count > 0,
            "Mom speaks first and waits for the player's answer without network access");
        if (experience)
        {
            var transition = CheckReturnToMenu(sequence);
            while (transition.MoveNext()) yield return null;
            yield break;
        }
        if (SessionState.GetBool(Key + ".Meter", false))
        {
            var meter = CheckMeter(sequence.dialogue);
            while (meter.MoveNext()) yield return null;
            yield break;
        }
        if (visual)
        {
            // Hold the real first question for visual review, with an editable Korean chat draft.
            Field<Queue<string>>(sequence.dialogue, "subtitles").Clear();
            SetField(sequence.dialogue, "subtitle", "엄마  ·  " + conversation.Current.Line);
            SetField(sequence.dialogue, "subtitleUntil", Time.unscaledTime + 3600f);
            SetField(sequence.dialogue, "focusChat", true);
            gameView.Focus();
            gameView.Repaint();
            yield return null;
            yield return null;
            const string sampleDraft = "엄마, 내가 먼저 설명할게…";
            // Feed the real focused IMGUI TextEditor so its native cache and rendered text agree.
            foreach (char character in sampleDraft)
            {
                gameView.SendEvent(new Event
                {
                    type = EventType.KeyDown,
                    keyCode = KeyCode.None,
                    character = character,
                    modifiers = EventModifiers.None
                });
                gameView.Repaint();
                yield return null;
            }
            yield return null;
            Require(Field<string>(sequence.dialogue, "draft") == sampleDraft,
                "native IMGUI typing commits the complete Korean chat draft");
            deadline = Time.realtimeSinceStartup + .5f;
            while (Time.realtimeSinceStartup < deadline) yield return null;
            Shot("Conversation");
            yield return null;
            yield break;
        }
        Shot("Conversation");
        yield return null;

        // Bypass subtitle reading time only, then exercise the same queued chat submission as the UI.
        Field<Queue<string>>(sequence.dialogue, "subtitles").Clear();
        SetField(sequence.dialogue, "subtitleUntil", Time.unscaledTime);
        string answer = conversation.Current.Choices.FirstOrDefault()?.Text ?? "I am sorry, Mom.";
        SetField(sequence.dialogue, "pendingText", answer);
        int before = conversation.Log.Count;
        deadline = Time.realtimeSinceStartup + 15f;
        while (conversation.Log.Count == before && Time.realtimeSinceStartup < deadline) yield return null;
        Require(conversation.Log.Skip(before).Any(line => line == "나: " + answer) && !sequence.dialogue.IsLoading,
            "the cinematic chat path accepts a player answer in offline editor preview");
        Require(!repair.movement.enabled && !repair.cameraBrain.enabled && repair.house.IntroActive,
            "the player continues waiting at the entrance during chat");
        yield return null;
        var preview = CheckCuts();
        while (preview.MoveNext()) yield return null;
    }

    static IEnumerator CheckReturnToMenu(HouseMomSequence sequence)
    {
        var preview = typeof(GameUI).GetMethod("CompositionPreview", BindingFlags.NonPublic | BindingFlags.Static);
        string Compose(string draft, string preedit, int caret, int anchor) =>
            (string)preview.Invoke(null, new object[] { draft, preedit, caret, anchor, 0 });
        Require(Compose("", "ㅇ", 0, 0) == "ㅇ" && Compose("엄", "마", 1, 1) == "엄마" &&
            Compose("엄야", "마", 1, 1) == "엄마야" && Compose("엄니", "마", 2, 1) == "엄마",
            "Hangul composition at start, end, middle and over a selection");
        var dialogue = sequence.dialogue;
        SetField(dialogue, "composition", "ㅁ");
        SetField(dialogue, "compositionFrame", Time.frameCount);
        typeof(MomCinematicDialogueView).GetMethod("OnCommittedCharacter", Private).Invoke(dialogue, new object[] { '엄' });
        Require(Field<string>(dialogue, "composition") == "ㅁ", "a late commit keeps the next syllable visible");

        var cut = sequence.GetComponent<HouseCutPlayer>();
        typeof(HouseMomSequence).GetMethod("EndRound", Private).Invoke(sequence, new object[] { Ending.Happy });
        EndingTransition fade;
        while (!(fade = Object.FindAnyObjectByType<EndingTransition>())) yield return null;
        bool darkened = false, black = false, revealed = false;
        while (fade)
        {
            float alpha = Field<float>(fade, "opacity");
            bool main = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "MainMenu";
            if (!main && alpha < 1 && (!cut || !cut.Playing || !cut.ShotCamera.enabled))
                throw new InvalidOperationException("The gameplay camera flashed before blackout.");
            if (!main && alpha > 0 && alpha < 1) darkened = true;
            if (main && alpha == 1) black = true;
            if (main && alpha > 0 && alpha < 1) revealed = true;
            yield return null;
        }
        Require(darkened && black && revealed && Object.FindAnyObjectByType<MainMenu>(),
            "last shot fades out, menu loads behind black, fade clears on the main menu");
    }

    static IEnumerator CheckMeter(MomCinematicDialogueView view)
    {
        var model = view.Conversation.Suspicion;
        var bar = Field<object>(view, "suspicionBar");
        int initial = model.Total;
        void CheckState(int delta)
        {
            Require(Field<int>(bar, "score") == model.Total && Field<Tone>(bar, "tone") == model.Tone &&
                Field<int>(bar, "delta") == delta &&
                Mathf.Abs(Field<float>(bar, "fill") - model.Total / (float)model.Limit) < .001f,
                $"meter follows AI score {model.Total}, mood {model.Tone} and change {delta}");
        }
        float until = Time.unscaledTime + 1.6f;
        while (Time.unscaledTime < until) yield return null;
        CheckState(0);
        Shot("MeterStart");
        yield return null;
        yield return null;
        model.AddContradiction(IssueId.Pot, "Test", true);
        int increase = model.Total - initial;
        Require(increase > 0, "contradiction raises suspicion");
        until = Time.unscaledTime + .52f;
        while (Time.unscaledTime < until) yield return null;
        CheckState(increase);
        Shot("MeterRise");
        yield return null;
        yield return null;
        model.Cancel(model.Contradictions.Last());
        until = Time.unscaledTime + .52f;
        while (Time.unscaledTime < until) yield return null;
        CheckState(-increase);
        Shot("MeterFall");
        yield return null;
        yield return null;
        // After inspection the opening mood no longer acts as a floor.
        for (int i = 0; i < 3; ++i) model.AddContradiction(IssueId.Pot, "Meter limit " + i, true);
        until = Time.unscaledTime + 1.6f;
        while (Time.unscaledTime < until) yield return null;
        CheckState(0);
        Shot("MeterFull");
        yield return null;
        yield return null;
    }

    // Inject only the verdict and use production dialogue, camera, pause and title transitions.
    static IEnumerator CheckOutcomes()
    {
        var cases = new[]
        {
            (Ending.Caught, 100, true), (Ending.Happy, 0, false),
            (Ending.HalfCaught, 30, true), (Ending.HalfCaught, 29, false),
            (Ending.Confession, 30, true), (Ending.Confession, 29, false)
        };
        foreach (var (verdict, score, failed) in cases)
        {
            if (verdict != Ending.Caught)
            {
                while (Object.FindAnyObjectByType<EndingTransition>()) yield return null;
                Object.FindFirstObjectByType<MainMenu>().StartGame();
                while (!Object.FindFirstObjectByType<HouseMomSequence>()) yield return null;
                yield return null;
            }
            var seq = Object.FindFirstObjectByType<HouseMomSequence>();
            seq.dialogue.autoConnect = false;
            var cuts = seq.GetComponent<HouseCutPlayer>();
            var menu = Object.FindFirstObjectByType<GameMenu>();
            if (verdict == Ending.Caught)
            {
                Render(seq.repair.house.viewCamera, "Foot");
                while (Field<float>(seq.planters.kickoff, "elapsed") < .48f) yield return null;
                Render(seq.repair.house.viewCamera, "Tap");
                while (Field<float>(seq.planters.kickoff, "elapsed") < 1.015f) yield return null;
                Render(seq.repair.house.viewCamera, "Strike");
            }
            Time.timeScale = 3;
            seq.FinishCountdownNow();
            while (!seq.dialogue.IsKeyPromptVisible) yield return null;
            seq.dialogue.BeginPreviewForTesting();
            if (verdict == Ending.Happy) Time.timeScale = 1;
            var conversation = seq.dialogue.Conversation;
            conversation.Suspicion.SetInitialSuspicion(score);
            Require(conversation.Total == score, "controlled score before the first inspection");
            typeof(MomConversation).GetMethod("End", Private).Invoke(conversation, new object[] { verdict });
            Field<Queue<string>>(seq.dialogue, "subtitles").Clear();
            SetField(seq.dialogue, "subtitleUntil", 0f);
            while (cuts && !cuts.Playing) yield return null;
            Require(cuts && !seq.dialogue.enabled && cuts.ShotCamera.transform.parent.name == (failed ? "Failure" : "Happy"),
                verdict + " at " + score + " plays " + (failed ? "failure" : "happy") + " without the chat overlay");
            menu.Open();
            yield return null;
            float frame = cuts.Frame;
            yield return null;
            Require(cuts.Frame == frame && AudioListener.pause, "pause holds the ending and its soundtrack");
            menu.Resume();
            var sources = cuts.ShotCamera.transform.parent.GetComponents<AudioSource>();
            if (!failed)
            {
                Require(cuts.happyMusic && cuts.happyMusic.name == "bgm_happy_ending" &&
                    sources.Length == 2 && sources.Any(s => s.clip.name == "HappyFoley"),
                    "happy ending has separate music and effects");
                var music = sources.Single(s => s.clip == cuts.happyMusic);
                Require(!music.loop && music.pitch == 1 && !music.ignoreListenerPause,
                    "original tempo, one play, follows game pause");
                foreach (int marker in verdict == Ending.Happy ? new[] { 58, 78, 273 } : Array.Empty<int>())
                {
                    while (cuts.Playing && cuts.Frame < marker) yield return null;
                    Require(cuts.Playing, "reached happy frame " + marker);
                    float cursor = music.timeSamples / (float)music.clip.frequency;
                    float expected = Mathf.Max(0, (cuts.Frame - 62) / 30f);
                    Debug.Log($"HAPPY_MUSIC frame={cuts.Frame:F2} cursor={cursor:F3} expected={expected:F3} dsp={AudioSettings.dspTime:F3}");
                    if (AudioSettings.dspTime > 0)
                        Require(Mathf.Abs(cursor - expected) < .1f, "music tracks the stamp, reveal and wink");
                }
            }
            else Require(sources.Length == 1 && sources[0].clip == cuts.failure.sound, "failure keeps its own track");
            while (cuts) yield return null;
            yield return null;
            Require(Object.FindFirstObjectByType<MainMenu>() && Time.timeScale == 1, verdict + " returns to title");
        }
    }

    static bool CatStaysCalm(CatRoaming cat)
    {
        var alert = cat.GetComponent<CatAlert>();
        alert.Startle();
        cat.StartleOnMissedGrab();
        string state = Field<object>(cat, "state").ToString();
        return cat.isActiveAndEnabled && alert.IsCalm && !cat.CanAttemptGrab &&
            !Field<bool>(cat, "escaping") && !Field<bool>(cat, "angerPending") &&
            state != "Fleeing" && state != "Angry" && state != "Captured" &&
            !Field<GameObject>(cat, "angerCue").activeSelf;
    }

    static IEnumerator CheckCatArrival()
    {
        foreach (string scenario in new[] { "Angry", "Fleeing", "Captured", "JumpingUp" })
        {
            if (scenario != "Angry")
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene("House");
                yield return null;
                yield return null;
            }
            var seq = Object.FindAnyObjectByType<HouseMomSequence>();
            var cat = seq.planters.kickoff.cat;
            var alert = cat.GetComponent<CatAlert>();
            var capture = cat.GetComponent<CatCapture>();
            string State() => Field<object>(cat, "state").ToString();
            float deadline = Time.realtimeSinceStartup + 15f;
            while (seq.planters.kickoff.InProgress && Time.realtimeSinceStartup < deadline) yield return null;
            cat.StartleOnMissedGrab();
            Require(State() == "Angry" && alert.IsAngry, "missed grab still triggers anger before arrival");
            if (scenario != "Angry")
                while (State() != "Fleeing" && Time.realtimeSinceStartup < deadline) yield return null;
            if (scenario == "Captured")
            {
                SetField(capture, "readyToCatch", true);
                typeof(CatCapture).GetMethod("AttemptGrab", Private).Invoke(capture, null);
            }
            if (scenario == "JumpingUp")
            {
                var table = Field<CatClimbSpot>(cat, "escapeTable");
                cat.transform.position = table.ApproachPosition;
                SetField(cat, "climbTarget", table);
                typeof(CatRoaming).GetMethod("TryBeginEscapeClimb", Private).Invoke(cat, null);
                typeof(CatRoaming).GetMethod("AdvanceState", Private).Invoke(cat, new object[] { .12f });
                cat.StartleOnMissedGrab();
            }
            Require(State() == scenario, "pre-arrival cat state " + scenario);
            seq.FinishCountdownNow();
            while (!seq.ArrivalStarted) yield return null;
            Require(!capture.enabled && CatStaysCalm(cat), "arrival cancels " + scenario);
            float until = Time.time + 1.6f;
            while (Time.time < until)
            {
                yield return null;
                if (!CatStaysCalm(cat)) throw new InvalidOperationException("Cat reacted again after " + scenario);
            }
            Require(scenario != "JumpingUp" || State() != "JumpingUp", "no renewed chase after " + scenario);
        }
    }

    // Test the production fallback without sending a network request. An empty key fails
    // locally in MomAIClient before a request is allocated.
    static void CheckChoiceMode(bool afterFailure)
    {
        var root = new GameObject("Choice fallback check");
        var view = root.AddComponent<MomCinematicDialogueView>();
        view.autoConnect = false;
        var update = typeof(MomCinematicDialogueView).GetMethod("Update", Private);
        try
        {
            view.Configure(new MomHouseState(), 60);
            view.BeginConversation();
            Require(view.IsKeyPromptVisible && !view.IsLoading, "startup offers offline play");
            typeof(MomCinematicDialogueView).GetMethod("ConnectAI", Private).Invoke(view, new object[] { "", false });
            Require(view.IsKeyPromptVisible && !string.IsNullOrEmpty(Field<string>(view, "keyError")) &&
                !view.IsLoading, "invalid key leaves offline play available");
            Question original = null;
            int spent = 0;
            if (afterFailure)
            {
                view.BeginPreviewForTesting();
                SetField(view, "previewWithoutNetwork", false);
                Require(string.IsNullOrEmpty(Field<string>(view, "apiKey")), "test uses an empty key");
                var lines = Field<Queue<string>>(view, "subtitles");
                lines.Clear();
                var accepted = view.Conversation.Current.Choices.First(a => a.Claims.Any(c => c.Object == Vocab.Sweep));
                typeof(MomCinematicDialogueView).GetMethod("ApplyAnswer", Private).Invoke(view, new object[] { accepted });
                original = view.Conversation.Current;
                spent = view.Conversation.Budget.Used;
                Require(spent == 1 && lines.Contains(original.Line) && Field<string>(view, "failedText") == null,
                    "rewrite failure preserves the scripted question and accepted answer");
                lines.Clear();
                typeof(MomCinematicDialogueView).GetMethod("SendToAI", Private).Invoke(view, new object[] { "실패 테스트" });
                SetField(view, "retry", true);
                update.Invoke(view, null);
                Require(Field<string>(view, "failedText") == "실패 테스트" && view.Conversation.Budget.Used == spent,
                    "failed answer kept for retry without spending a turn");
            }
            SetField(view, "requestChoices", true);
            update.Invoke(view, null);
            var round = view.Conversation;
            Require(view.UsingChoices && !view.IsKeyPromptVisible && !view.IsLoading &&
                round.Budget.Used == spent && (original == null || original == round.Current), "switch preserves question");
            Field<Queue<string>>(view, "subtitles").Clear();
            SetField(view, "pendingChoice", round.Current.Choices.Last());
            update.Invoke(view, null);
            Require(round.Ending == Ending.Confession && round.Budget.Used == spent + 1 && !view.IsLoading,
                "one choice completes the round without a network call");
        }
        finally
        {
            root.SetActive(false);
            Object.Destroy(root);
        }
    }

    // Use the actual House floor, opening debris, receivers and E-key targeting path.
    static void CheckInteractions(HouseMomSequence sequence)
    {
        var pots = sequence.planters;
        var repair = sequence.repair;
        var house = repair.house;
        var pan = house.dustpan;
        var bin = Object.FindObjectsByType<ItemReceiver>()
            .Single(r => r.Kind == ReceiverKind.TrashBin && r.Catalog == pan.Catalog);
        var spill = pots.Hero.spill;
        var meter = GameplaySuspicionManager.Instance;
        int before = meter.CurrentSuspicion;
        MomHouseState Snapshot() => HouseMomStateCapture.Capture(pots, repair, sequence.openings,
            null, Vector3.zero, false, false);

        void Use(Ray ray, string prompt)
        {
            Physics.SyncTransforms();
            bool focused = house.ResolveFocus(ray);
            string actual = house.FocusPrompt;
            Require(focused && actual.Contains(prompt) && house.TryInteract(ray),
                prompt + " at " + ray + " (" + actual + ")");
        }

        void AimAt(IEnumerable<Collider> targets, string prompt)
        {
            Physics.SyncTransforms();
            foreach (var target in targets.Where(c => c && c.enabled))
            foreach (var offset in new[] { Vector3.up, Vector3.right, Vector3.left, Vector3.back, Vector3.forward })
            {
                var ray = new Ray(target.bounds.center + offset * .8f, -offset);
                if (!house.ResolveFocus(ray) || !house.FocusPrompt.Contains(prompt)) continue;
                Use(ray, prompt);
                return;
            }
            throw new InvalidOperationException("No interaction ray for " + prompt + " (last: " + house.FocusPrompt + ")");
        }

        Require(Snapshot().floorShards == 9 && Snapshot().laundryExpected == 5, "all opening fragments and clothes counted");
        Require(spill.CanCollect && Snapshot().soilOnFloor && pan.Count == 0 && bin.Count == 0, "opening spill");
        AimAt(new[] { Field<BoxCollider>(house, "broom") }, "쓰레받이와 빗자루 들기");
        AimAt(GameObject.Find("Dustpan return").GetComponents<Collider>(), "쓰레받이 반납");
        AimAt(pan.GetComponents<Collider>(), "쓰레받이와 빗자루 들기");
        AimAt(spill.GetComponentsInChildren<Collider>(), "흙 담기");
        Require(Snapshot().soilInPan == 1 && Snapshot().soilInBin == 0 && pan.Count == 1 && !spill.CanCollect && !Snapshot().soilOnFloor &&
            meter.CurrentSuspicion == before, "swept one spill, reward deferred until disposal");
        var load = pan.GetItemId(0);
        AimAt(GameObject.Find("Dustpan return").GetComponents<Collider>(), "쓰레받이 반납");
        var returned = Snapshot();
        Require(!house.HoldingDustpan && returned.soilInPan == 1 && !returned.soilOnFloor && returned.soilInBin == 0 &&
            meter.CurrentSuspicion == before, "returning the loaded pan leaves the floor clean without disposal credit");
        AimAt(pan.GetComponents<Collider>(), "쓰레받이와 빗자루 들기");
        AimAt(bin.GetComponentsInChildren<Collider>(), "쓰레기통에 비우기");
        Require(Snapshot().soilInPan == 0 && Snapshot().soilInBin == 1 && pan.Count == 0 && bin.Count == 1 && bin.GetItemId(0) == load && !pan.CanTransferTo(bin) &&
            meter.CurrentSuspicion == before - 2, "soil transferred and credited once");
        AimAt(GameObject.Find("Dustpan return").GetComponents<Collider>(), "쓰레받이 반납");

        var eye = house.viewCamera.transform.position;
        var floor = GameObject.Find("Floor collision").GetComponent<Collider>();
        Ray FreeSpot(string prompt)
        {
            Physics.SyncTransforms();
            for (int i = 0; i < 12; i++)
            {
                var direction = Quaternion.Euler(0, i * 30, 0) * Vector3.forward;
                var point = eye + direction * .74f;
                point.y = floor.bounds.max.y;
                var ray = new Ray(eye, point - eye);
                if (Physics.CheckBox(point + Vector3.up * .5f, new Vector3(.27f, .49f, .27f),
                    Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore)) continue;
                if (house.ResolveFocus(ray) && house.FocusPrompt.Contains(prompt)) return ray;
            }
            throw new InvalidOperationException("No free floor near " + eye + " for " + prompt);
        }

        AimAt(pots.Hero.ceramicShards.Select(s => s.GetComponent<Collider>()), "화분 조각 줍기");
        var piece = repair.Held;
        var drop = FreeSpot("화분 조각 바닥에 놓기");
        var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
        try
        {
            var forward = Vector3.ProjectOnPlane(drop.direction, Vector3.up).normalized;
            obstacle.transform.SetPositionAndRotation(eye + forward * .9f, Quaternion.LookRotation(forward));
            obstacle.transform.localScale = new Vector3(.5f, 2.5f, .8f);
            Physics.SyncTransforms();
            Require(!house.TryInteract(drop) && repair.Held == piece && piece.IsHeld,
                "blocked floor keeps the original piece in hand");
        }
        finally
        {
            obstacle.SetActive(false);
            Object.Destroy(obstacle);
        }
        Use(drop, "화분 조각 바닥에 놓기");
        Require(floor.Raycast(drop, out var hit, house.interactionDistance) && !repair.Held &&
            Vector3.Distance(piece.GetComponent<Renderer>().bounds.center, hit.point) < .09f, "shard lands at crosshair");
        AimAt(piece.GetComponents<Collider>(), "화분 조각 줍기");
        Require(repair.Held == piece && Snapshot().heldShards == 1, "same shard recovered");
        AimAt(new[] { repair.tabletop }, "화분 조각 놓기");
        Require(repair.surface.OccupiedCount == 1 && Snapshot().tableShards == 1 && Snapshot().floorShards == 8,
            "table and remaining floor shards recorded independently");

        int index = Enumerable.Range(1, 6).Single(i => pots.At(i) == pots.OriginalBalconyPileaPot);
        var pot = pots.At(index);
        var plant = pot.plantBody;
        AimAt(new[] { pot.intactCollider }, "화분 들기");
        Use(FreeSpot("화분 바닥에 놓기"), "화분 바닥에 놓기");
        Require(!pots.Held && !pot.IsBroken && !pots.At(index), "floor pot stays intact");
        Use(new Ray(pot.transform.position + new Vector3(.7f, .46f, 0), Vector3.left), "식물 뽑기");
        Use(FreeSpot("식물 바닥에 놓기"), "식물 바닥에 놓기");
        Require(!pots.Held && Snapshot().pilea == PileaPlace.Floor, "loose plant is on the floor");
        AimAt(plant.GetComponents<Collider>(), "식물 줍기");
        Require(pots.Held == plant.transform, "same plant recovered");
        AimAt(new[] { pot.intactCollider }, "심기");
        AimAt(new[] { pot.intactCollider }, "화분 들기");
        Use(new Ray(pots.balcony[index - 1].position + Vector3.up, Vector3.down), "화분 놓기");
        Require(pots.At(index) == pot && pot.plantBody == plant && !pots.Held, "original shelf and plant restored");
        var vacuum = Object.FindAnyObjectByType<RobotVacuumDrive>();
        Require(vacuum && !vacuum.enabled && !vacuum.RanThisRound, "vacuum starts idle");
        AimAt(vacuum.GetComponents<Collider>(), "로봇청소기 켜기");
        Require(vacuum.enabled && vacuum.RanThisRound, "player started vacuum");
        AimAt(vacuum.GetComponents<Collider>(), "로봇청소기 멈추기");
        Require(!vacuum.enabled && vacuum.RanThisRound, "stopping preserves use history");
        var basket = Object.FindObjectsByType<ItemReceiver>()
            .Single(r => r.Kind == ReceiverKind.LaundryBasket && r.Catalog == pan.Catalog);
        var hangers = house.hangers.Select(h => Field<BoxCollider>(h, "target")).ToArray();
        for (int i = 0; i < 5; ++i)
        {
            AimAt(hangers, "빨래 걷기");
            if (i == 4)
            {
                var held = Snapshot();
                Require(!held.laundryHanging && held.laundryStored == 4 && !held.LaundryComplete,
                    "the last garment in hand does not count as stored");
            }
            AimAt(basket.GetComponentsInChildren<Collider>(), "빨래통에 넣기");
        }
        Require(Snapshot().LaundryComplete && Snapshot().laundryStored == 5, "all five original garments stored");
        CheckChoiceMode(false);
        CheckChoiceMode(true);
    }

    static IEnumerator CheckPhysics(HouseMomSequence sequence)
    {
        var pots = sequence.planters;
        var repair = sequence.repair;
        var player = repair.movement;
        var controller = player.GetComponent<CharacterController>();
        int failures = 0;
        void CheckFloor(BreakablePlanter shell, string label)
        {
            int offFloor = 0;
            foreach (var piece in shell.ceramicShards)
            {
                var mesh = piece.GetComponent<MeshFilter>();
                float low = mesh.sharedMesh.vertices.Min(v => mesh.transform.TransformPoint(v).y);
                if (!piece.isKinematic && Mathf.Abs(low) < .025f && piece.GetComponent<PlanterShardInteractable>().CanPickUp) continue;
                Debug.Log($"SHARD_FAIL {label} {piece.name} bottom={low:F3} center={piece.position:F3}");
                offFloor++;
            }
            Debug.Log($"SHARD_TEST {label} {shell.transform.parent.name} broken={shell.IsBroken} location={shell.transform.position:F3} missed={offFloor}");
            failures += offFloor;
        }
        CheckFloor(pots.Hero, "opening");
        Time.captureFramerate = 60;
        float capsule = controller.height;
        var center = controller.center;
        Require(Mathf.Abs(center.y - capsule * .5f) < .001f && capsule < 1.2f, "child capsule ends at the feet");
        if (Physics.SphereCast(controller.bounds.center, controller.radius, Vector3.up, out var overhead, 3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            Debug.Log($"PLAYER_OVERHEAD {overhead.collider.name} y={overhead.point.y:F3}");
        foreach (float size in new[] { 1.8f, capsule })
        {
            controller.height = size;
            controller.center = Vector3.up * (.5f * size);
            bool hitHead = false;
            float until = Time.time + .3f;
            while (Time.time < until) yield return null;
            float start = Time.time, floor = player.transform.position.y, height = 0;
            repair.inputs.JumpInput(true);
            do
            {
                yield return null;
                hitHead |= (controller.collisionFlags & CollisionFlags.Above) != 0;
                height = Mathf.Max(height, player.transform.position.y - floor);
            } while ((!controller.isGrounded || height < .01f) && Time.time < start + 1.5f);
            Debug.Log($"PLAYER_JUMP capsule={size:F2} hitHead={hitHead} height={height:F3} duration={Time.time - start:F3}");
            if (size == capsule) Require(!hitHead && height > 1.14f && height < 1.23f && Time.time - start < .66f && controller.isGrounded,
                "one press clears the intended height and lands promptly");
        }
        Time.captureFramerate = 20;
        float untilNext;
        var table = pots.table.position;
        for (int i = 0; i < 6; i++)
        {
            int index = i + 1;
            var shell = pots.At(index);
            var side = new Ray(pots.balcony[i].position + new Vector3(.55f,.14f,0), Vector3.left);
            Require(repair.house.TryInteract(side) && pots.Held &&
                repair.house.TryInteract(new Ray(table + Vector3.up * 1.25f, Vector3.down)) && pots.At(0) == shell,
                "move balcony pot to table " + index);
            if (i % 2 == 0) typeof(Home.HousePlanters).GetMethod("KnockOffTable", Private).Invoke(pots, null);
            else pots.TryFracture(0);
            untilNext = Time.time + 3;
            while (Time.time < untilNext) yield return null;
            CheckFloor(shell, "table-" + index);
            if (!shell.IsBroken) break;
        }
        pots.RestartRound();
        var balcony = Enumerable.Range(1, 6).Select(pots.At).ToArray();
        for (int i = 1; i <= 6; i++) pots.TryFracture(i);
        untilNext = Time.time + 3;
        while (Time.time < untilNext) yield return null;
        for (int i = 0; i < 6; i++) CheckFloor(balcony[i], "balcony-" + (i + 1));
        Require(failures == 0, "every ceramic shard settled on the floor and can be picked up");
    }

    static IEnumerator CheckCuts()
    {
        var sequence = Object.FindFirstObjectByType<HouseMomSequence>();
        var cuts = sequence.GetComponent<HouseCutPlayer>();
        var camera = sequence.repair.house.viewCamera;
        foreach (var cut in new[] { cuts.failure, cuts.happy })
        {
            var play = cuts.Play(cut, camera);
            Require(play.MoveNext(), "ending opens");
            var data = JsonUtility.FromJson<HouseCutPlayer.Timeline>(cut.timeline.text);
            foreach (int frame in Enumerable.Range(0, data.camera.Length))
            {
                cuts.Sample(frame);
                if (new[] { 14, 32, 58, 78, 119, 166, 204, 252, 274 }.Contains(frame))
                {
                    yield return null;
                    Render(cuts.ShotCamera, cut.timeline.name + frame);
                    foreach (var m in cuts.ShotCamera.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>())
                        Debug.Log($"POSE {cut.timeline.name} {frame} {m.name} {m.bones.First(b => b.name == "Head").position}");
                }
            }
            cuts.Stop();
            Require(camera.enabled && !cuts.Playing, "all frames sampled and camera restored for " + cut.timeline.name);
        }
    }

    static void CompareBall(HouseKickoff kick)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var lamp = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).First(l => l.type == LightType.Directional);
        Color warm = lamp.color;
        var ambient = RenderSettings.ambientMode;
        Color sky = RenderSettings.ambientSkyColor;
        var camera = new GameObject("Comparison").AddComponent<Camera>();
        camera.enabled = false;
        var sample = Object.Instantiate(kick.ball.GetComponentInChildren<MeshRenderer>().gameObject);
        try
        {
            Vector3 center = kick.cat.transform.position;
            sample.transform.position = center + new Vector3(-.24f, .11f, -.30f);
            camera.transform.position = center + new Vector3(1, .46f, -.72f);
            camera.transform.LookAt(center + new Vector3(-.10f, .10f, -.14f));
            camera.fieldOfView = 27;
            Render(camera, "CompareWarm");
            lamp.color = Color.white;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.gray;
            Render(camera, "CompareNeutral");
        }
        finally
        {
            lamp.color = warm;
            RenderSettings.ambientMode = ambient;
            RenderSettings.ambientSkyColor = sky;
            Object.Destroy(sample);
            Object.Destroy(camera.gameObject);
        }
    }

    static void Render(Camera camera, string label)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var rt = RenderTexture.GetTemporary(768, 432, 24);
        var old = RenderTexture.active;
        var target = camera.targetTexture;
        var buffer = new Texture2D(768, 432, TextureFormat.RGB24, false);
        try
        {
            camera.targetTexture = rt;
            camera.Render();
            RenderTexture.active = rt;
            buffer.ReadPixels(new Rect(0, 0, 768, 432), 0, 0);
            File.WriteAllBytes("Logs/House-" + label + ".png", buffer.EncodeToPNG());
        }
        finally
        {
            camera.targetTexture = target;
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(rt);
            Object.Destroy(buffer);
        }
    }
}
