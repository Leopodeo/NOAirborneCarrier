using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using HarmonyLib;
using NuclearOption.SavedMission;
using NuclearOption.UIStyleSystem;
using NuclearOption.Networking;

namespace AirborneCarrier
{
    internal static class Runways
    {
        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Airbase),"GetAvailableAircraft"),postfix:new HarmonyMethod(typeof(Runways),nameof(Available)));
            h.Patch(AccessTools.Method(typeof(Airbase),"CanSpawnAircraft"),postfix:new HarmonyMethod(typeof(Runways),nameof(Eligible)));
            h.Patch(AccessTools.Method(typeof(Airbase),"TrySpawnAircraft"),prefix:new HarmonyMethod(typeof(Runways),nameof(Launch)));
            h.Patch(AccessTools.Method(typeof(AirbaseMapIcon),"ClickIcon"),postfix:new HarmonyMethod(typeof(Runways),nameof(SelectStrip)));
            h.Patch(AccessTools.Method(typeof(AirbaseMapIcon),"GetInfoText"),postfix:new HarmonyMethod(typeof(Runways),nameof(StripInfo)));
            h.Patch(AccessTools.Method(typeof(AirbaseMapIcon),"GetColor"),postfix:new HarmonyMethod(typeof(Runways),nameof(StripColor)));
            h.Patch(AccessTools.Method(typeof(Airbase.Runway),"AircraftDistanceFromRunway"),postfix:new HarmonyMethod(typeof(Runways),nameof(Track)));
            // Mirage routes local and remote purchases to the same server handler.
            var buy=AccessTools.GetDeclaredMethods(typeof(Player)).FirstOrDefault(m=>m.Name.StartsWith("UserCode_CmdPurchaseAirframe_",StringComparison.Ordinal));
            h.Patch(buy??AccessTools.Method(typeof(Player),"CmdPurchaseAirframe"),prefix:new HarmonyMethod(typeof(Runways),nameof(Purchase)));
            h.Patch(AccessTools.Method(typeof(AircraftInventoryMenu),"Initialize"),postfix:new HarmonyMethod(typeof(Runways),nameof(Inventory)));
            h.Patch(AccessTools.Method(typeof(AircraftInventoryMenu),"UpdateBuyButton"),postfix:new HarmonyMethod(typeof(Runways),nameof(BuyButton)));
            h.Patch(AccessTools.Method(typeof(AircraftSelectionMenu),"SpawnPreview"),postfix:new HarmonyMethod(typeof(Runways),nameof(Preview)));
            h.Patch(AccessTools.Method(typeof(AircraftSelectionMenu),"DestroyPreviewAircraft"),prefix:new HarmonyMethod(typeof(Runways),nameof(Restore)));
            h.Patch(AccessTools.Method(typeof(AircraftSelectionMenu),"OnDestroy"),prefix:new HarmonyMethod(typeof(Runways),nameof(Restore)));
            h.Patch(AccessTools.Method(typeof(AircraftSelectionMenu),"Update"),postfix:new HarmonyMethod(typeof(Runways),nameof(Advisory)));
        }
        const float ThresholdInset=102;
        static AircraftSelectionMenu previewMenu;
        static Aircraft display;
        static CameraSelectionState camera;
        static Transform proxy,normalTarget;
        static Vector3 normalPosition;
        static float normalHeight,normalAngle,normalDistance,nextSurvey;
        static bool fixedTarget,ready;
        static string advisory;
        static void Restore(AircraftSelectionMenu __instance)
        {
            if(!ReferenceEquals(previewMenu,__instance))return;
            if(proxy&&Native.Get<Transform>(camera,"followProxy")==proxy)
            {
                proxy.localPosition=normalPosition;
                Native.Set(camera,"orbitalAngle",normalAngle);
                Native.Set(camera,"cameraDistance",normalDistance);
                Native.Set(camera,"cameraSmoothingVel",0f);
                Native.Set(camera,"fixedTarget",fixedTarget);
                if(fixedTarget)Native.Set(camera,"target",normalTarget);
            }
            Native.Set(camera,"cameraHeight",normalHeight);
            previewMenu=null;display=null;camera=null;proxy=normalTarget=null;advisory=null;
        }
        static void Preview(AircraftSelectionMenu __instance,Aircraft ___previewAircraft,Airbase ___airbase)
        {
            var a=___previewAircraft;
            if(!Plugin.IsOurs(a)||a.networked||!___airbase)return;
            a.rb.linearVelocity=Vector3.zero;
            a.rb.angularVelocity=Vector3.zero;
            a.rb.constraints=RigidbodyConstraints.FreezeAll;
            // This model shares the physics scene with the actual airbase.
            // Even child parts added after initial layer assignment must never
            // obstruct a live runway or collide with a departing player.
            foreach(var rb in a.GetComponentsInChildren<Rigidbody>(true))rb.detectCollisions=false;
            foreach(var c in a.GetComponentsInChildren<Collider>(true))c.enabled=false;
            var cam=CameraStateManager.i.selectionState;
            var anchor=Native.Get<Transform>(cam,"followProxy");
            if(!anchor)return;
            previewMenu=__instance;display=a;camera=cam;proxy=anchor;nextSurvey=0;
            normalPosition=anchor.localPosition;
            normalHeight=Native.Get<float>(cam,"cameraHeight");
            normalAngle=Native.Get<float>(cam,"orbitalAngle");
            normalDistance=Native.Get<float>(cam,"cameraDistance");
            normalTarget=Native.Get<Transform>(cam,"target");
            fixedTarget=Native.Get<bool>(cam,"fixedTarget");
            Native.Set(cam,"fixedTarget",false);
            Native.Set(cam,"target",a.transform);
            // A traffic hold must not put this visual-only model back in a small hangar.
            if(Locate(___airbase,out var start,out var rotation,out var previewStrip,out _,true))
            {
                var axis=rotation*Vector3.forward;
                var show=start+axis*265;
                if(previewStrip!=null&&Survey(show-Vector3.up*Plugin.Type.spawnOffset.y,out var hit))show=hit.point+Vector3.up*Plugin.Type.spawnOffset.y;
                a.rb.position=show;a.rb.rotation=rotation;
                a.transform.SetPositionAndRotation(show,rotation);
                proxy.position=show;
                Native.Set(cam,"orbitalAngle",rotation.eulerAngles.y-30);
            }
            Native.Set(cam,"viewDistance",213f);
            Native.Set(cam,"cameraDistance",213f);
            Native.Set(cam,"cameraHeight",.45f);
        }
        static void Advisory(AircraftSelectionMenu __instance,Airbase ___airbase,Button ___flyButton,TMP_Text ___info)
        {
            if(!ReferenceEquals(__instance,previewMenu))return;
            if(Time.unscaledTime>=nextSurvey)
            {
                nextSurvey=Time.unscaledTime+.8f;
                bool open=Locate(___airbase,out _,out var rot,out var strip,out string reason);
                if(!open&&(ready||advisory==null))Plugin.InfoLine("Runway hold / "+reason+" / "+LastObstruction);
                ready=open;
                // Leave weapon descriptions and other hover text alone.
                string text=ready?strip==null?"AIR START   /   Above field   /   "+UnitConverter.SpeedReading(145f):strip.GetName(Reversed(strip,rot))+"   "+UnitConverter.DistanceReading(strip.Length)
                    +"   Rotate at "+UnitConverter.SpeedReading(78f):"Hold   "+reason;
                string next=text+"\n"+Plugin.Type.description;
                if(___info.text==Plugin.Type.description||___info.text==advisory)___info.text=next;
                advisory=next;
            }
            if(!ready)___flyButton.interactable=false;
        }
        static bool Heavy(Airbase.Runway r)=>r!=null&&r.Start&&r.End&&r.Length>=1850&&r.GetWidth()>=39.9f&&r.IsLevel();
        internal static bool Fits(Airbase.Runway r)=>Heavy(r)&&r.Takeoff;
        internal static bool Operational(Airbase b)=>DeckLink.Allowed&&DeckLink.Joined&&Operations.LandField(b)
            &&Wing.Permitted(Plugin.Type,b.CurrentHQ);

        // Stock icons decline clicks at strips built without hangars. Give
        // just the local friendly pilot an AC-91 entry there. Never advertise
        // a working hangar to the simulation or to other aircraft.
        static bool StripIcon(Airbase field)=>field&&field.hangars.Count==0&&Operations.Local(out var pilot)&&
            pilot.HQ==field.CurrentHQ&&!pilot.AircraftSpawnPending&&(!pilot.Aircraft||pilot.Aircraft.disabled)&&Operational(field);
        static void StripInfo(AirbaseMapIcon __instance,ref string __result)
        {
            if(StripIcon(__instance.airbase))__result=__instance.airbase.SavedAirbase.DisplayName+"\nAC-91 air start";
        }
        static void StripColor(AirbaseMapIcon __instance,bool ___isSelected,ref Color __result)
        {
            if(!StripIcon(__instance.airbase))return;
            var theme=ThemeManager.Active.ColorTheme;
            __result=___isSelected?theme.MapIconFriendlySelected:theme.MapIconFriendly;
        }
        static void SelectStrip(AirbaseMapIcon __instance)
        {
            var field=__instance.airbase;
            if(!StripIcon(field)||!DynamicMap.i)return;
            DynamicMap.i.UnselectAll();
            DynamicMap.i.DeselectAllIcons();
            DynamicMap.i.SelectIcon(field);
            GameplayUI.i.SelectAirbase(field);
        }
        static bool Assigned(Player pilot)=>pilot.Aircraft&&!pilot.Aircraft.disabled
            ||Palisade.Fleet.Any(p=>p&&p.bays.Any(b=>b!=null&&b.pilot==pilot));
        static bool Purchase(Player __instance,AircraftDefinition __0)
        {
            if(!Plugin.Type||__0!=Plugin.Type)return true;
            return __instance.HQ&&DeckLink.Allowed&&Wing.Permitted(__0,__instance.HQ)
                &&!__instance.OwnsAirframe(__0,true)&&!Assigned(__instance);
        }
        static void Inventory(List<AircraftSelectionButton> ___listAircraftButtons)
        {
            // The inventory is populated from the entire catalogue. Even a
            // greyed-out button sends a reserve query when it is selected.
            if(!Plugin.Type||DeckLink.CanRequest)return;
            for(int i=___listAircraftButtons.Count-1;i>=0;i--)
            {
                var button=___listAircraftButtons[i];
                if(!button||button.definition!=Plugin.Type)continue;
                ___listAircraftButtons.RemoveAt(i);
                button.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(button.gameObject);
            }
        }
        static void BuyButton(Player ___localPlayer,AircraftDefinition ___selectedType,Button ___buyButton,TMP_Text ___buyLabel)
        {
            if(!Plugin.Type||___selectedType!=Plugin.Type||!___localPlayer||!___localPlayer.OwnsAirframe(Plugin.Type,true))return;
            ___buyButton.interactable=false;
            ___buyLabel.text=___localPlayer.PossessesReservedAirframe(Plugin.Type)?"Requisitioned":"In inventory";
        }
        static void Track(Airbase.Runway __instance,Aircraft __0,ref float __result)
        {
            if(!Plugin.IsOurs(__0)||__result==float.MaxValue||!Heavy(__instance))return;
            // The stock distance includes the full half-span. For the AC-91, even
            // centered trucks would be classified off every runway on Heartland.
            var trucks=__0.transform.TransformPoint(new Vector3(0,-13.6f,-6));
            __result=Vector3.Distance(trucks,__instance.GetNearestPoint(trucks,false));
        }
        static void Available(Airbase __instance,List<AircraftDefinition> __result)
        {
            var def=Plugin.Type;
            if(!def||__result==null)return;
            if(!Operational(__instance)){__result.Remove(def);return;}
            if(!__result.Contains(def))__result.Add(def);
        }
        static void Eligible(Airbase __instance,AircraftDefinition __0,ref bool __result)
        {
            if(Plugin.Type&&__0==Plugin.Type)__result=Locate(__instance,out _,out _,out _,out _);
        }
        static bool Launch(Airbase __instance,Player __0,AircraftDefinition __1,LiveryKey __2,Loadout __3,
            Dictionary<VehicleDefinition,FactionHQ.RuntimeSupply> __4,float __5,ref Airbase.TrySpawnResult __result)
        {
            if(!Plugin.Type||__1!=Plugin.Type)return true;
            __result=default;
            var b=__instance;var pilot=__0;
            if(!b.IsServer||!Operational(b)||!pilot||pilot.HQ!=b.CurrentHQ||Assigned(pilot)
                ||!pilot.OwnsAirframe(__1,true)||__3==null||!(__5>=0&&__5<=1))return false;
            // Reject incomplete kits here. Otherwise WeaponManager substitutes a
            // fresh default kit for a mismatched count after native loadout vetting.
            if(__3.mounts.Count!=__1.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets.Length)
            {
                Plugin.InfoLine("Runway departure delayed / Incomplete loadout, "+__3.mounts.Count+" mounts");
                return false;
            }
            if(!Locate(b,out var pos,out var rot,out var runway,out var message))
            {
                Plugin.InfoLine("Runway departure delayed / "+message);
                return false;
            }
            var plane=Spawner.i.SpawnAircraft(pilot,__1.unitPrefab,__3,__5,__2,pos.ToGlobalPosition(),rot,runway==null?rot*Vector3.forward*145:Vector3.zero,null,b.CurrentHQ,null,1,runway==null?.67f:.6f);
            if(!plane)return false;
            pilot.FlyOwnedAirframe(__1);
            if(__4!=null&&__4.Count!=0)b.CurrentHQ.WithdrawReservedVehicles(__4);
            if(runway==null)
            {
                var airborne=plane.GetComponent<Palisade>();
                airborne.sponsor=pilot;
                RunwayManifest.Attach(b,pilot,airborne);
                __result=new Airbase.TrySpawnResult(true,null,false);
                Plugin.InfoLine("Field air start / "+b.SavedAirbase.DisplayName);
                return false;
            }
            runway.SetUsageDirection(Reversed(runway,rot));
            // A destroyed AI can leave a stale head. The native departure
            // callback only pops one head, so start with our own reservation at
            // the front. Never discard an active aircraft's place.
            var queue=Native.Get<Queue<Aircraft>>(runway,"takeoffQueue");
            while(queue!=null&&queue.Count>0&&(!queue.Peek()||queue.Peek().disabled))
                runway.DequeueTakeoff(queue.Peek());
            runway.QueueTakeoff(plane);
            var carrier=plane.GetComponent<Palisade>();
            carrier.sponsor=pilot;
            carrier.departure=runway;
            RunwayManifest.Attach(b,pilot,carrier);
            __result=new Airbase.TrySpawnResult(true,null,false);
            Plugin.InfoLine("Runway departure / "+b.SavedAirbase.DisplayName+" / "+runway.Length+" m");
            return false;
        }
        static bool Survey(Vector3 p,out RaycastHit hit)
            =>Physics.Raycast(p+Vector3.up*6,Vector3.down,out hit,18,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
        static bool Reversed(Airbase.Runway r,Quaternion rotation)=>Vector3.Dot(r.GetDirection(false),rotation*Vector3.forward)<0;
        static bool Reserved(Airbase.Runway r)
        {
            if(r.occupied||r.GetLandingList().Any(x=>x&&!x.disabled))return true;
            // IsAvailableForTakeoff expects a live aircraft with an HQ. At
            // selection time no such aircraft exists, so inspect its queue.
            var queue=Native.Get<Queue<Aircraft>>(r,"takeoffQueue");
            return queue!=null&&queue.Any(x=>x&&!x.disabled);
        }
        static bool Busy(Airbase.Runway r,Airbase b)
        {
            if(Reserved(r))return true;
            var crossing=Native.Get<List<Airbase.Runway>>(r,"crossingRunways");
            if(crossing!=null&&crossing.Any(Reserved))return true;
            foreach(var a in b.CurrentHQ.GetActiveAircraft(false))
            {
                if(!a||!a.networked||a==display||a.disabled)continue;
                if(a.radarAlt<10&&r.AircraftOnRunway(a))return true;
                // Human pilots can fly an approach without requesting AI
                // clearance. Check projected threshold crossing, not merely
                // proximity to an airport or the direction the nose points.
                if(!r.Landing||!a.gearDeployed||!a.rb||a.radarAlt<4||a.radarAlt>180)continue;
                var v=a.rb.linearVelocity;
                var axis=Vector3.ProjectOnPlane(r.GetDirection(false),Vector3.up).normalized;
                float speed=Vector3.Dot(v,axis);
                if(v.y>1.5f||Mathf.Abs(speed)<30||Mathf.Abs(speed)<v.magnitude*.94f)continue;
                var toEntry=(speed<0?r.End:r.Start).position-a.transform.position;
                float time=Vector3.Dot(toEntry,axis)/speed;
                if(time<0||time>30)continue;
                var miss=toEntry-v*time;
                if(Mathf.Abs(miss.y)<85&&Mathf.Abs(Vector3.Dot(miss,Vector3.Cross(Vector3.up,axis)))<135+a.maxRadius)return true;
            }
            return false;
        }
        static bool Align(Airbase.Runway r,bool reverse,out Vector3 position,out Quaternion rotation)
        {
            position=default;rotation=Quaternion.identity;
            var direction=r.GetDirection(reverse).normalized;
            var entry=(reverse?r.End:r.Start).position+direction*ThresholdInset;
            if(!Survey(entry,out var ground)||ground.normal.y<.995f)return false;
            rotation=Quaternion.LookRotation(Vector3.ProjectOnPlane(direction,ground.normal),ground.normal);
            float high=0;
            // Match all six cast points to the same plane, including the two
            // outboard bogies on the shoulders of nominally 50 m strips.
            foreach(var section in Assets.Sections)
            {
                if(!section.key.StartsWith("GEAR.",StringComparison.Ordinal))continue;
                var wheel=ground.point+rotation*new Vector3(section.pivot.x,0,section.pivot.z);
                if(!Survey(wheel,out var sample)||sample.normal.y<.985f)return false;
                float step=sample.point.y-wheel.y;
                if(Mathf.Abs(step)>.65f)return false;
                high=Mathf.Max(high,step);
            }
            position=ground.point+ground.normal*(Plugin.Type.spawnOffset.y+high);
            return true;
        }
        static readonly Collider[] obstruction=new Collider[64];
        internal static string LastObstruction {get;private set;}
        // Outer wheels run 25.5 m from centre. At narrow fields check the
        // actual shoulders down the strip before committing to a ground start.
        static bool Shoulders(Airbase.Runway r)
        {
            if(r.GetWidth()>=49.9f)return true;
            var right=Vector3.Cross(Vector3.up,r.GetDirection(false)).normalized;
            int n=Mathf.CeilToInt(r.Length/35f);
            for(int i=0;i<=n;i++)
            {
                var at=Vector3.Lerp(r.Start.position,r.End.position,(float)i/n);
                if(!Survey(at,out var mid))return false;
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var track=mid.point+right*(25.5f*sign);
                    if(!Survey(track,out var wheel)||wheel.normal.y<.985f||
                        Mathf.Abs(wheel.point.y-mid.point.y)>.65f)return false;
                }
            }
            return true;
        }
        enum Clearance { Open, FixedObstacle, Traffic }
        static Clearance SurveyPath(Airbase.Runway r)
        {
            // Follow local runway grade in sections. Check the gear track,
            // central hull, fins and raised outer wings separately so low
            // apron fixtures under the overhang do not close the whole strip.
            int mask=PhysicsLayers.DefaultMask|PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask;
            int count=Mathf.CeilToInt(r.Length/150f);
            var first=r.Start.position;
            if(!Survey(first,out var prev)){LastObstruction="No threshold surface";return Clearance.FixedObstacle;}
            for(int i=1;i<=count;i++)
            {
                var point=Vector3.Lerp(first,r.End.position,(float)i/count);
                if(!Survey(point,out var next)){LastObstruction="Missing surface at segment "+i;return Clearance.FixedObstacle;}
                Vector3 travel=next.point-prev.point;
                if(Mathf.Abs(travel.y)>.04f*travel.magnitude){LastObstruction="Grade at segment "+i;return Clearance.FixedObstacle;}
                var face=Quaternion.LookRotation(travel);
                var center=(prev.point+next.point)*.5f;
                float half=travel.magnitude*.5f+.5f;
                var obstructionType=Clearance.Traffic;
                bool Hit(float width,float low,float top)
                {
                    int hits=Physics.OverlapBoxNonAlloc(center+face*Vector3.up*((low+top)*.5f),
                        new Vector3(width,(top-low)*.5f,half),obstruction,face,mask,QueryTriggerInteraction.Ignore);
                    if(hits==obstruction.Length)
                    {
                        Array.Clear(obstruction,0,hits);
                        LastObstruction="Crowded runway at segment "+i;
                        return true;
                    }
                    for(int j=0;j<hits;j++)
                    {
                        var c=obstruction[j];obstruction[j]=null;
                        if(!c||display&&c.transform.IsChildOf(display.transform))continue;
                        var a=c.GetComponentInParent<Aircraft>();
                        if(a&&!a.networked)continue;
                        // Terrain and permanent structures cannot clear the
                        // wings by waiting. Traffic, movable fixtures and an
                        // overflowing overlap query must still cause a hold.
                        bool terrain=c.gameObject.layer==PhysicsLayers.Statics&&!c.attachedRigidbody;
                        if(!a&&(terrain||c.GetComponentInParent<Building>()||c.GetComponentInParent<Scenery>()))
                            obstructionType=Clearance.FixedObstacle;
                        LastObstruction=$"{c.name} / layer {c.gameObject.layer} / box {width} / segment {i} of {count} / {c.bounds}";
                        Array.Clear(obstruction,j+1,hits-j-1);
                        return true;
                    }
                    return false;
                }
                if(Hit(27,1.5f,7)||Hit(67,6,32)||Hit(82,6.8f,19)||Hit(135,8.5f,19))return obstructionType;
                prev=next;
            }
            return Clearance.Open;
        }
        internal static bool Locate(Airbase b,out Vector3 position,out Quaternion rotation,out Airbase.Runway selected,out string reason,bool preview=false)
        {
            selected=null;position=default;rotation=Quaternion.identity;reason="Field unavailable";LastObstruction=null;
            if(!Operational(b))return false;
            reason=null;
            var strips=b.hangars.Count==0||b.runways==null?Array.Empty<Airbase.Runway>():b.runways;
            foreach(var r in strips.Where(Fits).OrderByDescending(x=>x.Length))
            {
                if(!Shoulders(r))continue;
                if(!preview&&Busy(r,b)){reason="Runway in use";continue;}
                var path=SurveyPath(r);
                if(path==Clearance.FixedObstacle)continue;
                if(!preview&&path==Clearance.Traffic){reason="Runway or wing path obstructed";continue;}
                bool firstReverse=r.Reversable&&r.GetDistance(r.Start).Reverse;
                for(int pass=0;pass<(r.Reversable?2:1);pass++)
                {
                    if(!Align(r,pass==0?firstReverse:!firstReverse,out position,out rotation))continue;
                    selected=r;reason=null;return true;
                }
            }
            if(reason!=null)return false;
            if(!Operations.AirSlot(b,out position,out rotation)){reason="Airspace occupied";return false;}
            reason=null;
            return true;
        }
    }

    public sealed partial class Palisade
    {
        internal Airbase.Runway departure;
        void ReleaseRunway()
        {
            if(departure==null)return;
            departure.RegisterTakeoffLeftRunway(plane);departure=null;
        }
    }
}
