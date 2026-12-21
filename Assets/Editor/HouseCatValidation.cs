using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using Home;
using MomsComing.CatAI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using Object = UnityEngine.Object;

// Batch-mode smoke test for House_Cat. No scene changes are saved.
[InitializeOnLoad]
public static class HouseCatValidation
{
    const string Key = "HouseCatValidation.Active";
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static IEnumerator test;
    static int last = -1;

    static HouseCatValidation() => EditorApplication.update += Tick;

    public static void Run() => RunScene("Assets/Scenes/House_Cat.unity");
    public static void RunHouse() => RunScene("Assets/Scenes/House.unity");
    public static void RunPolishing() => RunScene("Assets/Scenes/House_Polishing.unity");

    static void RunScene(string path)
    {
        if (!Application.isBatchMode) throw new InvalidOperationException("Use -batchmode -executeMethod HouseCatValidation.Run");
        EditorSceneManager.OpenScene(path);
        Debug.Log("CAT_VALIDATION " + path);
        SessionState.SetBool(Key, true);
        SessionState.SetFloat(Key+"Time", (float)EditorApplication.timeSinceStartup);
        EditorApplication.EnterPlaymode();
    }

    static void Tick()
    {
        if (!SessionState.GetBool(Key, false)) return;
        try
        {
            if (EditorApplication.timeSinceStartup - SessionState.GetFloat(Key+"Time", 0) > 240)
                throw new TimeoutException("House_Cat smoke test timed out");
            if (!EditorApplication.isPlaying || Time.time < .5f || last == Time.frameCount) return;
            last = Time.frameCount;
            test ??= Check();
            if (test.MoveNext()) return;
            SessionState.SetBool(Key,false);
            Debug.Log("HOUSE_CAT_PASS");
            EditorApplication.Exit(0);
        }
        catch (Exception ex)
        {
            SessionState.SetBool(Key,false);
            Debug.LogException(ex);
            EditorApplication.Exit(1);
        }
    }

    static T Field<T>(object obj, string key) => (T)obj.GetType().GetField(key, Private).GetValue(obj);
    static void Call(object obj, string method, params object[] args) =>
        obj.GetType().GetMethod(method, Private).Invoke(obj,args);

    static void Require(bool result, string label)
    {
        if (!result) throw new InvalidOperationException(label);
        Debug.Log("CAT_OK " + label);
    }

