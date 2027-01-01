using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal enum PatrolMode:byte { None, Patrol, Shift, Break, Recover, Home, Ordered, Climb }

    public sealed partial class Palisade
    {
        internal PatrolMode patrolMode;
        internal bool Evading=>patrolMode==PatrolMode.Break;
        internal string PatrolLabel=>patrolMode switch {
            PatrolMode.Break=>"Breaking contact",PatrolMode.Shift=>"Moving patrol",
            PatrolMode.Recover=>"Holding for recovery",PatrolMode.Home=>"Returning to friendly airspace",
            PatrolMode.Ordered=>"Following orders",PatrolMode.Climb=>"Terrain clearance",
            PatrolMode.Patrol=>"Air patrol",_=>"AI"
        };
        struct Hazard
        {
            public Vector3 point;
            public float radius,margin;
        }
        // Only HQ tracks and onboard warnings are available to the flight crew.
        // Keep the most pressing sites when a mission has hundreds of vehicles.
        readonly Hazard[] dangers=new Hazard[32];
        int dangerCount;
        float nextPatrol,lockUntil,departUntil,orderUntil,pressureUntil;
        float nominalHeight,nominalSpeed;
        bool relocating,startedPatrol;
        GlobalPosition anchor;
        Vector3 threatDirection,lockDirection;
        Vector2 limits;

        // A sponsor's order has priority over routine repositioning. A new
        // emergency can still force an avoidance turn.
        internal void PatrolOrder()
        {
            if(plane.Player)return;
            orderUntil=Time.time+120;
            nominalSpeed=targetSpeed;nominalHeight=targetAltitude;
            relocating=false;
        }

        void SurfaceLock(Aircraft.OnRadarWarning report)
        {
            if(!report.isTarget||!report.emitter||plane.Player||report.emitter.NetworkHQ==plane.NetworkHQ||
                report.emitter is Missile||report.emitter is Aircraft)return;
            lockDirection=Flat(report.emitter.transform.position-transform.position).normalized;
            lockUntil=Time.time+10;
        }

        void ReadHazards(Vector3 own)
        {
            dangerCount=0;threatDirection=Vector3.zero;
            var hq=plane.NetworkHQ;
            foreach(var pair in hq.trackingDatabase)
            {
                var t=pair.Value;
                if(t==null||!t.TryGetUnit(out var unit)||!unit||unit.disabled||unit is Aircraft||unit is Missile||
                    !unit.NetworkHQ||unit.NetworkHQ==hq||!unit.definition)continue;
                // Static sites remain relevant on the map even between scans.
                if(!(unit is Building)&&Time.timeSinceLevelLoad-t.lastSpottedTime>100)continue;
                var point=Flat(t.GetPosition().AsVector3());
                float distance=(point-own).magnitude;
                if(distance>80000||!AirDefenceRange(unit,out float reach))continue;
                float radius=reach>0?Clamp(reach+5000,10500,42000):18000;
                float margin=distance-radius;
                if(margin>35000)continue;
                int index=dangerCount;
                if(index==dangers.Length&&margin>=dangers[index-1].margin)continue;
                if(index<dangers.Length)dangerCount++;
                else index--;
                while(index>0&&dangers[index-1].margin>margin)
                {
                    dangers[index]=dangers[index-1];index--;
                }
                dangers[index]=new Hazard{point=point,radius=radius,margin=margin};
            }

            var warn=plane.GetMissileWarningSystem();
            if(warn!=null&&warn.TryGetNearestIncoming(out var missile)&&missile&&!missile.disabled&&
                missile.NetworkHQ!=hq)
                threatDirection=Flat(missile.transform.position-transform.position).normalized;
            else if(lockUntil>Time.time)threatDirection=lockDirection;
        }

        // All horizontal geometry is in global coordinates. A floating-origin
        // shift cannot move a patrol or move a remembered site across the map.
        float Edge(Vector3 point)=>Min(limits.x-Abs(point.x),limits.y-Abs(point.z));
        float Clearance(Vector3 point,float sweep)=>Min(Edge(point)-sweep-2000,ContactMargin(point,sweep));

        float ContactMargin(Vector3 point,float sweep)
        {
            float gap=float.PositiveInfinity;
            for(int i=0;i<dangerCount;i++)
            {
                var h=dangers[i];
                gap=Min(gap,(point-h.point).magnitude-h.radius-sweep);
            }
            return gap;
        }
        static Vector3 RightOf(Vector3 dir)=>new Vector3(dir.z,0,-dir.x);
        static Vector3 Direction(float degrees)=>new Vector3(Sin(degrees*Deg2Rad),0,Cos(degrees*Deg2Rad));
        // Compare reachable flight paths rather than simply commanding a turn
        // away from the nearest unit. The aircraft cannot pivot in place.
        float ChooseTrack(Vector3 own,Vector3 forward,Vector3 destination,bool retreat)
        {
            float start=Azimuth(forward),best=float.NegativeInfinity,pick=start;
            float speed=Clamp(Flat(plane.rb.linearVelocity).magnitude,100,170);
            float step=10,change=9.81f*Tan(19*Deg2Rad)/speed*Rad2Deg*step;
            for(int option=0;option<24;option++)
            {
                float desired=option*15;
                float heading=start;
                var pos=own;
                float score=0;
                for(int j=0;j<13;j++)
                {
                    float delta=Clamp(DeltaAngle(heading,desired),-change,change);
                    pos+=Direction(heading+delta*.5f)*(speed*step);
                    heading+=delta;
                    float gap=Clearance(pos,0);
                    score+=Min(3000,gap)*(gap<0?2.5f:.35f);
                    if(Edge(pos)<0)score-=15000;
                }
                var direction=Direction(desired);
                float circle=Clearance(pos+RightOf(direction)*Radius,Radius);
                score+=Clamp(circle,-20000,2500)*.85f;
                score-=Min(50000,(pos-destination).magnitude)*(retreat?.15f:.65f);
                if(threatDirection.sqrMagnitude>.1f)
                    score-=Vector3.Dot(direction,threatDirection)*18000;
                if(relocating)score-=Abs(DeltaAngle(course,desired))*35;
                score-=Abs(DeltaAngle(start,desired))*9;
                if(score>best){best=score;pick=desired;}
            }
            return pick;
        }

        float PathFloor(Vector3 forward)
        {
            float floor=Altitude-plane.radarAlt+800;
            for(int i=1;i<=6;i++)
            {
                var ahead=transform.position+forward*(i*1600f);
                var high=ahead+Vector3.up*6500;
                if(Physics.Raycast(high,Vector3.down,out var hit,18000,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                    floor=Max(floor,Altitude+6500-hit.distance+900);
            }
            return floor;
        }
        void PatrolUpdate()
        {
            if(!Active||!plane.IsServer||!plane.LocalSim||plane.Player||!LiveCrew||!guided||
                !(plane.pilots[0].currentState is CarrierPilot)||!plane.rb||demonstrating)return;
            if(Time.time<nextPatrol)return;
            nextPatrol=Time.time+1.25f;
            if(plane.gearDeployed&&plane.gearState==LandingGear.GearState.LockedExtended&&
                plane.radarAlt>110&&plane.speed>90)plane.SetGear(false);
            var own=Flat(transform.position.ToGlobalPosition().AsVector3());
            var forward=Flat(plane.rb.linearVelocity).normalized;
            if(forward.sqrMagnitude<.5f)forward=Flat(transform.forward).normalized;
            var map=LevelInfo.i?LevelInfo.i.LoadedMapSettings:null;
            limits=map&&map.MapSize.x>0&&map.MapSize.y>0?map.MapSize*.5f:new Vector2(70000,70000);
            if(!startedPatrol)
            {
                startedPatrol=true;
                anchor=transform.position.ToGlobalPosition();
                nominalHeight=Max(targetAltitude,Altitude-plane.radarAlt+2200);
                nominalSpeed=155;
            }
            ReadHazards(own);
            float floor=PathFloor(forward);
            targetAltitude=Min(14000,Max(nominalHeight,floor));
            float now=Time.time;
            bool recovering=Receiving(bays[0])||Receiving(bays[1]);
            // Near a map boundary adjust course without declaring a raid or
            // launching extra escorts. Only hostile contacts trigger a scramble.
            var ahead=own+forward*6000;
            bool boundary=Min(Edge(own),Edge(ahead))<2000;
            bool danger=threatDirection.sqrMagnitude>.1f||ContactMargin(own,0)<0||
                ContactMargin(ahead,0)<0;
            if(danger)pressureUntil=now+14;
            bool retreat=pressureUntil>now;
            bool home=plane.GetFuelLevel()<.17f||Health("KEEL")<.45f||Health("BOW")<.45f;
            var destination=Flat(anchor.AsVector3());
            if(home&&plane.NetworkHQ.TryGetNearestAirbase(transform.position,out var field)&&field&&field.center)
                destination=Flat(field.center.position.ToGlobalPosition().AsVector3());
            bool far=(destination-own).sqrMagnitude>21000f*21000f;
            bool ordered=now<orderUntil;
            targetSpeed=retreat?158:nominalSpeed;
            var current=Flat(station.AsVector3());
            bool orbitExposed=turning&&Clearance(current,Radius)<0;
            if(retreat||boundary||(!ordered&&!recovering&&(orbitExposed||home&&far||!turning)))
            {
                // Capture a new right-hand orbit only after its whole disc
                // clears the defended area, leaving room for returning pilots.
                var candidate=own+RightOf(forward)*Radius;
                if(!retreat&&!boundary&&(!home||!far)&&Clearance(candidate,Radius)>850)
                {
                    station=new GlobalPosition(candidate.x,Altitude,candidate.z);
                    turning=true;relocating=false;
                }
                else
                {
                    if(!relocating||now>=departUntil||danger&&departUntil-now<3)
                    {
                        course=ChooseTrack(own,forward,destination,retreat);
                        departUntil=now+6;
                    }
                    turning=false;relocating=true;
                    if(retreat)orderUntil=0;
                }
            }
            var mode=retreat?PatrolMode.Break:floor>Altitude+200?PatrolMode.Climb:
                recovering?PatrolMode.Recover:ordered?PatrolMode.Ordered:home?PatrolMode.Home:
                relocating?PatrolMode.Shift:PatrolMode.Patrol;
            if(mode!=patrolMode)
            {
                patrolMode=mode;
                Plugin.InfoLine($"AC-91 #{plane.NetId} {PatrolLabel} / AA {dangerCount} / track {course:000}");
            }
        }
    }
}
