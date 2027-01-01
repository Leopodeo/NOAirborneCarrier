using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using NuclearOption.Networking;
using HarmonyLib;

namespace AirborneCarrier
{
    internal static partial class Operations
    {
        internal static bool Mission=>Plugin.Type&&DeckLink.Allowed&&(GameManager.gameState==GameState.SinglePlayer||GameManager.gameState==GameState.Multiplayer)
            &&GameManager.gameResolution==GameResolution.Ongoing&&Spawner.i&&GameplayUI.i;
        internal static bool Local(out Player p)
        {
            p=null;
            return Mission&&GameManager.GetLocalPlayer(out p)&&p&&p.HQ;
        }
        // A runway supplies a heading for an airborne arrival. Smaller fixed
        // fields can instead dispatch from a hangar or a vertical landing pad.
        static Airbase.Runway ReferenceStrip(Airbase field)
        {
            Airbase.Runway best=null;
            foreach(var r in field.runways??Array.Empty<Airbase.Runway>())
            {
                if(r==null||!r.Start||!r.End||(!r.Takeoff&&!r.Landing)||
                    Vector3.ProjectOnPlane(r.End.position-r.Start.position,Vector3.up).sqrMagnitude<1)continue;
                if(best==null||(r.Takeoff!=best.Takeoff?r.Takeoff:r.Length>best.Length))best=r;
            }
            return best;
        }
        internal static bool LandField(Airbase b)
        {
            if(!b||!b.isActiveAndEnabled||b.AttachedAirbase||b.disabled||b.UnitDestroyed()||!b.CurrentHQ||!b.center)return false;
            // Keep damage to hangars meaningful. Unimproved strips have no
            // hangars at all, unlike a field whose shelters were knocked out.
            if(b.hangars.Count!=0)return b.AnyHangarsAvailable();
            return ReferenceStrip(b)!=null||b.verticalLandingPoints!=null&&
                b.verticalLandingPoints.Any(p=>p!=null&&p.point&&p.IsAvailable());
        }
        internal static IEnumerable<Airbase> Fields(FactionHQ hq)
            =>hq.GetAirbases().Where(b=>LandField(b)&&b.CurrentHQ==hq)
             .OrderByDescending(b=>ReferenceStrip(b)?.Length??0);
        internal static bool AirSlot(Airbase field,out Vector3 position,out Quaternion rotation)
        {
            position=default;rotation=Quaternion.identity;
            if(!LandField(field))return false;
            var strip=ReferenceStrip(field);
            var origin=strip==null?field.center.position:(strip.End.position+strip.Start.position)*.5f;
            var inbound=Vector3.ProjectOnPlane(-origin.ToGlobalPosition().AsVector3(),Vector3.up);
            var axis=strip==null?inbound.normalized:
                Vector3.ProjectOnPlane(strip.End.position-strip.Start.position,Vector3.up).normalized;
            if(axis.sqrMagnitude<.5f)axis=Vector3.forward;
            if(Vector3.Dot(inbound,axis)<0)axis=-axis;
            rotation=Quaternion.LookRotation(axis);
            // Custom field markers can be placed below terrain. Check the
            // first 30 seconds of travel as well as the initial wingspan.
            if(Physics.Raycast(origin+Vector3.up*6000,Vector3.down,out var surface,6000,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))origin.y=surface.point.y;
            int obstacles=PhysicsLayers.DefaultMask|PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask;
            var close=field.CurrentHQ.GetActiveAircraft(false);
            for(int i=0;i<6;i++)
            {
                var candidate=origin+Vector3.up*(2600+i*525);
                if(candidate.ToGlobalPosition().AsVector3().y>14000)break;
                if(close.Any(a=>a&&!a.disabled&&(candidate-a.transform.position).sqrMagnitude<520*520))continue;
                if(Physics.CheckCapsule(candidate,candidate+axis*4350,187,obstacles,QueryTriggerInteraction.Ignore))continue;
                position=candidate;
                return true;
            }
            return false;
        }
        internal static string Available(Player crew,Airbase field,bool ai,Sortie kit)
        {
            if(!crew||!crew.HQ||!LandField(field)||field.CurrentHQ!=crew.HQ)return "No friendly departure";
            if(kit.error!=null)return kit.error;
            if(!Wing.Permitted(Plugin.Type,crew.HQ))return "AC-91 restricted";
            if(crew.Aircraft||crew.AircraftSpawnPending)return "Already assigned";
            if(Palisade.Fleet.Any(x=>x&&x.bays.Any(y=>y!=null&&y.pilot==crew)))return "Launch already reserved";
            if(ai)return crew.Allocation>=Plugin.Type.value+kit.cost?null:"Insufficient allocation";
            return kit.Denied(crew,crew.HQ);
        }
        internal static string Deploy(Player crew,Airbase field,bool ai,int port,int starboard,int preset,out Palisade carrier,WingPlan manifest=null,PresetSpec custom=null)
        {
            carrier=null;
            if(!Mission||!Spawner.i.IsServer||!crew||!crew.HQ)return "Host authority required";
            var team=crew.HQ;
            var kit=new Sortie(Plugin.Type,team,preset,custom);
            string reason=Available(crew,field,ai,kit);
            if(reason!=null)return reason;
            if(!Fields(team).Contains(field))return "Field unavailable";
            if(manifest!=null)
            {
                if(!Berths.Valid(manifest.port,team)||!Berths.Valid(manifest.starboard,team))return "Check the air wing and stores";
            }
            else if(!Wing.Permitted(Wing.Type(port),team)||!Wing.Permitted(Wing.Type(starboard),team))return "Wing restricted by mission";
            if(!AirSlot(field,out var position,out var rotation))return "Airspace occupied";
            var axis=rotation*Vector3.forward;
            var flight=kit.Launch(ai?null:crew,team,position,rotation,axis*145);
            if(!flight)return "Air start refused";
            carrier=flight.GetComponent<Palisade>();
            if(ai)crew.AddAllocation(-Plugin.Type.value-kit.cost);
            if(manifest!=null)Manifest.Apply(carrier,manifest);
            else
            {
                carrier.Embark(port,starboard);
                if(ai&&Plugin.ReserveCradle.Value)carrier.bays[1].OpenBerth();
            }
            carrier.sponsor=crew;
            Plugin.InfoLine("Air start / "+field.SavedAirbase.DisplayName+" / "+carrier.AirWing+" / "+(ai?"Patrol":"Player"));
            return null;
        }
        internal static void FlightView()
        {
            if(!GameplayUI.i)return;
            var menu=UnityEngine.Object.FindAnyObjectByType<AircraftSelectionMenu>();
            if(menu)AccessTools.Method(typeof(AircraftSelectionMenu),"HideSelection").Invoke(menu,null);
            CursorManager.SetFlag(CursorFlags.SelectionMenu,false);
            GameplayUI.i.SetActiveCanvas(GameplayUI.ActiveCanvas.Gameplay);
            GameplayUI.i.HideSelectAirbase();
            DynamicMap.AllowedToOpen=true;
            DynamicMap.i.Minimize();
            GameManager.flightControlsEnabled=true;
        }
    }

    public sealed partial class Palisade
    {
        internal Player sponsor;
        internal bool CanDirect(Player p)=>p&&Active&&p.HQ==plane.NetworkHQ&&
            (plane.Player==p||!plane.Player&&(p==sponsor||p.IsHost));
    }
}