    static void Shot(string name, Vector3 origin, Vector3 target)
    {
        if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
        var go = new GameObject("Test camera");
        Camera cam = go.AddComponent<Camera>();
        cam.enabled = false;
        cam.nearClipPlane = .035f;
        cam.fieldOfView = 62;
        cam.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(target-origin));
        var rt = RenderTexture.GetTemporary(960,540,24);
        var prev = RenderTexture.active;
        cam.targetTexture = rt;
        cam.Render();
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        tex.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
        tex.Apply();
        File.WriteAllBytes("Logs/Cat-"+name+".png",tex.EncodeToPNG());
        RenderTexture.active = prev;
        cam.targetTexture = null;
        RenderTexture.ReleaseTemporary(rt);
        Object.DestroyImmediate(tex);
        Object.DestroyImmediate(go);
    }

    static IEnumerator Check()
    {
        var house = Object.FindAnyObjectByType<HouseInteractionController>();
        var home = house.catInteraction;
        bool polishing = house.gameObject.scene.name == "House_Polishing";
        bool integrated = polishing || house.gameObject.scene.name == "House";
        if (integrated)
        {
            Require(house.planters && house.planters.repair && house.planters.Hero &&
                !Field<MomsComing.PlanterPrototype.BreakablePlanter>(home,"planter") &&
                Object.FindObjectsByType<MomsComing.PlanterPrototype.BreakablePlanter>().Length == 7,
                "single shared planter incident and six balcony pots");
            Require(Field<Transform>(home,"serving").IsChildOf(house.viewCamera.transform) &&
                Object.FindObjectsByType<HouseInteractionController>().Length == 1, "single player and camera serving");
        }
        var cat = home.GetComponent<CatRoaming>();
        var capture = home.GetComponent<CatCapture>();
        var view = house.viewCamera.transform;
        var body = Field<Collider>(home,"body");
        var site = Field<Collider>(home,"site");
        var packet = Field<Collider>(home,"packet");
        var bin = Field<ItemReceiver>(home,"bin");
        var player = house.playerRoot.GetComponent<CharacterController>();
        Require(player.GetComponent<StarterAssets.FirstPersonController>().QuietWalkSpeed is > 0 and < 2.5f,
            "Ctrl allows a quiet approach");
        var anim = home.GetComponentInChildren<Animator>();
        Require(anim && anim.isInitialized && home.CanGather && !house.IntroActive, "initial pose and empty hand");
        foreach (string clip in new[]{"Stand","Walk","Run","Hiss","Struggle","SwingPunch","Loaf","JumpUp","JumpDown"})
            Require(anim.HasState(0,Animator.StringToHash("Base Layer."+clip)), "motion "+clip);
        var filter = new NavMeshQueryFilter { agentTypeID = 1940027, areaMask = NavMesh.AllAreas };
        var start = cat.transform.position;
        var seat=Field<Transform>(cat,"bedSpot");
        var cushion = new Pose(seat.position,seat.rotation);
        Require(Object.FindObjectsByType<CatRoaming>().Length==1 && !seat.GetComponentInParent<CatRoaming>(),
            "only the cat runs roaming AI");
        float eyeHeight = integrated ? 1f : 1.6f;
        if (integrated)
        {
            Require(Mathf.Abs(view.position.y-player.transform.position.y-1f)<.04f &&
                Mathf.Approximately(house.interactionDistance,1.5f), "eye height 1 m and reach 1.5 m");
            Call(cat,"CollectFurniture");
            var spots = Field<System.Collections.Generic.HashSet<CatClimbSpot>>(cat,"furnitureCandidates");
            Require(spots.Count==9 && spots.Any(spot=>spot.name=="PlantTable"), "lounge climb spots including table");
            int tableWeight = spots.Single(spot=>spot.name=="PlantTable").RoamWeight;
            float tableChance = (float)tableWeight / spots.Sum(spot=>spot.RoamWeight);
            Require(Mathf.Approximately(tableChance,polishing ? .45f : 1f/9f) &&
                Field<int>(cat,"climbChancePercent")==(polishing ? 80 : 60), $"table selection {tableChance:P1} and jump chance");
            if (polishing)
            {
                var vacuum = GameObject.Find("RobotVacuum").GetComponent<RobotVacuumDrive>();
                Require(!vacuum.enabled && vacuum.GetComponent<Rigidbody>().isKinematic, "vacuum parked by default");
            }
        }
        var area=Field<CatRestArea>(cat,"restArea");
        Require(area.transform==cat.transform && area.Contains(start+Vector3.right*.799f) &&
            !area.Contains(start+Vector3.right*.801f),"cat rest exclusion 0.8 m");
        float radius = integrated ? .8f : .3f;
        Require(area.ShouldStartle(start+Vector3.right*(radius-.001f)) &&
            !area.ShouldStartle(start+Vector3.right*(radius+.001f)), "normal startle boundary " + radius);
        var rings=area.GetComponentsInChildren<LineRenderer>().Where(l=>l.name.StartsWith("Rest radius")).ToArray();
        Require(rings.Length==4 && rings.All(l=>l.enabled && l.loop && Mathf.Abs(l.GetPosition(0).magnitude-.8f)<.001f),
            "game view sphere");
        Debug.Log("CAT_START "+start+" "+Field<object>(cat,"state"));
        Shot("Room",new(2.85f,eyeHeight,.48f),start+Vector3.up*.25f);
        Shot("Smirk",start+cat.transform.forward*1.14f+cat.transform.right*.8f+Vector3.up*.65f,start+Vector3.up*.22f);
        Shot("Treat",new(3.39f,1.35f,3.9f),packet.transform.position);
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            var subject = Object.Instantiate(packet.gameObject, new Vector3(0,100,0),Quaternion.identity);
            var key = new GameObject("Neutral light").AddComponent<Light>();
            key.type = LightType.Point;
            key.color = Color.white;
            key.range = 2;
            key.intensity = 1;
            key.transform.position = subject.transform.position + new Vector3(-.4f,.6f,-.6f);
            var p = subject.transform.position;
            Shot("Jar",p+new Vector3(.12f,.30f,-.34f),p+Vector3.up*.11f);
            Object.DestroyImmediate(key.gameObject);
            Object.DestroyImmediate(subject);
        }
        var route = new NavMeshPath();
        void Route(Vector3 target)
        {
            bool ok=NavMesh.CalculatePath(start,target,filter,route) && route.status==NavMeshPathStatus.PathComplete;
            Require(ok,"reachable "+target);
        }
        foreach (var t in Field<Transform[]>(cat,"floorPoints")) Route(t.position);
        foreach (var spot in Object.FindObjectsByType<CatClimbSpot>()) Route(spot.ApproachPosition);
        Route(Field<Transform>(cat,"bedSpot").position);
        Require(!NavMesh.SamplePosition(new Vector3(2,0,-4),out _,.3f,filter),"room boundary");
        float began = Time.time;
        var motion = cat.GetComponent<SmirkMotion>();
        var head = Field<Transform>(motion,"head");
        var pelvis = Field<Transform>(motion,"pelvis");
        float maxYaw = 0;
        int samples = 0;
        float maxDrift = 0;
        Vector3 previous = cat.transform.position;
        void MeasureHeading()
        {
            Vector3 step = Vector3.ProjectOnPlane(cat.transform.position-previous, Vector3.up);
            previous = cat.transform.position;
            if (step.magnitude>.00005f)
                maxDrift = Mathf.Max(maxDrift,Vector3.Angle(cat.transform.forward,step));
        }
        while (Time.time-began<1.5f)
        {
            yield return null;
            MeasureHeading();
            if (anim.IsInTransition(0) || !anim.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Walk")) continue;
            Vector3 axis = cat.transform.InverseTransformDirection(head.position - pelvis.position);
            maxYaw = Mathf.Max(maxYaw, Mathf.Abs(Mathf.Atan2(axis.x, axis.z) * Mathf.Rad2Deg));
            samples++;
        }
        Require(samples > 0 && maxYaw < 2f, $"walk centreline {maxYaw:F2} deg over {samples} samples");
        Require(Vector3.Distance(start,cat.transform.position)>.01f, "roaming movement");
        Require(maxDrift<2, $"roaming heading {maxDrift:F2} deg");
        var ball = GameObject.Find("Loose toy 1").GetComponent<Rigidbody>();
        Vector3 toy = ball.position;
        var impact = cat.GetComponent<CatMessImpact>();
        impact.PushAlong(toy - Vector3.right*.45f, toy + Vector3.right*.1f);
        began=Time.time;
        while(Time.time-began<.22f) yield return null;
        Require(ball.position.x>toy.x+.04f, "toy reacts to escape impact");

        var stateType = Field<object>(cat,"state").GetType();
        foreach (var spot in Object.FindObjectsByType<CatClimbSpot>())
        {
            cat.transform.position=spot.ApproachPosition;
            cat.transform.LookAt(new Vector3(spot.PerchPosition.x,0,spot.PerchPosition.z));
            Call(cat,"SetClimbSpot",spot);
            Call(cat,"BeginMove",Enum.Parse(stateType,"JumpingUp"),spot.PerchPosition);
            began=Time.time;
            while(Time.time-began<1.45f) yield return null;
            Require(Vector3.Distance(cat.transform.position,spot.PerchPosition)<.04f, spot.name+" jump up");
            Shot(spot.name,spot.ApproachPosition+Vector3.up*1.12f+Vector3.right*.45f,spot.PerchPosition+Vector3.up*.2f);
            Call(cat,"BeginMove",Enum.Parse(stateType,"JumpingDown"),spot.ApproachPosition);
            began=Time.time;
            while(Field<object>(cat,"state").ToString()=="JumpingDown" && Time.time-began<4f) yield return null;
            Require(Vector3.Distance(cat.transform.position,spot.ApproachPosition)<.07f,spot.name+" jump down");
        }

        void Aim(Vector3 p, Vector3 target)
        {
            player.enabled=false;
            player.transform.position=p;
            player.enabled=true;
            view.position=p+Vector3.up*eyeHeight;
            view.LookAt(target);
            Physics.SyncTransforms();
        }
        void Use(Vector3 target, string text)
        {
            var ray=new Ray(view.position, target-view.position);
            bool hit=house.ResolveFocus(ray);
            if(!hit) foreach (var h in Physics.RaycastAll(ray,2.5f))
                Debug.Log("CAT_RAY " + h.collider.name + " " + h.distance);
            Require(hit && house.FocusPrompt.Contains(text), text+" / "+house.FocusPrompt);
            Require(house.TryInteract(ray),"use "+text);
        }

        Aim(new(3.47f,.03f,3.70f),packet.transform.position);
        var serving = Field<Transform>(home,"serving");
        var jarPosition = packet.transform.position;
        Use(jarPosition,"츄르 꺼내기");
        Require(home.Held==serving && serving.gameObject.activeInHierarchy && packet.enabled,"serving in hand");
        Require(serving.Find("Pouch") && serving.Find("Fish") && serving.childCount==7,"original salmon stick");
        Shot("Serving",view.position,view.position+view.forward);
        if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            var stick=Object.Instantiate(serving.gameObject,new Vector3(0,100,0),Quaternion.identity);
            var light=new GameObject("White light").AddComponent<Light>();
            light.type=LightType.Point;
            light.range=2;
            light.color=Color.white;
            light.transform.position=stick.transform.position+new Vector3(-.4f,.6f,-.6f);
            Shot("Stick",stick.transform.position+new Vector3(.12f,.33f,-.19f),stick.transform.position);
            Object.DestroyImmediate(stick);
            Object.DestroyImmediate(light.gameObject);
        }
        Use(jarPosition,"츄르 반납");
        Require(!home.Held && !serving.gameObject.activeSelf,"return serving");
        Use(jarPosition,"츄르 꺼내기");
        cat.transform.position=new(1,0,2);
        Aim(new(1,.03f,1.48f),body.transform.position+Vector3.up*.25f);
        Use(body.bounds.center,"츄르 주기");
        Require(cat.IsEatingTreat && home.Held==null,"eat and free hand");
        Use(body.bounds.center,"지금 잡기");
        Require(house.IntroActive && !house.TryInteract(new Ray(view.position,view.forward)),"exclusive capture");
        for(int i=0;i<4;i++) Call(capture,"CollectFur");
        Require(Field<int>(capture,"collectedFur")>=8 && home.CanGather && home.Held==null,"partial gauge only");
        Call(capture,"PresentCapture",5.01f);
        Require(Field<bool>(capture,"striking"),"timeout strike");
        while(house.IntroActive)yield return null;
        Require(home.CanGather && !home.Held && Field<int>(capture,"collectedFur")==0,"failed capture reset");
        previous=cat.transform.position;
        var watchStart=previous;
        maxDrift=0;
        began=Time.time;
        while(Time.time-began<1.8f)
        {
            yield return null;
            MeasureHeading();
        }
        Require(Vector3.Distance(watchStart,cat.transform.position)>.03f && maxDrift<2,
            $"watching walks forward {maxDrift:F2} deg");

        Require(packet.enabled && packet.transform.position==jarPosition && !serving.gameObject.activeSelf,"jar stays after feeding");
        Aim(new(3.47f,.03f,3.70f),jarPosition);
        Use(jarPosition,"츄르 꺼내기");
        cat.transform.position=new(1,0,2);
        Aim(new(1,.03f,1.48f),cat.transform.position+Vector3.up*.24f);
        Use(body.bounds.center,"츄르 주기");
        Use(body.bounds.center,"지금 잡기");
        began=Time.time;
        while(Time.time-began<.60f)yield return null;
        Shot("Caught",view.position,view.position+view.forward);
        var held = view.InverseTransformPoint(cat.transform.position);
        Require(Mathf.Abs(held.z-(integrated ? .43f : .51f))<.005f, "closer hold position");
        // The struggle adds at most 1.87 cm of vertical movement.
        if (integrated) Require(Mathf.Abs(held.y-(polishing ? -.50f : -.53f))<.02f, "hold position "+held);
        Require(!rings.Any(l=>l.gameObject.activeInHierarchy),"no debug sphere while held");
        var coat=Field<SkinnedMeshRenderer>(motion,"coat");
        var baked=new Mesh();
        float depth=float.PositiveInfinity;
        float nextSample=Time.time;
        void CheckDepth()
        {
            if(Time.time<nextSample) return;
            nextSample=Time.time+.035f;
            coat.BakeMesh(baked);
            Matrix4x4 relative=view.worldToLocalMatrix*coat.transform.localToWorldMatrix;
            foreach(var v in baked.vertices) depth=Mathf.Min(depth,relative.MultiplyPoint3x4(v).z);
        }
        while(Time.time-began<2.2f)
        {
            CheckDepth();
            yield return null;
        }
        Shot("HeldClose",view.position,view.position+view.forward);
        for(int i=0;i<16;i++) Call(capture,"CollectFur");
        Require(!home.CanGather && home.Held && Field<int>(capture,"collectedFur")==30 && Field<bool>(capture,"striking"),"single reward + strike");
        began=Time.time;
        while(Time.time-began<.395f)
        {
            CheckDepth();
            yield return null;
        }
        Shot("Swipe",view.position,view.position+view.forward);
        Require(Quaternion.Angle(view.localRotation,Field<Quaternion>(capture,"cameraRestRotation"))<1f,
            "swipe keeps capture camera direction");
        while(house.IntroActive)
        {
            CheckDepth();
            yield return null;
        }
        Object.DestroyImmediate(baked);
        Require(depth>house.viewCamera.nearClipPlane,$"struggle and strike clear camera, min depth {depth:F3} m");
        Require(!home.HasEvidence && home.Held && !house.IntroActive,"release restores controls");
        var door = GameObject.Find("KidsDoor_Panel_Slab").GetComponent<Collider>();
        Aim(new Vector3(.4f,.03f,.10f),door.bounds.center);
        Use(door.bounds.center,"열기");
        Require(home.Held && door.GetComponentInParent<HouseOpening>().IsOpen,"opening a door keeps fur in hand");
        Aim(site.bounds.center + new Vector3(.62f, -.03f, -.48f),site.bounds.center);
        Shot("Hand",view.position,view.position+view.forward);
        Use(site.bounds.center,"털 놓기");
        Require(home.HasEvidence && !home.Held && !home.CanGather,"evidence present and collection blocked");
        Require(Field<GameObject>(home,"scattered").activeInHierarchy &&
            !Field<GameObject>(home,"bundle").activeInHierarchy,"floor mesh replaces held mesh");
        Shot("Scene",view.position,site.bounds.center);
        Use(site.bounds.center,"회수");
        Require(!home.HasEvidence && home.Held && !home.CanGather,"recovered once");
        Use(site.bounds.center,"털 놓기");
        Use(site.bounds.center,"회수");
        int count=bin.Count;
        Vector3 binTarget=bin.GetComponentInChildren<Collider>().bounds.center;
        Aim(new(1.22f,.03f,.24f),binTarget);
        Use(binTarget,"털 버리기");
        Require(home.CanGather && !home.HasEvidence && !home.Held && bin.Count==count,"discard does not occupy trash slot");
        cat.transform.position=new(1,0,2);
        Aim(new(1,.03f,1.05f),body.bounds.center);
        Require(cat.TryAcceptTreat(),"can collect again");
        Aim(new(1,.03f,1.48f),body.bounds.center);
        Use(body.bounds.center,"지금 잡기");
        Require(Field<int>(capture,"collectedFur")==0,"fresh attempt");
        Call(capture,"PresentCapture",5.01f);
        while(house.IntroActive)yield return null;
        Require(Field<object>(cat,"state").ToString()=="Fleeing", "no clicks causes flight");
        if (integrated)
        {
            foreach (var chase in new[]{"Fleeing","JumpingUp","JumpingDown"})
            {
                cat.transform.position=new(1,chase=="Fleeing" ? 0 : .45f,2);
                Call(cat,"EnterState",Enum.Parse(stateType,chase));
                Aim(new(1,.03f,polishing ? 1.24f : 1.38f),body.bounds.center);
                Require(!house.RefreshFocus() || !house.FocusPrompt.Contains("잡기"),chase+" beyond capture range");
                Aim(new(1,.03f,polishing ? 1.25f : 1.42f),body.bounds.center);
                Use(body.bounds.center,"지금 잡기");
                Require(house.IntroActive && !Field<bool>(cat,"escaping"),chase+" captured within range");
                Call(capture,"PresentCapture",5.01f);
                while(house.IntroActive)yield return null;
            }
        }
        Time.timeScale=3;
        Aim(new(2.85f,.03f,.48f),cat.transform.position);
        began=Time.time;
        while(Field<bool>(cat,"escaping") && Time.time-began<22f) yield return null;
        Require(!Field<bool>(cat,"escaping"),"finished chase "+Field<object>(cat,"state")+" "+cat.transform.position);
        Require(cat.transform.position.y>-.02f && cat.transform.position.z>-1.2f,"escape stays in house");
        cat.transform.SetPositionAndRotation(new Vector3(1,0,2),Quaternion.identity);
        Call(cat,"BeginMove",Enum.Parse(stateType,"Roaming"),new Vector3(1,0,3));
        typeof(CatRoaming).GetField("nextRestTime",Private).SetValue(cat,Time.time);
        Aim(new(1,.03f,1.44f),cat.transform.position);
        began=Time.time;
        while (Time.time-began<.25f) yield return null;
        if (integrated)
        {
            Require(Field<object>(cat,"state").ToString()=="Angry", "normal 0.8 m startle even while stationary");
            Aim(new(2.85f,.03f,.48f),cat.transform.position);
            while (Field<object>(cat,"state").ToString()=="Angry") yield return null;
            began=Time.time;
            while(Field<bool>(cat,"escaping") && Time.time-began<22f) yield return null;
            Require(!Field<bool>(cat,"escaping"),"finished startle "+Field<object>(cat,"state")+" "+cat.transform.position);
            cat.transform.SetPositionAndRotation(new Vector3(1,0,2),Quaternion.identity);
            Call(cat,"BeginMove",Enum.Parse(stateType,"Roaming"),new Vector3(1,0,3));
            typeof(CatRoaming).GetField("nextRestTime",Private).SetValue(cat,Time.time);
        }
        else Require(!cat.IsRestingQuietly && Field<object>(cat,"state").ToString()=="Roaming","nearby player blocks rest only");
        var first=cat.transform.position;
        Aim(new(2.85f,.03f,.48f),first);
        yield return null;
        Require(cat.IsRestingQuietly && Vector3.Distance(first,cat.transform.position)<.01f,"rest in place when player leaves");
        Require(rings.All(l=>Vector3.Distance(l.transform.position,first)<.03f),"sphere follows cat");
        began=Time.time;
        while (Time.time-began<1.5f) yield return null;
        Require(anim.GetCurrentAnimatorStateInfo(0).IsName("Base Layer.Loaf"),"loaf on living room floor");
        Shot("Rest",first+new Vector3(.58f,.93f,1.4f),first+Vector3.up*.2f);
        while (cat.IsRestingQuietly) yield return null;
        Require(Mathf.Abs(Time.time-began-8f)<.25f,"eight seconds of rest");
        began=Time.time;
        while (!cat.IsRestingQuietly) yield return null;
        Time.timeScale=1;
        Require(Time.time-began>=1.95f && Vector3.Distance(first,cat.transform.position)>.05f &&
            cushion.position==seat.position && cushion.rotation==seat.rotation,
            $"second rest {cat.transform.position} after {Time.time-began:F2}s, fixed cushion");
        var close=cat.transform.position-cat.transform.forward*.45f;
        close.y=.03f;
        Aim(close,body.bounds.center);
        Require(house.RefreshFocus() && house.FocusPrompt.Contains("지금 잡기") && house.TryInteract()
            && house.IntroActive,"quiet rest immediate capture");
        Call(capture,"PresentCapture",5.01f);
        while(house.IntroActive) yield return null;
        Time.timeScale=3;
        Aim(new(2.85f,.03f,.48f),first);
        while (!cat.IsRestingQuietly) yield return null;
        Time.timeScale=1;
        var near=cat.transform.position-cat.transform.forward*.24f;
        near.y=.03f;
        Aim(near,cat.transform.position+Vector3.up*.2f);
        yield return null;
        Require(Field<object>(cat,"state").ToString()=="Angry" && !cat.CanAttemptGrab,
            "stationary player inside 0.3 m immediately wakes and startles cat");
        began=Time.time;
        while (Time.time-began<Field<float>(cat,"angerSeconds")+.1f) yield return null;
        Require(Field<bool>(cat,"escaping"),"hiss followed by flight");
        var pan = house.dustpan.GetComponentInChildren<Collider>();
        Aim(new Vector3(-3.78f,.03f,2.05f),pan.bounds.center);
        Use(pan.bounds.center,"쓰레받이");
        Require(house.HoldingDustpan,"normal household controls after capture");
        var hook = Field<Transform>(house,"panHome").GetComponent<Collider>();
        Physics.SyncTransforms();
        Use(hook.bounds.center,"반납");
        Require(!house.HoldingDustpan,"return tools");
        var garment = house.hangers.Select(h => Field<BoxCollider>(h,"target"))
            .First(c => c.size.z>.3f);
        var target=garment.bounds.center;
        var from=target+Vector3.right*.8f;
        Require(house.TryInteract(new Ray(from,target-from)) &&
            house.HeldGarment!=HouseholdItemId.None,"take laundry");
        Physics.SyncTransforms();
        target=garment.bounds.center;
        Require(house.TryInteract(new Ray(target+Vector3.right*.8f,Vector3.left)) &&
            house.HeldGarment==HouseholdItemId.None,"hang laundry");
        if (polishing)
        {
            CheckFleeTurn(cat);
            CheckEscapeTargets(cat);
            CheckRunningJump(cat);
            CheckPlantedTable(cat,house);
        }
    }

    // The plant has its own aiming collider. It must not turn the table pot into an obstacle.
    static void CheckPlantedTable(CatRoaming cat, HouseInteractionController house)
    {
        void Set(object obj, string name, object value) => obj.GetType().GetField(name,Private).SetValue(obj,value);
        var pots = house.planters;
        var table = Field<CatClimbSpot>(cat,"escapeTable");
        var impact = Field<CatMessImpact>(cat,"messImpact");
        var slots = Field<Array>(pots,"slots");
        object Pot(int index) => slots.GetValue(index).GetType().GetField("pot").GetValue(slots.GetValue(index));
        Require(!pots.Held && !pots.At(0), "table slot free for a balcony pot");
        int from = Enumerable.Range(1,6).First(i => pots.PlantAt(i)==Foliage.Pilea);
        Set(pots,"focusedPlant",null);
        Set(pots,"focusedPot",Pot(from));
        Call(pots,"Use",house.viewCamera);
        Set(pots,"focusedSlot",slots.GetValue(0));
        Call(pots,"Use",house.viewCamera);
        Physics.SyncTransforms();
        Require(pots.At(0) && pots.PlantAt(0)==Foliage.Pilea, "planted balcony pot on table");

        CheckEscapeTargets(cat);
        var canJump = typeof(CatRoaming).GetMethod("CanJumpTo",Private);
        var wall = new GameObject("Jump blocker").AddComponent<BoxCollider>();
        wall.transform.position = Vector3.Lerp(table.ApproachPosition,table.PerchPosition,.6f) + Vector3.up*.9f;
        wall.size = new Vector3(1.2f,1.2f,.05f);
        Physics.SyncTransforms();
        Require(!(bool)canJump.Invoke(cat,new object[]{table,table.ApproachPosition}), "wall in front of plant still blocks jump");
        Object.DestroyImmediate(wall.gameObject);
        Physics.SyncTransforms();

        cat.transform.SetPositionAndRotation(table.ApproachPosition,Quaternion.identity);
        Call(cat,"StartEscape");
        Set(cat,"climbTarget",table);
        Call(cat,"AdvanceState",1f/60f);
        Require(Field<object>(cat,"state").ToString()=="JumpingUp", "take off towards planted pot");
        var shell = pots.At(0);
        for (int i=0; i<60 && Field<object>(cat,"state").ToString()=="JumpingUp"; i++)
        {
            Vector3 before = cat.transform.position;
            Call(cat,"AdvanceState",1f/60f);
            impact.CheckTable(before,cat.transform.position);
        }
        Require(shell.IsReleased && cat.transform.position.y>.6f, "land on table and knock off planted pot");
    }

    static void CheckEscapeTargets(CatRoaming cat)
    {
        var table = Field<CatClimbSpot>(cat,"escapeTable");
        Require(table && table.name=="PlantTable" && Field<int>(cat,"escapeTableChancePercent")==45,
            "escape table preference");
        var player = new Vector3(2.85f,0f,.48f);
        cat.transform.position = Field<Transform[]>(cat,"floorPoints")[0].position;
        Physics.SyncTransforms();
        Call(cat,"StartEscape");
        var canJump = typeof(CatRoaming).GetMethod("CanJumpTo",Private);
        var random = UnityEngine.Random.state;
        UnityEngine.Random.InitState(162);
        int picked = 0;
        const int trials = 500;
        for (int i = 0; i < trials; i++)
        {
            Call(cat,"ChooseEscapePath",player);
            var spot = Field<CatClimbSpot>(cat,"climbTarget");
            var path = Field<Vector3[]>(cat,"corners");
            if (!spot || !(bool)canJump.Invoke(cat,new object[]{spot,path[path.Length-1]}))
                throw new InvalidOperationException("unreachable escape jump selected");
            if (spot == table) picked++;
        }
        UnityEngine.Random.state = random;
        Require(Mathf.Abs((float)picked/trials-.45f)<.08f, $"safe escape table picks {picked}/{trials}");
        Call(cat,"ChooseEscapePath",table.ApproachPosition);
        Require(Field<CatClimbSpot>(cat,"climbTarget")!=table, "avoid player at takeoff");
    }

    static void CheckRunningJump(CatRoaming cat)
    {
        void Set(string name, object value) => typeof(CatRoaming).GetField(name,Private).SetValue(cat,value);
        string State() => Field<object>(cat,"state").ToString();
        var table = Field<CatClimbSpot>(cat,"escapeTable");
        const float dt = 1f/60f;
        Vector3 start = table.ApproachPosition - Vector3.forward * .06f;
        cat.transform.SetPositionAndRotation(start,Quaternion.identity);
        Call(cat,"StartEscape");
        Set("currentSpeed",6f);
        Set("corners",new[]{start,table.ApproachPosition});
        Set("cornerIndex",1);
        Set("climbTarget",table);
        Call(cat,"AdvanceState",dt);
        Require(State()=="JumpingUp", "take off on final running frame");
        int up = 0, down = 0;
        while (up+down<60 && (State()=="JumpingUp" || State()=="JumpingDown"))
        {
            if (State()=="JumpingUp") up++; else down++;
            Vector3 before = cat.transform.position;
            Call(cat,"AdvanceState",dt);
            if (cat.transform.position==before) throw new InvalidOperationException("stationary jump frame");
        }
        Require(up>0 && down>0 && (up+down)*dt<.65f && State()=="Fleeing",
            $"continuous escape jump {up}+{down} frames at 60 Hz");
        Vector3 landing = cat.transform.position;
        Call(cat,"AdvanceState",dt);
        Require(Vector3.Distance(landing,cat.transform.position)/dt>5f, "sprint on first frame after landing");
    }

    static void CheckFleeTurn(CatRoaming cat)
    {
        // The first corner is closer than one frame of travel. Continue along the next segment.
        void Set(string field, object value) => typeof(CatRoaming).GetField(field,Private).SetValue(cat,value);
        Vector3 start = new Vector3(1,0,2);
        cat.transform.SetPositionAndRotation(start,Quaternion.identity);
        Set("state",Enum.Parse(Field<object>(cat,"state").GetType(),"Fleeing"));
        Set("escaping",true);
        Set("currentSpeed",5f);
        Set("corners",new[]{start,start+Vector3.forward*.01f,start+Vector3.forward*.01f+Vector3.right});
        Set("cornerIndex",1);
        Call(cat,"Walk",1f/60f);
        Require(cat.transform.position.x>start.x && Field<int>(cat,"cornerIndex")==2,"carry speed through corner");
        float slowest = float.PositiveInfinity;
        for (int i=0;i<5;i++)
        {
            float x = cat.transform.position.x;
            Call(cat,"Walk",1f/60f);
            slowest = Mathf.Min(slowest,(cat.transform.position.x-x)*60f);
        }
        Require(slowest>3.39f && Vector3.Angle(cat.transform.forward,Vector3.right)<1f,
            $"continuous escape turn, minimum speed {slowest:F2} m/s");
    }
}
