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
        internal static IEnumerable<Airbase> Fields(FactionHQ hq)
            =>hq.GetAirbases().Where(b=>b&&b.CurrentHQ==hq&&!b.disabled&&!b.UnitDestroyed()&&b.runways!=null&&b.runways.Any(x=>x!=null&&x.Takeoff&&x.Length>700))
             .OrderByDescending(b=>b.runways.Max(x=>x.Length));
        internal static string Available(Player crew,Airbase field,bool ai,Sortie kit)
        {
            if(!crew||!crew.HQ||!field||field.CurrentHQ!=crew.HQ||field.disabled||field.UnitDestroyed())return "No friendly departure";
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
            var strip=field.runways.Where(x=>x!=null&&x.Takeoff).OrderByDescending(x=>x.Length).First();
            Vector3 axis=Vector3.ProjectOnPlane(strip.End.position-strip.Start.position,Vector3.up).normalized;
            Vector3 origin=(strip.End.position+strip.Start.position)*.5f;
            Vector3 right=Vector3.Cross(Vector3.up,axis);
            if(Vector3.Dot(origin.ToGlobalPosition().AsVector3(),right)>0)axis=-axis;
            var rotation=Quaternion.LookRotation(axis);
            var position=origin+Vector3.up*2600;
            var close=team.GetActiveAircraft(false);
            bool slot=false;
            for(int i=0;i<6;i++)
            {
                position=origin+Vector3.up*(2600+i*525);
                if(close.Any(a=>a&&!a.disabled&&(position-a.transform.position).sqrMagnitude<520*520))continue;
                if(Physics.CheckSphere(position,187,~0,QueryTriggerInteraction.Ignore))continue;
                slot=true;break;
            }
            if(!slot)return "Airspace occupied";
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
