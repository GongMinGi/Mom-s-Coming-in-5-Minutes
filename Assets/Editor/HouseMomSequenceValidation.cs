using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MomsComing.MomAI;
using MomsComing.PlanterPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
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
    public static void RunDuringRepair() => RunScene(true);
    [MenuItem("Tools/Mom's Coming/Preview Mom Sequence (Offline)")]
    public static void RunVisual() => RunScene(false, true);

    static void RunScene(bool duringRepair, bool visual = false)
    {
        if (!Application.isBatchMode && !visual)
            throw new InvalidOperationException("Use -batchmode -executeMethod HouseMomSequenceValidation.Run or RunDuringRepair.");
        CheckClock();
        test = null;
        lastFrame = -1;
        EditorSceneManager.OpenScene("Assets/Scenes/House_MomAdded.unity");
        var sequence = Object.FindFirstObjectByType<HouseMomSequence>();
        Require(sequence && sequence.momPrefab, "saved house scene has an arrival sequence and Mom prefab");
        sequence.promptApiKeyOnStart = visual;
        sequence.countdown.reactionSeconds = visual ? .5f : .15f;
        sequence.countdown.messageSeconds = visual ? 1.1f : .2f;
        sequence.countdown.revealSeconds = visual ? .5f : .1f;
        sequence.countdown.dockingSeconds = visual ? .5f : .1f;
        Directory.CreateDirectory("Logs");
        SessionState.SetBool(Key, true);
        SessionState.SetBool(Key + ".Repair", duringRepair);
        SessionState.SetBool(Key + ".Visual", visual);
        SessionState.SetFloat(Key + ".Started", (float)EditorApplication.timeSinceStartup);
        if (visual) ShowGameView();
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
            if (visual)
            {
                if (!gameView) ShowGameView();
                gameView.Repaint();
                EditorApplication.QueuePlayerLoopUpdate();
            }
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Key + ".Started", 0) > 150)
                throw new TimeoutException("House mom sequence validation timed out.");
            if (!EditorApplication.isPlaying || Time.frameCount < 2 || lastFrame == Time.frameCount) return;
            lastFrame = Time.frameCount;
            test ??= Check();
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
        var repair = sequence.repair;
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
            // Match a successful LoadAI callback without supplying a key or contacting the API.
            SetField(sequence.dialogue, "apiReady", true);
            SetField(sequence.dialogue, "keyPrompt", false);
            modalUntil = Time.realtimeSinceStartup + 3f;
            while ((!repair.movement.enabled || sequence.dialogue.IsKeyPromptVisible) && Time.realtimeSinceStartup < modalUntil)
                yield return null;
            Require(Time.timeScale > 0f && repair.movement.enabled && repair.cameraBrain.enabled &&
                Cursor.lockState == CursorLockMode.Locked && !repair.house.IntroActive,
                "successful upfront key loading restores the locked gameplay cursor and interaction");
        }

        bool reaction = false, message = false, reveal = false, docking = false, phoneCaptured = false;
        float deadline = Time.realtimeSinceStartup + 12f;
        while (clock.Current != PlanterCountdown.Phase.Playing && Time.realtimeSinceStartup < deadline)
        {
            if (!sequence.planters.Hero.IsBroken && clock.Current != PlanterCountdown.Phase.Waiting)
                throw new InvalidOperationException("The countdown started before the real planter impact.");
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

        sequence.FinishCountdownNow();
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
        deadline = Time.realtimeSinceStartup + 12f;
        while (!sequence.MomEntered && Time.realtimeSinceStartup < deadline)
        {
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
                walked |= Vector3.Distance(sequence.MomInstance.transform.position, sequence.momOutsidePosition) > .04f;
            yield return null;
        }
        Require(doorOpened && walked && sequence.MomEntered,
            "the entrance opens and Mom crosses it while the FBX Walk animation plays");
        Require(Vector3.Distance(beforeDirector, sequence.momInsidePosition) < .03f,
            "Mom reaches her inside conversation position before navigation starts");
        // AttachAgent projects the entrance position onto the walkable floor after the door closes.
        var expected = sequence.momInsidePosition;
        if (sequence.momActsInHouse && NavMesh.SamplePosition(beforeDirector, out var hit, 1.5f, NavMesh.AllAreas))
        {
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
        Require(conversation.Suspicion.InitialSuspicion == 37 && conversation.Total >= 37 && conversation.Total >= 0,
            "the conversation receives the frozen nonnegative suspicion floor");
        // With house actions enabled, Mom may inspect a room before asking her first question.
        deadline = Time.realtimeSinceStartup + 60f;
        while (conversation.Current == null && conversation.Ending == Ending.None && Time.realtimeSinceStartup < deadline)
            yield return null;
        Require(!sequence.dialogue.IsLoading && conversation.Current != null && conversation.Log.Count > 0,
            "Mom speaks first and waits for the player's answer without network access");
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
                gameView.SendEvent(new Event {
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
    }
}
