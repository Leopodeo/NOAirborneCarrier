using System.Collections.Generic;
using UnityEngine;
using HarmonyLib;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Keep the native pilot, its HQ target assessment, fuel checks and combat
    // transitions. Substitute station keeping only on an idle carrier sortie.
    public sealed partial class Escort:MonoBehaviour
    {
        static readonly Dictionary<Pilot,Escort> detail=new Dictionary<Pilot,Escort>();
        internal Bay home;
        internal Aircraft plane;
        Pilot crew;
        float start;
        internal int number;
        internal int berth;
        float inspectAt,avoid;
        float throttle;
        internal bool forming;
        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(AIPilotCombatModes),"FixedUpdateState"),
                prefix:new HarmonyMethod(typeof(Escort),nameof(Patrol)));
            h.Patch(AccessTools.Method(typeof(CombatAI),nameof(CombatAI.ChooseHQTarget)),
                postfix:new HarmonyMethod(typeof(Escort),nameof(ProtectCarrier)));
            h.Patch(AccessTools.Method(typeof(Pilot),nameof(Pilot.Fire)),
                prefix:new HarmonyMethod(typeof(Escort),nameof(ConfirmStrike)));
        }
        internal static void Assign(Bay home,Aircraft a,int slot)
        {
            if(!a||!a.IsServer||a.Player||a.pilots.Length==0||!a.pilots[0])return;
            // A berth may be replenished by another visitor before the first
            // aircraft returns. Reserve a flight position until the original
            // aircraft leaves, including while it is on a task or approach.
            var used=new HashSet<int>();
            foreach(var flight in detail.Values)
                if(flight&&flight.home==home&&flight.plane&&!flight.plane.disabled)
                    used.Add(flight.number);
            int number=0;
            while(used.Contains(number))number++;
            var e=a.gameObject.AddComponent<Escort>();
            e.home=home;e.plane=a;e.crew=a.pilots[0];e.start=Time.time;e.number=number;e.berth=slot;
            e.autonomous=home.LaunchedByCarrier;
            e.throttle=a.GetAircraftParameters().cruiseThrottle;
            detail[e.crew]=e;
        }
        internal static void Retire(Bay bay)
        {
            if(detail.Count==0)return;
            foreach(var escort in new List<Escort>(detail.Values))
                if(escort&&escort.home==bay)
                {
                    escort.home=null;
                    escort.forming=false;
                    Destroy(escort);
                }
        }
        void OnDestroy()
        {
            if(!ReferenceEquals(crew,null))detail.Remove(crew);
            home=null;
        }
        static bool Patrol(Pilot __0,Unit ___currentTarget,ref float ___timeWithoutTarget,ref bool ___allowTargetAssessment)
        {
            if(detail.Count==0||!__0||!detail.TryGetValue(__0,out var e)||!e)return true;
            e.forming=false;
            var a=e.plane;
            if(!a||a.disabled||a.Player||!a.LocalSim||e.home==null||!e.home.ship||!e.home.ship.Active||
                !e.home.ship.LiveCrew||e.home.carrier.NetworkHQ!=a.NetworkHQ)return true;
            bool queued=e.home.ship.RecallPending(a);
            // A new order can arrive in a native bombing or gunnery pass
            // during which the normal five-second target search is paused.
            if(queued||e.home.ship.Striking&&___currentTarget&&!e.home.ship.Approved(___currentTarget))
                ___allowTargetAssessment=true;
            if(Time.time-e.start>5)
            {
                if(a.GetMissileWarningSystem()?.knownMissiles.Count>0)return true;
                if(!queued&&___currentTarget&&!___currentTarget.disabled&&___currentTarget.NetworkHQ&&___currentTarget.NetworkHQ!=a.NetworkHQ)
                {
                    bool engagesAir=___currentTarget is Aircraft other&&other.radarAlt>40&&
                        (other.transform.position-e.home.ship.transform.position).sqrMagnitude<18000f*18000f;
                    if(e.home.ship.Striking)
                    {
                        if(e.task==___currentTarget&&e.home.ship.Approved(___currentTarget))return true;
                    }
                    else if(!e.home.ship.cover||engagesAir||e.AssignedContact(___currentTarget))return true;
                }
                if(a.GetFuelLevel()<Max(.08f,a.GetAircraftParameters().lowFuelThreshold))return true;
            }
            ___timeWithoutTarget=0;
            e.Fly();
            e.forming=true;
            return false;
        }
        void CheckSpacing(Vector3 position,Vector3 velocity)
        {
            if(Time.time<inspectAt)return;
            inspectAt=Time.time+.22f;
            avoid=0;
            // The later position yields to the earlier one. An aircraft
            // leaving formation for recovery always has priority.
            foreach(var other in detail.Values)
            {
                if(!other||other==this||other.home==null||other.home.ship!=home.ship||
                    !other.plane||!other.plane.rb||other.plane.disabled)continue;
                bool returning=other.home.guest==other.plane;
                if(!returning&&2*number+home.side<2*other.number+other.home.side)continue;
                var delta=other.plane.transform.position-position;
                if(delta.sqrMagnitude>420*420)continue;
                var rate=other.plane.rb.linearVelocity-velocity;
                float t=Clamp(-Vector3.Dot(delta,rate)/Max(1,rate.sqrMagnitude),0,4);
                var closest=delta+rate*t;
                if(closest.sqrMagnitude>56*56||Abs(closest.y)>30)continue;
                avoid=delta.y>=-3||home.carrier.transform.position.y-position.y<65?-9:9;
                break;
            }
        }
        // Four aircraft per echelon. Offset the following rows aft and
        // below instead of stretching berth 23 several kilometres out.
        internal static Vector3 Station(int number,int side)
        {
            int file=number%4,row=number/4;
            return new Vector3((side==0?-1:1)*(265+file*148+row*17),
                -(100+file*36+row*35+side*23),-(320+file*142+row*380));
        }
        void Fly()
        {
            var carrier=home.carrier;var ship=home.ship;
            var point=plane.transform.position;
            var leader=carrier.rb.linearVelocity;
            float age=Time.time-start;
            var track=new Vector3(leader.x,0,leader.z);
            float speed=track.magnitude;
            var forward=track.normalized;
            var right=Vector3.Cross(Vector3.up,forward);
            float floor=Max(140,carrier.radarAlt-440);
            bool prop=plane.definition.jsonKey=="COIN";
            float max=prop?106:plane.definition.jsonKey=="UCAV1"?184:224;
            float min=prop?78:plane.definition.jsonKey=="SmallFighter1"?111:Wing.MinSpeed(plane.definition);
            if(!prop)max=Max(min,Min(max,plane.definition.aircraftParameters.maxSpeed));
            var station=Station(number,home.side);
            float height=Min(-station.y,Max(55,carrier.radarAlt-235));
            float lateral=station.x,back=-station.z;
            var delta=carrier.transform.position-point;
            float across=Vector3.Dot(delta,right)+lateral;
            float along=Vector3.Dot(delta,forward)-back;
            float desired=speed,lead=0;
            if(ship.turning&&ship.guided)
            {
                // Fly the same angular rate on separate concentric tracks.
                // Leave some throttle in hand for the Cricket to regain its
                // station when the carrier cruises faster than it can fly.
                var center=ship.station.ToLocalPosition();
                var inside=Vector3.ProjectOnPlane(center-carrier.transform.position,Vector3.up);
                var radial=Vector3.ProjectOnPlane(center-point,Vector3.up);
                float radius=inside.magnitude,distance=radial.magnitude;
                var heading=Vector3.Cross(inside.normalized,Vector3.up)*ship.OrbitSign;
                float around=Vector3.Dot(track,heading);
                if(radius>ship.OrbitRadius*.5f&&distance>250&&around>speed*.8f)
                {
                    right=radial.normalized;
                    forward=Vector3.Cross(right,Vector3.up)*ship.OrbitSign;
                    float cruise=Clamp(around,min+9,prop?93:max-11);
                    float targetRadius=Clamp(radius*cruise/around-lateral*ship.OrbitSign,radius*.45f,radius*1.48f);
                    across=distance-targetRadius;
                    along=(Vector3.SignedAngle(forward,heading,Vector3.up)*Deg2Rad*ship.OrbitSign-back/radius)*distance;
                    // This local axis points inward on either orbit, so the turn
                    // lead remains positive after reversing the tangent.
                    lead=around/radius;
                    desired=lead*distance;
                }
            }
            float ramp=SmoothStep(0,1,InverseLerp(2,13,age));
            float altitude=delta.y-height;
            float vy=Clamp(altitude*.16f,-10,12);
            CheckSpacing(point,plane.rb.linearVelocity);
            if(avoid!=0)vy=avoid;
            vy=Lerp(-7.3f,vy,ramp);
            if(plane.radarAlt<270)vy=Max(vy,Min(16,(270-plane.radarAlt)*.17f));
            float advance=Clamp(desired+along*.049f,min,max);
            float shift=ramp*Clamp(across*.065f,-37,37);
            var seek=forward*advance+right*(shift+advance*lead)+Vector3.up*vy;
            var aim=point+seek.normalized*2400;
            plane.autopilot.AutoAim(aim.ToGlobalPosition(),true,false,true,1,age<4?18:38,false,floor,Vector3.zero);
            float command=Lerp(Clamp(speed-8,min,max),Clamp(seek.magnitude,min,max),ramp);
            float error=command-plane.rb.linearVelocity.magnitude;
            var c=plane.GetInputs();
            throttle=Clamp(throttle+Time.fixedDeltaTime*error*.005f,.06f,.97f);
            c.throttle=Clamp(throttle+error*.05f,.025f,1);
            c.brake=Clamp01((-error-7)/19);
        }
    }

    public sealed partial class Palisade
    {
        internal bool cover=true;
        float nextDefence,burstEnd;
        internal void Defend()
        {
            if(!Active||!plane.IsServer||!plane.LocalSim||!LiveCrew)return;
            WingCommandsTick();
            AirWingUpdate();
            if(plane.Player)return;
            var cm=plane.countermeasureManager;
            if(cm==null||cm.StationCount==0)return;
            if(burstEnd>0&&Time.time>=burstEnd)
            {
                plane.Countermeasures(false,cm.activeIndex);burstEnd=0;
            }
            if(Time.time<nextDefence)return;
            nextDefence=Time.time+.35f;
            var warn=plane.GetMissileWarningSystem();
            if(warn==null||warn.knownMissiles.Count==0)return;
            Missile contact=null;
            float range=10000*10000;
            foreach(var m in warn.knownMissiles)
            {
                if(!m)continue;
                float r=(m.transform.position-transform.position).sqrMagnitude;
                if(r<range){range=r;contact=m;}
            }
            if(!contact||string.IsNullOrEmpty(cm.ChooseCountermeasure(contact))||!cm.activeIndex.HasValue)return;
            plane.Countermeasures(true,cm.activeIndex);
            burstEnd=Time.time+.48f;nextDefence=Time.time+1.4f;
        }
    }
}
