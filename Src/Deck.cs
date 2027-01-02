using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using NuclearOption.Networking;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal readonly Bay[] bays=new Bay[2];
        internal static readonly List<Palisade> Fleet=new List<Palisade>();
        internal static IEnumerable<Palisade> Friendly(FactionHQ team)
            =>Fleet.Where(p=>p&&p.Active&&p.plane.NetworkHQ==team);
        internal int Capacity=>bays[0]==null?10:bays[0].capacity+bays[1].capacity;
        internal string AirWing
        {
            get
            {
                if(bays[0]==null||bays[1]==null)return "CI-22";
                return string.Join(" / ",bays.Select(b=>b.capacity==0?"Empty":
                    string.Join(", ",b.manifest.GroupBy(x=>x.kind).Select(group=>group.Count()+"x "+Wing.Type(group.Key).code))));
            }
        }
        internal string UnsafeFlight(AircraftDefinition d)
        {
            if(!Active||!LiveCrew||!plane.rb||Health("BOW")<=0||Health("KEEL")<=0)return "Carrier unavailable";
            if(plane.radarAlt<260)return "Climb above 260 m AGL";
            if(plane.gearDeployed||gear>.01f)return "Retract landing gear";
            // Only the owner runs the native wind cache update.
            var wind=plane.LocalSim||!LevelInfo.i?plane.GetWindVelocity():LevelInfo.i.GetWind(plane.transform.position.ToGlobalPosition());
            float speed=(plane.rb.linearVelocity-wind).magnitude;
            if(speed<Wing.MinSpeed(d))return "Increase airspeed";
            if(speed>Wing.MaxSpeed(d))return "Reduce airspeed";
            if(Abs(Pitch)>11||Abs(Bank)>22||plane.rb.angularVelocity.magnitude>.112f)return "Steady the aircraft";
            if(Abs(plane.rb.linearVelocity.y)>25)return "Reduce vertical speed";
            if(!Powered)return "Deck power lost";
            return null;
        }
        void LinkDeck()
        {
            if(!plane.networked||!plane.NetworkHQ||GameManager.gameState==GameState.Editor||GameManager.gameState==GameState.Encyclopedia)return;
            Fleet.Add(this);
            supply=new SupplyLift(this);
            for(int i=0;i<2;i++)bays[i]=new Bay(this,i);
            if(!EditorIntegration.Restore(this))Embark(Plugin.Port.Value,Plugin.Starboard.Value);
        }
        internal void Embark(int port,int starboard)
        {
            for(int i=0;i<2;i++)
            {
                var wanted=Wing.Type(i==0?port:starboard);
                if(!Wing.Permitted(wanted,plane.NetworkHQ))
                    wanted=Wing.Types.Select((_,k)=>Wing.Type(k)).FirstOrDefault(d=>Wing.Permitted(d,plane.NetworkHQ));
                if(bays[i]!=null)bays[i].Stow(wanted);
            }
        }
        internal void ShipUpdate()
        {
            if(!bound||bays[0]==null||!plane)return;
            supply?.Tick();
            CheckLink();
            foreach(var b in bays){b.Tick();b.DrawAircraft();b.AudioStep();}
        }
        void FixedUpdate()
        {
            if(!bound||!plane||bays[0]==null)return;
            this.supply?.FixedLanding();
            foreach(var b in bays)
                if(b.stage>=Stage.Hoist&&b.guest&&b.guest.LocalSim&&b.guest.rb)b.DriveHook();
            if(!plane.LocalSim||plane.disabled)return;
            var supply=plane.GetPowerSupply();
            if(!supply)return;
            float load=2.7f+(this.supply?.Moving==true?18:0);
            foreach(var b in bays)
            {
                if(b.stage==Stage.Stowed)continue;
                if(b.stage==Stage.Hoist||b.stage==Stage.Lower||b.stage==Stage.Depart||b.stage==Stage.Return)load+=23;
                else if(b.stage==Stage.Service)load+=8;
                else if(b.stage!=Stage.Inside)load+=3;
            }
            supply.DrawPower(load);
        }
        void Depart()
        {
            supply?.Detach();
            Fleet.Remove(this);
            foreach(var b in bays)b?.Dispose();
        }
    }

    internal enum Stage:byte { Stowed,Traverse,Lower,Hold,Return,Seal,Standby,Approach,Capture,Hoist,Service,Inside,Depart }
    internal sealed partial class Bay
    {
        internal const float Length=21.5f;
        // Powered strokes in game seconds. The empty head runs faster than
        // a loaded launch tray. An attached rigidbody uses the gentler winch
        // profile in Recovery, including on an aborted departure.
        const float DoorTime=1.25f,EmptyTravel=1.55f,LaunchTravel=2.2f;
        float IndexTime()
        {
            // Only the distance from the stored rail to its reachable hatch
            // position counts. Allow a short lock cycle even if already aligned.
            float distance=Abs(Offset(slot));
            if(Gate(slot,out var target))distance=Abs(target.z-Offset(slot));
            return .48f+.31f*Sqrt(distance);
        }
        internal readonly int side;
        internal readonly Palisade ship;
        internal readonly Vector3 center;
        internal readonly string label;
        internal readonly string wall;
        internal readonly string[] hinges;
        internal Aircraft carrier=>ship.plane;
        internal int capacity,choice;
        internal AircraftDefinition type;
        internal Stage stage;
        internal Aircraft released;
        internal float open,index,depth;
        internal string message;
        internal string state{get=>ship.activity[side];set=>ship.activity[side]=value;}
        internal bool Busy=>stage!=Stage.Stowed&&stage!=Stage.Standby;
        internal bool Damaged=>ship.Health(wall)<.35f||ship.Health(hinges[0])<.24f||ship.Health(hinges[1])<.24f;
        internal Vector3 Point=>ship.transform.TransformPoint(center+Vector3.down*Length);
        internal Vector3 PointVelocity=>carrier.rb.GetPointVelocity(Point);
        internal Vector3 exitPosition,exitVelocity,inherited;
        internal int serial;
        internal float releaseTime;
        internal int slot=-1;
        internal bool automatic;
        internal Player pilot;
        internal FactionHQ faction;
        internal Sortie plan;
        float hold;
        readonly Collider[] obstacles=new Collider[256];
        internal Bay(Palisade owner,int lane)
        {
            ship=owner;side=lane;label=side==0?"Port":"Starboard";
            string letter=side==0?"P":"S";
            wall="BAY."+letter;
            hinges=new[]{"HATCH."+letter+".I","HATCH."+letter+".O"};
            center=Assets.Anchors["Cradle."+letter+".03"];center.y=0;
            Link();
        }
        internal string Ready(int requested=255)
        {
            if(!ship.Active||Damaged)return "Hangar damaged";
            if(Busy)return "Cycle in progress";
            if(stock==0)return "No aircraft aboard";
            int i=MatchingSlot(requested);
            if(i<0)return "Track blocked";
            var d=Wing.Type(manifest[i].kind);
            if(!Wing.Permitted(d,carrier.NetworkHQ))return "Restricted by mission";
            return ship.UnsafeFlight(d);
        }
        internal string Reserve(Player crew,int profile=-1,PresetSpec custom=null,int requested=255)
        {
            string denied=Ready(requested);
            if(denied!=null)return denied;
            int at=MatchingSlot(requested);
            var entry=manifest[at];
            if(profile<0){profile=entry.kit;custom=entry.custom;}
            if(DeckLink.Client)return DeckLink.Ask(new DeckRequest(crew?Order.Seat:Order.Dispatch,carrier.NetId,side,entry.kind,profile,at,custom));
            if(!carrier.IsServer)return "Host authority required";
            if(crew&&Palisade.Fleet.Any(x=>x&&x.bays.Any(y=>y!=null&&y.pilot==crew)))return "Launch already reserved";
            var sortie=new Sortie(Wing.Type(entry.kind),carrier.NetworkHQ,profile,custom);
            if(sortie.error!=null)return sortie.error;
            if(ship.AvailableFuel<15000+sortie.dispatchFuel)return "Carrier fuel reserve";
            if(crew)
            {
                denied=sortie.Denied(crew,carrier.NetworkHQ);
                if(denied!=null)return denied;
            }
            slot=at;Focus(entry.kind);
            pilot=crew;automatic=!crew;plan=sortie;faction=carrier.NetworkHQ;
            stage=Stage.Traverse;state="INDEXING";message=null;hold=duration=0;
            park=kick=followUp=false;
            Plugin.InfoLine($"{label} lift / carrier {carrier.NetId} / {type.code} / rail {slot+1} / "+(automatic?"AI":"pilot"));
            return null;
        }
        // Keep a full-size, oriented corridor clear through the first seconds of flight.
        internal bool Clear(Aircraft except=null)
        {
            var tr=ship.transform;
            var extent=new Vector3(Max(8,type.width*.5f+2.6f),13,Max(13,type.length*.5f+5));
            int hits=Physics.OverlapBoxNonAlloc(Point-4*tr.up,extent,obstacles,tr.rotation,~0,QueryTriggerInteraction.Ignore);
            if(hits>=obstacles.Length)return false;
            for(int i=0;i<hits;i++)
            {
                var col=obstacles[i];
                if(!col||col.transform.IsChildOf(tr))continue;
                if(except)
                {
                    if(col.transform.IsChildOf(except.transform))continue;
                    // In complex flight each AeroPart can be its own scene root.
                    // Exclude the inbound aircraft's attached parts only. Debris
                    // and third-party aircraft must still foul the corridor.
                    var part=col.GetComponentInParent<UnitPart>();
                    if(part&&!part.IsDetached()&&part.parentUnit==except)continue;
                }
                var u=col.GetComponentInParent<Unit>();
                if(u&&u.networked||col.attachedRigidbody&&!col.attachedRigidbody.isKinematic)return false;
            }
            return true;
        }
        internal void Cancel(string reason)
        {
            if(stage<Stage.Traverse||stage>Stage.Hold)return;
            ClearBatch();followUp=false;
            message=reason;
            plan=null;pilot=null;
            stage=Stage.Return;state="RETURN";
            Plugin.InfoLine(label+" / "+reason);
        }
        string Recheck()
        {
            if(!ship.Active||!carrier.IsServer||carrier.NetworkHQ!=faction||!Wing.Permitted(type,faction))return "Assignment changed";
            if(Damaged||slot<0||!Loaded(slot)||plan==null)return "Lift disabled";
            if(ship.AvailableFuel<15000+plan.dispatchFuel)return "Carrier fuel reserve";
            if(automatic)return null;
            if(!pilot)return "Pilot left";
            return plan.Denied(pilot,faction);
        }
        void Launch()
        {
            var tr=ship.transform;
            exitPosition=Point;
            inherited=PointVelocity;
            exitVelocity=inherited-tr.up*7.2f;
            var pose=tr.rotation*Quaternion.Euler(2.4f,0,0);
            var aircraft=plan.Launch(pilot,faction,exitPosition,pose,exitVelocity,fromDeck:true);
            if(!aircraft){Cancel("Flight refused");return;}
            ReleasedSlot();
            float issue=aircraft.GetFuelQuantity();
            ship.IssueFuel(issue);
            released=aircraft;serial++;releaseTime=Time.time;
            if(pilot&&pilot.IsLocalPlayer)Arrival.Launched(this,aircraft);
            wing.RemoveAll(a=>!a||a.disabled);
            wing.Add(aircraft);
            if(automatic)Escort.Assign(this,aircraft,slot);
            state="AWAY";message=type.code+" away";
            plan=null;pilot=null;stage=Stage.Return;
            Plugin.InfoLine($"{label} away / #{aircraft.NetId} / {type.code} / {inherited.magnitude:F1} m/s / {stock} remain");
        }
        internal void Tick()
        {
            if(stage==Stage.Stowed)return;
            float dt=Time.deltaTime;
            if(!carrier.IsServer){if(backupLower)BackupStep(dt);return;}
            if(stage>=Stage.Approach)
            {
                try{RecoverStep(dt);}
                catch(Exception e){Plugin.Fault(e);WaveOff("Recovery fault");}
                Paint();return;
            }
            if(Deploying)
            {
                var failure=CheckBatch();
                if(failure!=null)StopBatch(failure);
            }
            if((followUp||stage==Stage.Standby)&&(!ship.Active||Damaged||!ship.Powered))
            {
                followUp=false;duration=0;
            }
            if(stage>=Stage.Traverse&&stage<=Stage.Hold)
            {
                var failure=Recheck();
                if(failure!=null)Cancel(failure);
            }
            switch(stage)
            {
                case Stage.Traverse:
                    open=MoveTowards(open,1,dt/DoorTime);
                    index=MoveTowards(index,1,dt/IndexTime());
                    if(open>=1&&index>=1){stage=Stage.Lower;state="LOWERING";}
                    break;
                case Stage.Lower:case Stage.Hold:
                    string caution=ship.UnsafeFlight(type);
                    if(caution==null&&!Clear())caution="Obstruction below";
                    if(caution!=null)
                    {
                        stage=Stage.Hold;state="HOLD";message=caution;
                        if((hold+=dt)>9)Cancel(caution);
                        break;
                    }
                    stage=Stage.Lower;state="LOWERING";message=null;
                    depth=MoveTowards(depth,1,dt/LaunchTravel);
                    if(depth>=1)
                    {
                        try{Launch();}
                        catch(Exception ex){Plugin.Fault(ex);Cancel("Launch interrupted");}
                    }
                    break;
                case Stage.Return:
                    depth=MoveTowards(depth,0,dt/(Loaded(slot)?LaunchTravel:EmptyTravel));
                    if(depth<=0){stage=Stage.Seal;state=Deploying||followUp?"RESETTING":"SECURING";}
                    break;
                case Stage.Seal:
                    index=MoveTowards(index,0,dt/IndexTime());
                    if(Deploying||followUp)
                    {
                        if(index<=0)PickupHome();
                        break;
                    }
                    open=MoveTowards(open,0,dt/DoorTime);
                    if(index<=0&&open<=0)PickupHome();
                    break;
                case Stage.Standby:
                    if(duration>dt){duration-=dt;return;}
                    dt-=duration;duration=0;
                    state="CLOSING";
                    open=MoveTowards(open,0,dt/DoorTime);
                    if(open<=0){stage=Stage.Stowed;state=stock>0?"STOWED":"EMPTY";}
                    break;
            }
            Paint();
        }
        internal void Dispose()
        {
            if(stage>=Stage.Approach)Unhook(false);
            ClearBatch();followUp=false;
            RestoreWings();Escort.Retire(this);
            pilot=null;plan=null;wing.Clear();
        }
    }
}
