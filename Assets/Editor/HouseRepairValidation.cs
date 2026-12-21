using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Home;
using MomsComing.PlanterPrototype;
using UnityEngine;
using static HousePlanterValidation;

internal static class HouseRepairValidation
{
    static void Require(bool ok, string what)
    {
        if(!ok) throw new InvalidOperationException("STORAGE FAIL "+what);
    }

    public static IEnumerable Play(HouseInteractionController house)
    {
        var p=house.planters;
        var r=p.repair;
        var store=r.storage;
        var bottle=store.glue;
        var cam=house.viewCamera;
        var ctrl=r.Controller;
        var tray=r.surface;
        Require(store.panels.Length==18 && store.spots.Length==6 && !ctrl.HasGlue,"configuration");
        foreach(var door in store.panels)
        {
            var panel=door.panels[0];
            var box=panel.part.GetComponent<BoxCollider>();
            var front=panel.part.TransformDirection(Vector3.down);
            var eye=box.bounds.center+front*1.08f;
            eye.y=1.58f;
            var ray=new Ray(eye,box.bounds.center-eye);
            Require(!door.IsOpen && house.TryInteract(ray) && door.IsOpen,"open "+door.name+" "+eye+" "+house.FocusPrompt);
            door.SetOpen(true,true);
            Physics.SyncTransforms();
            var center=box.bounds.center;
            eye=center+panel.part.TransformDirection(Vector3.down)*.35f;
            Require(house.TryInteract(new Ray(eye,center-eye)) && !door.IsOpen,"close "+door.name);
            door.SetOpen(false,true);
            Physics.SyncTransforms();
        }
        var all=new int[6];
        for(int k=0;k<150;k++)
        {
            store.ResetRound();
            int i=Array.FindIndex(store.spots,s=>s.opening==store.HidingPlace);
            if(all[i]++!=0) continue;
            var d=store.HidingPlace;
            var front=d.transform.TransformDirection(Vector3.down);
            var eye=d.GetComponent<BoxCollider>().bounds.center+front*1.05f;
            eye.y=1.58f;
            Physics.SyncTransforms();
            Vector3 Center()=>bottle.pickupCollider.bounds.center;
            Require(!store.CanCollect && (!house.ResolveFocus(new Ray(eye,Center()-eye)) || !house.FocusPrompt.Contains("본드")), "closed "+i);
            d.Open();
            while(d.IsMoving) yield return null;
            Physics.SyncTransforms();
            var ray=new Ray(eye,Center()-eye);
            Require(house.ResolveFocus(ray) && house.FocusPrompt.Contains("본드 줍기"),"glue "+i+" "+house.FocusPrompt+" "+eye+" "+Center());
            Shot(cam,"Glue"+i,eye,Center());
            Require(house.TryInteract(ray) && ctrl.HasGlue && !bottle.IsAvailable && !bottle.TryCollect(),"collect "+i);
        }
        Require(all.All(n=>n>0),"distribution");
        Debug.Log("STORAGE PASS 18 toggles, closed/open glue, draws "+string.Join("/",all));
        store.HidingPlace.SetOpen(true,true);
        Physics.SyncTransforms();
        var point=bottle.pickupCollider.bounds.center;
        var origin=point+store.HidingPlace.transform.parent.TransformDirection(Vector3.down)*.92f;
        origin.y=1.58f;
        Require(house.TryInteract(new Ray(origin,point-origin)) && ctrl.HasGlue,"round pickup");
        var hero=p.Hero;
        Require(hero.IsBroken,"hero");
        var table=r.tabletop.bounds.center;
        var tableEye=table+new Vector3(0,.86f,-1.04f);
        var tableRay=new Ray(tableEye,table-tableEye);
        var home=house.catInteraction;
        bool integrated=house.gameObject.scene.name=="House";
        Ray siteRay=default;
        if(integrated)
        {
            // Put evidence down first. Its pickup trigger must not hide the shards.
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
            var site=(Collider)home.GetType().GetField("site",flags).GetValue(home);
            siteRay=new Ray(site.bounds.center+Vector3.up*1.25f,Vector3.down);
            home.GetType().GetMethod("Award",flags).Invoke(home,null);
            Require(house.TryInteract(siteRay) && home.HasEvidence && !home.Held,"fur at actual incident");
        }
        var shards=hero.ceramicShards.Select(b=>b.GetComponent<PlanterShardInteractable>()).ToList();
        for(int k=0;k<9;k++)
        {
            bool found=false;
            foreach(var candidate in shards)
            {
                var target=candidate.GetComponent<Collider>().bounds.center;
                for(int a=0;a<12;a++)
                {
                    var eye=target+Quaternion.Euler(0,a*30,0)*Vector3.back*.7f;
                    eye.y=1.58f;
                    var ray=new Ray(eye,target-eye);
                    if(!house.ResolveFocus(ray)||!house.FocusPrompt.Contains("조각 줍기"))continue;
                    var saved=new Pose(cam.transform.position,cam.transform.rotation);
                    cam.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                    if(house.TryInteract())
                    {
                        Require(r.Held && r.Held.IsHeld && r.Held.planter==hero && r.Held.Body.interpolation==RigidbodyInterpolation.None,"ray pickup");
                        if(k==0)Shot(cam,"Shard",eye,target);
                        found=true;
                    }
                    cam.transform.SetPositionAndRotation(saved.position,saved.rotation);
                    if(found)break;
                }
                if(found)break;
            }
            Require(found && shards.Remove(r.Held),"aim shard "+k);
            Require(house.TryInteract(tableRay) && tray.OccupiedCount==k+1 && !r.Held,"store "+k+" "+house.FocusPrompt);
        }
        Shot(cam,"Pieces",tableEye,table);
        if(integrated)
        {
            Require(house.TryInteract(siteRay) && home.Held,"recover fur before repair");
            Require(!house.TryInteract(tableRay) && !r.CanStart && home.Held,"fur occupies shared hand");
            Require(house.TryInteract(siteRay) && home.HasEvidence && !home.Held,"return fur before repair");
        }
        Require(house.ResolveFocus(tableRay) && r.CanStart && r.TryStart(),"enter repair");
        var assembly=r.GetComponent<PlanterRepairAssembly>();
        Require(assembly.CollectedCount==9 && !r.cameraBrain.enabled && cam.orthographic,"start");
        ctrl.CancelRepair();
        yield return null;
        Require(tray.OccupiedCount==9 && ctrl.HasGlue && !ctrl.IsActive && r.cameraBrain.enabled,"cancel");
        Require(house.ResolveFocus(tableRay) && r.TryStart(),"resume");
        yield return null;
        Shot(cam,"Assembly",cam.transform.position,cam.transform.position+cam.transform.forward);
        var input=r.GetComponent<PlanterRepairInput>();
        var pointer=typeof(PlanterRepairInput).GetMethod("HandlePointer",BindingFlags.NonPublic|BindingFlags.Instance);
        void Pointer(Vector2 xy,bool down,bool up)=>pointer.Invoke(input,new object[]{xy,Vector2.zero,down,up,false});
        for(int i=0;i<9;i++)
        {
            var piece=assembly.Pieces.First(a=>!a.IsSnapped);
            Vector2 from=cam.WorldToScreenPoint(piece.MeshCenterWorld);
            Pointer(from,true,false);
            var selected=assembly.Pieces.SingleOrDefault(a=>a.transform.parent==assembly.DraggingRoot);
            Require(selected,"select "+i+" "+from);
            Vector2 to=cam.WorldToScreenPoint(selected.TargetCenterWorld);
            Pointer(from+to-(Vector2)cam.WorldToScreenPoint(selected.MeshCenterWorld),false,true);
            Require(assembly.SnappedCount==i+1,"snap "+i);
        }
        var glue=r.GetComponent<PlanterGlueMinigame>();
        var paint=r.GetComponent<PlanterGluePaint>();
        Require(ctrl.State==PlanterRepairState.Gluing,"glue state");
        while(!glue.IsRunning)yield return null;
        Require(GameObject.Find("PlanterGlueHUD (runtime)") && GameObject.Find("Bottle cursor"),"glue HUD");
        var seams=(IList)typeof(PlanterGluePaint).GetField("samples",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(paint);
        Require(seams.Count>300,"seams "+seams.Count);
        var pos=seams[0].GetType().GetField("position");
        var covered=seams[0].GetType().GetField("covered");
        for(int pass=0;pass<6 && paint.Coverage01<.85f;pass++)
        {
            assembly.RotateAssembly(new Vector2(pass==0?0:60,pass==0?60:0),cam);
            for(int i=0;i<seams.Count;i+=4)
            {
                if((bool)covered.GetValue(seams[i]))continue;
                Vector3 world=assembly.AssemblyRoot.TransformPoint((Vector3)pos.GetValue(seams[i]));
                paint.BreakStroke();
                paint.Paint(cam.WorldToScreenPoint(world),.026f);
            }
            if(pass==1)Shot(cam,"Gluing",cam.transform.position,cam.transform.position+cam.transform.forward);
            yield return null;
        }
        Debug.Log($"STORAGE glue 9 drags, {seams.Count} samples, {paint.Coverage01:P1} before timeout");
        Require(paint.Coverage01>.3f,"coverage");
        while(ctrl.IsActive)yield return null;
        Require(!ctrl.HasGlue && p.At(0)==hero && !hero.IsBroken && !hero.plantBody &&
            r.movement.enabled && r.cameraBrain.enabled && !cam.orthographic && !house.IntroActive,"completion");
        Shot(cam,"Fixed",tableEye,table+Vector3.up*.15f);
        Debug.Log("STORAGE PASS repair completed "+glue.Outcome+" "+glue.FinalCoverage01);
        if(integrated)
        {
            Require(home.HasEvidence && house.TryInteract(siteRay) && home.Held,"recover fur after repair");
            Require(house.TryInteract(siteRay) && home.HasEvidence && !home.Held,"return fur after repair");
            Debug.Log("HOUSE_EVIDENCE_PASS");
        }
        Require(house.TryInteract(tableRay) && p.Held && p.Held.GetComponentsInChildren<Rigidbody>().All(
            b=>b.interpolation==RigidbodyInterpolation.None),"carry repaired pot");
        p.RestartRound();
        yield return null;
        Require(bottle.IsAvailable && !ctrl.HasGlue && !p.Held && !r.Held && tray.OccupiedCount==0,"restart after glue");

        // Verify the two other glazes use the same exterior mask, regardless of material order.
        foreach(var kind in new[]{Ceramic.Fluted,Ceramic.Porcelain})
        {
            int index=Enumerable.Range(1,6).First(i=>p.CeramicAt(i)==kind);
            var shell=p.At(index);
            Require(p.TryFracture(index),"break "+kind);
            var parts=shell.ceramicShards.Select(b=>b.GetComponent<PlanterShardInteractable>()).ToList();
            assembly.Prepare(shell,parts);
            assembly.SnapAllPiecesForTesting();
            paint.Begin(assembly,cam);
            Require(seams.Count>300 && parts.All(s=>s.GetComponentsInChildren<LineRenderer>().Length>0),"boundaries "+kind);
            Debug.Log($"STORAGE PASS {kind} exterior {seams.Count} samples");
            paint.Clear();
            assembly.Clear();
            while(shell.spill.IsPouring) yield return null;
            Require(p.TryRepairAt(shell,index),"restore "+kind);
            yield return null;
        }
    }
}
