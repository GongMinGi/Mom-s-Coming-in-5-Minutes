using System;
using System.Collections;
using System.IO;
using System.Linq;
using Home;
using MomsComing.PlanterPrototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

// Run on an isolated copy with -batchmode -executeMethod HousePlanterValidation.Run
[InitializeOnLoad]
public sealed class HousePlanterValidation
{
    const string Key = "HousePlanterValidation.Active";
    IEnumerator test;
    int frame = -1;

    static HousePlanterValidation()
    {
        if (Application.isBatchMode) EditorApplication.update += new HousePlanterValidation().Tick;
    }

    public static void Run() => RunScene("Assets/Scenes/House_Cat_Planters.unity");
    public static void RunHouse() => RunScene("Assets/Scenes/House.unity");
    public static void RunHouseGlue() => RunScene("Assets/Scenes/House.unity", true);

    static void RunScene(string path, bool glueShortcut = false)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
        CheckRules();
        EditorSceneManager.OpenScene("Assets/Scenes/VaseGlueMinigame.unity");
        var source = Object.FindAnyObjectByType<BreakablePlanter>();
        Check(source && source.ShardCount == 9 && source.plantBody && source.looseSoil, "VaseGlue reference");
        EditorSceneManager.OpenScene(path);
        SessionState.SetBool(Key+".Glue", glueShortcut);
        if (glueShortcut)
        {
            var controller = new SerializedObject(Object.FindAnyObjectByType<PlanterRepairController>());
            controller.FindProperty("startAtGlueStageForTesting").boolValue = true;
            controller.ApplyModifiedPropertiesWithoutUndo();
        }
        Debug.Log("PLANTER_VALIDATION " + path);
        SessionState.SetBool(Key, true);
        SessionState.SetFloat(Key + ".Start", (float)EditorApplication.timeSinceStartup);
        EditorApplication.EnterPlaymode();
    }

    static void Check(bool ok, string why)
    {
        if (!ok) throw new InvalidOperationException(why);
    }

    static void CheckRules()
    {
        var rng = new System.Random(1934);
        int[] plantSlots = new int[6], extra = new int[3];
        const int rounds = 10000;
        for (int r = 0; r < rounds; r++)
        {
            var row = PlanterRules.Balcony(rng);
            Check(row.Length == 6 && row.Count(p => p.Plant != Foliage.None) == 1, "plant count");
            int slot = Array.FindIndex(row, p => p.Plant == Foliage.Pilea && p.Pot == Ceramic.Clay);
            Check(slot >= 0, "guaranteed match");
            plantSlots[slot]++;
            for (int k = 0; k < 3; k++)
            {
                int count = row.Count(p => (int)p.Pot == k);
                Check(count >= 1, "missing ceramic");
                extra[k] += count - 1;
            }
        }
        Check(plantSlots.All(n => n > 1400 && n < 1900), "biased slot shuffle");
        Check(Math.Abs(extra[0]-3000)<300 && Math.Abs(extra[1]-13500)<400 && Math.Abs(extra[2]-13500)<400, "draws");
        Debug.Log($"BALCONY_DRAWS {string.Join("/",extra)} planted slots {string.Join("/",plantSlots)}");
        Check(PlanterRules.Compare(Ceramic.Clay,Foliage.Pilea)==TableMatch.CeramicOnly &&
              PlanterRules.Compare(Ceramic.Fluted,Foliage.Pilea)==TableMatch.Neither &&
              PlanterRules.Compare(Ceramic.Porcelain,Foliage.Broadleaf)==TableMatch.PlantOnly, "mismatch cases");
        var odds = new DetectionChances { both = 0, neither = 100 };
        Check(odds.TryRoll(TableMatch.Both,out bool hit) && !hit && odds.TryRoll(TableMatch.Neither,out hit) && hit &&
              !odds.TryRoll(TableMatch.MissingPot,out _), "unconfigured and endpoints");
    }

    static IEnumerator PlayGlueShortcut()
    {
        var repair=Object.FindAnyObjectByType<HouseRepair>();
        var glue=repair.GetComponent<PlanterGlueMinigame>();
        void CheckCollapseStart()
        {
            Check(repair.Controller.State==PlanterRepairState.Collapsing &&
                !repair.house.viewCamera.orthographic && repair.cameraBrain.enabled &&
                repair.movement.enabled && !repair.house.IntroActive &&
                repair.house.planters.Hero.ceramicShards.All(body=>!body.isKinematic),
                "first person and falling shards together at collapse start");
        }
        while (!glue.IsRunning && Time.time<6) yield return null;
        Check(glue.IsRunning && repair.Controller.State==PlanterRepairState.Gluing &&
            repair.GetComponent<PlanterRepairAssembly>().SnappedCount==9 && repair.Controller.HasGlue &&
            !repair.storage.glue.IsAvailable && !repair.movement.enabled, "start at glue stage");
        repair.Controller.StartGlueStageForTesting();
        yield return null;
        Check(repair.Controller.State==PlanterRepairState.Gluing,"restart developer test");
        repair.Controller.CancelRepair();
        while (repair.Controller.State is PlanterRepairState.Gluing or PlanterRepairState.Evaluating) yield return null;
        CheckCollapseStart();
        while(repair.Controller.IsActive) yield return null;
        Check(repair.surface.OccupiedCount==0 && repair.movement.enabled && repair.cameraBrain.enabled &&
            repair.Controller.HasGlue && glue.Outcome==PlanterGlueOutcome.Failed, "unglued collapse");
        Check(PlanterGlueMinigame.ClassifyCoverage(.3f)==PlanterGlueOutcome.Failed &&
            PlanterGlueMinigame.ClassifyCoverage(.30001f)==PlanterGlueOutcome.Glued, "30 percent threshold");
        Debug.Log("HOUSE_GLUE_START_PASS");
        var ctrl = repair.Controller;
        var assembly = repair.GetComponent<PlanterRepairAssembly>();
        var paint = repair.GetComponent<PlanterGluePaint>();
        var cam = repair.house.viewCamera;
        ctrl.StartGlueStageForTesting();
        ctrl.AbortRepair();
        yield return null;
        Check(repair.surface.OccupiedCount==9 && ctrl.TryBeginRepair(repair.surface),
            "start assembly before cancelling "+repair.surface.OccupiedCount);
        var piece=assembly.Pieces[0];
        piece.transform.position+=piece.TargetCenterWorld-piece.MeshCenterWorld;
        Check(assembly.TrySnap(piece,cam.WorldToScreenPoint(piece.TargetCenterWorld),cam),"partial assembly");
        ctrl.CancelRepair();
        CheckCollapseStart();
        while (ctrl.IsActive) yield return null;
        Check(ctrl.HasGlue && repair.surface.OccupiedCount==0 &&
            repair.house.planters.Hero.ceramicShards.All(body=>!body.isKinematic), "loose shards after Esc");
        Debug.Log("HOUSE_ASSEMBLY_CANCEL_PASS");
        foreach (float target in new[]{.05f,.42f})
        {
            ctrl.StartGlueStageForTesting();
            while (!glue.IsRunning) yield return null;
            var seams=(IList)typeof(PlanterGluePaint).GetField("samples",System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).GetValue(paint);
            var pos = seams[0].GetType().GetField("position");
            for (int turn=0; turn<6 && paint.Coverage01<target; turn++)
            {
                assembly.RotateAssembly(new Vector2(turn==0?0:60,turn==0?60:0),cam);
                for(int i=0;i<seams.Count && paint.Coverage01<target;i+=4)
                {
                    var world=assembly.AssemblyRoot.TransformPoint((Vector3)pos.GetValue(seams[i]));
                    paint.BreakStroke();
                    paint.Paint(cam.WorldToScreenPoint(world),.026f);
                }
            }
            float applied = paint.Coverage01;
            Check(applied>=target && applied<target+.15f, "test paint coverage");
            ctrl.CancelRepair();
            while(ctrl.IsActive) yield return null;
            bool shouldBreak=target<.3f;
            Check(glue.StoppedEarly && !glue.RanOutOfGlue && !ctrl.HasGlue &&
                repair.house.planters.Hero.IsBroken==shouldBreak && Mathf.Approximately(glue.FinalCoverage01,applied),
                "stop with partial glue "+applied);
            Debug.Log("HOUSE_GLUE_CANCEL_PASS "+applied+" "+glue.Outcome);
        }

        var settings = new SerializedObject(glue);
        settings.FindProperty("timeLimit").floatValue=.25f;
        settings.ApplyModifiedPropertiesWithoutUndo();
        ctrl.StartGlueStageForTesting();
        while(ctrl.IsActive) yield return null;
        Check(glue.RanOutOfGlue && !glue.StoppedEarly && !ctrl.HasGlue && repair.house.planters.Hero.IsBroken &&
            repair.house.planters.Hero.ceramicShards.All(body=>!body.isKinematic), "timeout collapse");
        Debug.Log("HOUSE_GLUE_TIMEOUT_PASS");

        // Reproduce the unload order where Cinemachine disappears before OnDisable aborts repair.
        ctrl.StartGlueStageForTesting();
        Check(ctrl.IsActive && repair.cameraBrain && !repair.cameraBrain.enabled, "repair before teardown");
        Object.Destroy(repair.cameraBrain);
        yield return null;
        Check(!repair.cameraBrain && ctrl.IsActive, "camera destroyed during repair");
        ctrl.enabled = false;
        Check(!ctrl.IsActive && !repair.house.IntroActive && repair.movement.enabled && !cam.orthographic,
            "restore surviving controls after camera brain destruction");
        Debug.Log("HOUSE_REPAIR_TEARDOWN_PASS");
    }

    void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        try
        {
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Key+".Start",0) > 180)
                throw new TimeoutException("Planter check timeout");
            if (!EditorApplication.isPlaying || Time.time < .1f || frame == Time.frameCount) return;
            frame = Time.frameCount;
            test ??= SessionState.GetBool(Key+".Glue",false) ? PlayGlueShortcut() : Play();
            if (test.MoveNext()) return;
            SessionState.SetBool(Key,false);
            Debug.Log("HOUSE_PLANTERS_PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            SessionState.SetBool(Key,false);
            Debug.LogException(ex);
            EditorApplication.Exit(1);
        }
    }

    internal static void Shot(Camera cam, string name, Vector3 eye, Vector3 target)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var pose = new Pose(cam.transform.position, cam.transform.rotation);
        var prev = RenderTexture.active;
        var old = cam.targetTexture;
        var rt = RenderTexture.GetTemporary(1152,648,24);
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        try
        {
            cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
            tex.Apply();
            File.WriteAllBytes("Logs/Planter-"+name+".png",tex.EncodeToPNG());
        }
        finally
        {
            cam.transform.SetPositionAndRotation(pose.position,pose.rotation);
            cam.targetTexture = old;
            RenderTexture.active = prev;
            Object.DestroyImmediate(tex);
            RenderTexture.ReleaseTemporary(rt);
        }
    }

    static IEnumerator Play()
    {
        var house = Object.FindAnyObjectByType<HouseInteractionController>();
        var game = house.planters;
        var hero = game.Hero;
        Check(house.catInteraction && game && hero.IsReleased, "incident launch");
        var original = hero.plantBody ? hero.plantBody :
            hero.debrisRoot.GetComponentsInChildren<Rigidbody>().Single(b => b.name.StartsWith("Broadleaf"));
        Check(original.name.StartsWith("Broadleaf") && hero.ShardCount == 9, "fixed hero");
        int[] slots = Enumerable.Range(1,6).ToArray();
        int planted = slots.Single(i => game.PlantAt(i) == Foliage.Pilea);
        int empty = slots.First(i => game.CeramicAt(i) == Ceramic.Porcelain);
        Check(game.CeramicAt(planted) == Ceramic.Clay && slots.All(i=>game.At(i).looseSoil.gameObject.activeSelf), "balcony");
        while (Time.time < 3.4f) yield return null;
        Check(hero.IsBroken && hero.transform.position.z < game.table.position.z-.5f && hero.spill.EmittedParticleCount>0,
            "hero must leave table and spill");
        Check(hero.ceramicShards.All(s=>s.GetComponent<PlanterShardInteractable>().CanPickUp) &&
            original.transform.parent == hero.debrisRoot && !original.isKinematic, "shards and loose plant");
        Check(game.InspectTable()==TableMatch.MissingPot && !game.TryRollDetection(out _), "empty table");
        Debug.Log("INCIDENT " + hero.transform.position + " ROOT " + original.position);
        Shot(house.viewCamera,"Incident",new(.58f,1.56f,2.55f),new(-.62f,.23f,4.44f));
        yield return null;
        Shot(house.viewCamera,"Balcony",new(-3.68f,1.62f,2.42f),new(-4.68f,.2f,4.65f));
        Vector3 Pos(int i) => (i == 0 ? game.table : game.balcony[i-1]).position;
        Ray Side(int i,float height) => new(Pos(i)+Vector3.up*height+Vector3.right*.55f,Vector3.left);
        Ray Above(int i) => new(Pos(i)+Vector3.up*1.25f,Vector3.down);
        void Use(Ray ray,string prompt)
        {
            Check(house.ResolveFocus(ray) && house.FocusPrompt.Contains(prompt), prompt+" got "+house.FocusPrompt+" at "+ray);
            Check(house.TryInteract(ray), "use "+prompt);
        }
        void FloorRoundTrip(string label, BreakablePlanter shell = null, Rigidbody plant = null)
        {
            var carried = game.Held;
            Check(carried && (shell || plant), "floor fixture held " + label);
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Planter floor validation";
            floor.transform.position = new Vector3(40, -.1f, 40);
            floor.transform.localScale = new Vector3(12, .2f, 12);
            var ray = new Ray(new Vector3(40, 1.6f, 40), Vector3.forward);
            GameObject obstacle = null;
            try
            {
                obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
                obstacle.transform.position = new Vector3(40, .6f, 40.9f);
                obstacle.transform.localScale = new Vector3(2, 1.2f, 2);
                Physics.SyncTransforms();
                Check(!house.TryInteract(ray) && game.Held == carried,
                    "occupied floor keeps item in hand " + label);
                obstacle.SetActive(false);
                Physics.SyncTransforms();

                Use(ray, shell ? "화분 바닥에 놓기" : "식물 바닥에 놓기");
                Check(!game.Held && !carried.IsChildOf(house.viewCamera.transform) &&
                    carried.localScale == Vector3.one && Quaternion.Angle(carried.rotation, Quaternion.identity) < .01f,
                    "floor restores real pose " + label);
                var body = shell ? shell.body : plant;
                var target = shell ? shell.intactCollider : plant.GetComponent<SphereCollider>();
                Check(body.isKinematic && !body.useGravity && target.enabled &&
                    target.bounds.min.y >= -.01f && target.bounds.min.y < .08f,
                    "floor collision and support " + label);
                if (shell)
                {
                    Check(!shell.IsBroken && !shell.IsReleased, "floor keeps pot intact " + label);
                    if (shell.plantBody)
                        Check(house.ResolveFocus(new Ray(shell.transform.position + new Vector3(.7f, .46f, 0), Vector3.left)) &&
                            house.FocusPrompt.Contains("식물 뽑기"), "floor planted leaves selectable " + label);
                }
                else Check(plant.GetComponents<Collider>().All(c => c.enabled), "floor plant colliders " + label);
                Use(new Ray(target.bounds.center + Vector3.right * .7f, Vector3.left),
                    shell ? "화분 들기" : "식물 줍기");
                Check(game.Held == carried && !target.enabled, "floor pickup same item " + label);
            }
            finally
            {
                floor.SetActive(false);
                Object.Destroy(floor);
                if (obstacle) { obstacle.SetActive(false); Object.Destroy(obstacle); }
                Physics.SyncTransforms();
            }
        }
        foreach (int i in slots)
        {
            Check(house.ResolveFocus(Side(i,.13f)) && house.FocusPrompt.Contains("화분 들기"), "body slot "+i);
            var eye = Pos(i)+new Vector3(.82f,house.gameObject.scene.name=="House" ? 1f : 1.55f,0);
            Check(house.ResolveFocus(new Ray(eye, Pos(i)+Vector3.up*.2f-eye)), "standing reach "+i);
        }
        Check(!house.ResolveFocus(new Ray(Pos(planted)+Vector3.up*4,Vector3.down)), "range");
        var leaves = game.balcony[planted-1].GetComponentInChildren<MeshCollider>();
        bool leafHit = false;
        for (int i = -6; i <= 6 && !leafHit; ++i)
        {
            if (Math.Abs(i) < 3) continue;
            var above = new Ray(Pos(planted)+Vector3.right*(i*.04f)+Vector3.up*1.45f,Vector3.down);
            leafHit = leaves.Raycast(above,out _,2.5f) && house.ResolveFocus(above) && house.FocusPrompt.Contains("식물 뽑기");
        }
        Check(leafHit, "aiming at leaves outside stem");
        Check(house.ResolveFocus(Above(empty)) && house.FocusPrompt.Contains("화분 들기"), "aiming at soil");
        foreach (var ceramic in new[] { Ceramic.Fluted, Ceramic.Porcelain })
        {
            int index = slots.First(i => game.CeramicAt(i) == ceramic);
            var shell = game.At(index);
            Use(Side(index, .14f), "화분 들기");
            FloorRoundTrip(ceramic.ToString(), shell);
            Use(Above(index), "화분 놓기");
            Check(game.At(index) == shell && !game.Held, "floor pot returns to slot " + ceramic);
        }
        var carriedPot=game.At(planted);
        var alternate=carriedPot.plantBody;
        Use(Side(planted,.14f),"화분 들기");
        var bodies=game.Held.GetComponentsInChildren<Rigidbody>();
        var relative=bodies.Select(b=>house.viewCamera.transform.InverseTransformPoint(b.transform.position)).ToArray();
        Check(bodies.Length>=11 && bodies.All(b=>b.interpolation==RigidbodyInterpolation.None),"pot interpolation");
        var start=house.playerRoot.position;
        var cameraStart=house.viewCamera.transform.position;
        house.playerRoot.position+=Vector3.right*.42f;
        float moved=Time.time+.2f;
        while(Time.time<moved)yield return null;
        Check(Vector3.Distance(cameraStart,house.viewCamera.transform.position)>.05f,"camera must move during carry check");
        for(int j=0;j<bodies.Length;j++)
            Check(Vector3.Distance(relative[j],house.viewCamera.transform.InverseTransformPoint(bodies[j].transform.position))<.002f,"carry drift "+bodies[j]);
        Debug.Log($"CARRY PASS {bodies.Length} rigidbodies, camera travel {Vector3.Distance(cameraStart,house.viewCamera.transform.position):F3} m");
        house.playerRoot.position=start;
        Shot(house.viewCamera,"Carry",new(.24f,1.54f,4.10f),Pos(0));
        Check(game.Held && alternate.transform.IsChildOf(game.Held) && !game.At(planted),"carry both");
        house.ResolveFocus(Side(empty,.14f));
        Check(!house.FocusPrompt.Contains("화분 놓기") && game.At(empty) && game.Held,
            "occupied pot cannot be swapped");
        FloorRoundTrip("Clay with Pilea", carriedPot);
        Check(alternate.transform.IsChildOf(game.Held) && !game.At(planted), "floor keeps plant in carried pot");
        Use(Above(0),"화분 놓기");
        Check(game.InspectTable()==TableMatch.CeramicOnly, "ceramic only");
        Use(Side(0,.46f),"식물 뽑기");
        Shot(house.viewCamera,"Plant",new(-3.66f,1.52f,Pos(empty).z-.46f),Pos(empty)+Vector3.up*.26f);
        Check(game.Held==alternate.transform && game.InspectTable()==TableMatch.MissingPlant && game.At(0).looseSoil.gameObject.activeSelf, "uproot");
        house.ResolveFocus(Above(planted));
        Check(!house.FocusPrompt.Contains("심기") && game.Held == alternate.transform, "empty slot is not soil");
        FloorRoundTrip("Pilea", plant: alternate);
        Use(Above(empty),"심기");
        Check(game.At(empty).plantBody==alternate && !game.Held,"same plant in different pot");

        Vector3 center=original.GetComponent<SphereCollider>().bounds.center;
        Ray rootRay=default;
        bool reachable=false;
        for(int i=0;i<12;i++)
        {
            Vector3 eye=center+Vector3.up*1.28f+Quaternion.Euler(0,i*30,0)*Vector3.forward*.52f;
            rootRay=new Ray(eye,center-eye);
            if(house.ResolveFocus(rootRay) && house.FocusPrompt.Contains("식물 줍기")) {reachable=true;break;}
        }
        Check(reachable, "loose root inaccessible");
        Use(rootRay,"식물 줍기");
        house.ResolveFocus(Side(empty,.14f));
        Check(!house.FocusPrompt.Contains("심기") && game.At(empty).plantBody == alternate &&
            game.Held==original.transform, "occupied plant cannot be replaced");
        FloorRoundTrip("Broadleaf", plant: original);
        Use(Above(0),"심기");
        Check(game.At(0).plantBody==original && game.InspectTable()==TableMatch.Both, "full match");
        Shot(house.viewCamera,"Restored",new(.44f,1.58f,3.47f),Pos(0)+Vector3.up*.36f);
        Check(!game.TryRollDetection(out _),"chance deferred");
        Use(Side(0,.12f),"화분 들기");
        Check(game.InspectTable()==TableMatch.MissingPot, "in hand not counted");
        Use(Above(planted),"화분 놓기");

        int bare=slots.First(i=>game.PlantAt(i)==Foliage.None);
        var dry=game.At(bare);
        var full=game.At(empty);
        Check(game.TryFracture(bare) && !game.TryFracture(bare) && game.TryFracture(empty), "external fracture");
        float until=Time.time+2;
        while(Time.time<until) yield return null;
        Check(!dry.plantBody && dry.spill.EmittedParticleCount>0 && dry.ceramicShards.All(b=>!b.isKinematic), "soil-only spill");
        Check(alternate.transform.parent==full.debrisRoot && !alternate.isKinematic, "replanted plant released");
        Check(!game.TryRepairAt(hero,planted) && game.TryRepairAt(hero,0) && !hero.plantBody &&
            game.InspectTable()==TableMatch.MissingPlant &&
            game.At(planted).plantBody==original && original.transform.parent==game.At(planted).transform, "repair must not steal plant");
        Use(Side(planted,.46f),"식물 뽑기");
        Use(Above(0),"심기");
        Check(game.InspectTable()==TableMatch.Both, "replant after repair");
        Use(Side(0,.46f),"식물 뽑기");
        game.RestartRound();
        yield return null;
        Check(game.Hero!=hero && game.Hero.IsReleased && !game.Held && slots.Count(i=>game.PlantAt(i)!=Foliage.None)==1 &&
            Object.FindObjectsByType<BreakablePlanter>().Length==7, "restart");
        foreach(var step in HouseRepairValidation.Play(house)) yield return step;
    }
}
