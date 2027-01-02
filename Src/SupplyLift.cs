using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal SupplyLift supply;
    }

    // The dorsal elevator is independent of the two lower fighter lifts.
    // Physical landing and rear-ramp unloading live in SupplyLanding.cs.
    internal sealed partial class SupplyLift
    {
        readonly Palisade ship;
        readonly SupplyLiftArt art;
        readonly Aircraft carrier;
        Aircraft donor;
        AudioSource machinery;
        float nextSearch,position,dwell,receiptUntil,checkAt;
        bool received,ready;
        internal const float Surface=9.55f,Hold=1.5f;
        internal uint DonorId{get;private set;}
        internal byte Level{get;private set;}
        internal bool Moving=>position>0&&position<2||LandingMoving;
        internal string Status
        {
            get
            {
                if(Captured)return LandingStatus;
                if(clearing)return "Climb clear";
                if(received)return "Cargo received";
                if(!donor)return position>0?"Closing":null;
                var type=donor.definition.code;
                if(dwell>0)return type+"   /   "+RoundToInt(100*dwell/Hold)+"%";
                if(position>=2)return type+(Wheels(donor)?"   /   Land":"   /   Receiving");
                return type+"   /   "+RoundToInt((Center-donor.transform.position).magnitude)+" m";
            }
        }
        internal Vector3 Center=>ship.transform.TransformPoint(0,Surface,0);
        internal bool Available=>ship.Active&&ship.LiveCrew&&ship.Powered&&ship.Health("KEEL")>.35f&&carrier.rb&&
            carrier.radarAlt>260&&!carrier.gearDeployed&&Abs(ship.Bank)<22&&Abs(ship.Pitch)<11&&!ship.Evading;
        internal SupplyLift(Palisade owner)
        {
            ship=owner;carrier=owner.plane;art=owner.GetComponent<SupplyLiftArt>();
            if(!art&&owner.parts.TryGetValue("KEEL",out var deck)&&deck)art=deck.GetComponent<SupplyLiftArt>();
        }
        internal float Speed(float nominal)
        {
            if(!donor||!ready||carrier.Player||ship.Evading||received)return nominal;
            // Keep a margin for the transport to catch the AI orbit.
            return Clamp(donor.definition.aircraftParameters.maxSpeed*.74f,86,Min(Max(86,nominal),104));
        }
        bool Friend(Aircraft a)=>a&&a.networked&&!a.disabled&&a.NetworkHQ==carrier.NetworkHQ&&a.rb&&SupplyCargo.IsDonor(a);
        bool Approach(Aircraft a,float range)
        {
            if(!Friend(a))return false;
            var e=ship.transform.InverseTransformPoint(a.transform.position);
            return e.z<85&&e.z> -range&&e.y>Surface-4&&e.y<Max(85,-e.z*.32f)&&
                Abs(e.x)<Max(48,-e.z*.33f)&&Vector3.Dot(a.transform.forward,ship.transform.forward)>.82f;
        }
        internal static SupplyLift Nearby(Aircraft a)
        {
            if(!a||!SupplyCargo.IsDonor(a))return null;
            SupplyLift best=null;
            float dist=float.MaxValue;
            foreach(var owner in Palisade.Fleet)
            {
                if(!owner||!owner.Active||owner.supply==null||!owner.plane.rb||DeckLink.Client&&!owner.linked)continue;
                var lift=owner.supply;
                if(lift.DonorId==a.NetId&&lift.Friend(a))return lift;
                if(!lift.Approach(a,1800))continue;
                float r=(lift.Center-a.transform.position).sqrMagnitude;
                if(r<dist){dist=r;best=lift;}
            }
            return best;
        }
        void Locate()
        {
            float best=float.MaxValue;
            Aircraft next=null;
            foreach(var a in carrier.NetworkHQ.GetActiveAircraft(false))
            {
                if(!Approach(a,2250)||!SupplyCargo.HasLoad(a))continue;
                float r=(a.transform.position-Center).sqrMagnitude;
                if(r>=best||!SupplyCargo.CanDeliver(ship,a))continue;
                best=r;next=a;
            }
            if(next!=donor)checkAt=0;
            donor=next;DonorId=donor?donor.NetId:0;
        }
        // Sling cues reference the suspended load, landing cues the wheel plane.
        internal Vector3 Aim(Aircraft a)
        {
            var sling=SupplyCargo.Slung(a);
            var bias=sling?sling.transform.position-a.transform.position:Vector3.zero;
            return Center+ship.transform.up*(sling?4.5f:Height(a))-bias;
        }
        internal Vector3 Error(Aircraft a,out Vector3 speed)
        {
            var tr=ship.transform;
            var sling=SupplyCargo.Slung(a);
            var point=sling?sling.transform.position:a.transform.position;
            var v=sling&&sling.rb?sling.rb.linearVelocity:a.rb.linearVelocity;
            speed=tr.InverseTransformDirection(v-carrier.rb.GetPointVelocity(point));
            return tr.InverseTransformPoint(point)-Vector3.up*(Surface+(sling?4.5f:Height(a)));
        }
        string Guidance(Aircraft a,Vector3 e,Vector3 v)
        {
            if(!Available)return "LIFT UNAVAILABLE";
            if(Wheels(a))
            {
                if(!WheelsDown(a))return "LOWER GEAR";
                if(e.y<-.65f)return "CLIMB";
                if(Abs(e.x)>2.3f||Abs(e.z)>4||e.y>1.45f)return "LINE UP";
                if(Quaternion.Angle(a.transform.rotation,ship.transform.rotation)>7)return "MATCH HEADING / BANK";
                if(Abs(v.z)>3.5f||Abs(v.x)>2||Abs(v.y)>2.5f)return "MATCH SPEED";
                if(position<1.999f)return "LIFT OPENING";
                if(!a.GetComponentInChildren<CargoRamp>(true))return "RAMP DAMAGED";
                return null;
            }
            if(e.y< -3)return "CLIMB";
            if(Abs(e.x)>4||e.y>4||Abs(e.z)>7)return "LINE UP";
            if(Vector3.Dot(a.transform.forward,ship.transform.forward)<.978f||
               Vector3.Dot(a.transform.up,ship.transform.up)<.96f)return "MATCH HEADING / BANK";
            if(Abs(v.z)>5||Abs(v.x)>3||Abs(v.y)>2.5f)return "MATCH SPEED";
            return position>=1.999f?null:"LIFT OPENING";
        }
        void Sound(Fx effect)
        {
            if(Assets.NoGraphics||Mechanics.Gain<=0)return;
            if(!machinery)
            {
                machinery=Mechanics.Source(carrier,"Dorsal cargo lift",true,12,175);
                machinery.transform.localPosition=Vector3.up*Surface;
            }
            Mechanics.Once(machinery,effect,.29f*Mechanics.Gain,.91f);
        }
        void Paint(float p,bool cargo)
        {
            if(position==0&&p>0)Sound(Fx.Shutter);
            if(!received&&cargo)Sound(Fx.Transfer);
            if(position>0&&p==0)Sound(Fx.Seal);
            received=cargo;position=p;
            if(art)art.Pose(Clamp01(p),Clamp01(p-1),!Available?1:p<=0?0:p<2||cargo?2:3,cargo);
        }
        // A single byte encodes the complete mechanical state for late joiners.
        // 0..127 outbound stroke, 128..191 dwell, 192..255 loaded return.
        internal void Receive(uint id,byte value)
        {
            if(carrier.IsServer)return;
            DonorId=id;Level=value;
            if(!donor||donor.NetId!=id)
            {
                donor=null;
                if(id!=0&&carrier.NetworkHQ)
                    foreach(var a in carrier.NetworkHQ.GetActiveAircraft(false))
                        if(a&&a.NetId==id){donor=a;break;}
            }
            dwell=Hold*Clamp01((value-128)/63f);
            Paint(value>=192?2*(255-value)/63f:Min(2,2*value/127f),value>=192);
        }
        internal void Tick()
        {
            if(!carrier.IsServer)return;
            float dt=Time.deltaTime;
            if(dt<=0)return;
            if(Captured){LandingStep(dt);return;}
            if(clearing)
            {
                if(Friend(donor)&&Time.time<receiptUntil)
                {
                    var delta=ship.transform.InverseTransformPoint(donor.transform.position);
                    if(Abs(delta.x)<12&&Abs(delta.z)<22&&delta.y<Surface+12)return;
                }
                clearing=false;
                receiptUntil=0;
                donor=null;DonorId=0;ready=false;
                nextSearch=Time.time+5;
            }
            if(received)
            {
                float p=Time.time<receiptUntil?2:MoveTowards(position,0,dt*.8f);
                Paint(p,p>0);
                Level=p<=0?(byte)0:(byte)(255-RoundToInt(p*31.5f));
                if(p<=0)
                {
                    donor=null;DonorId=0;dwell=0;ready=false;
                    nextSearch=Time.time+.75f;
                }
                return;
            }
            if(!Available||!Approach(donor,2350))
            {
                donor=null;DonorId=0;ready=false;checkAt=0;dwell=0;
                if(Available&&Time.time>=nextSearch){nextSearch=Time.time+.35f;Locate();}
            }
            if(donor&&Time.time>=checkAt)
            {
                checkAt=Time.time+.35f;
                ready=SupplyCargo.CanDeliver(ship,donor);
                if(!ready){donor=null;DonorId=0;dwell=0;}
            }
            bool open=donor&&ready&&(donor.transform.position-Center).sqrMagnitude<320*320;
            if(!open&&position==0){dwell=0;Level=0;return;}
            Paint(MoveTowards(position,open?2:0,dt*.85f),false);
            Level=(byte)RoundToInt(position*63.5f);
            if(!open||position<2){dwell=0;return;}
            var e=Error(donor,out var velocity);
            if(Guidance(donor,e,velocity)!=null){dwell=0;return;}
            if(Wheels(donor)){BeginLanding();return;}
            dwell=Min(Hold,dwell+dt);
            Level=(byte)(128+RoundToInt(dwell/Hold*63));
            if(dwell<Hold)return;
            dwell=0;
            if(!SupplyCargo.Transfer(ship,donor,out var stores,out var fuel))
            {
                ready=false;checkAt=0;return;
            }
            Level=192;receiptUntil=Time.time+.95f;
            Paint(2,true);
            Report(stores,fuel);
        }
        void Report(float stores,float fuel)
        {
            string report=$"AC-91     +{stores:N0} kg stores    +{fuel:N0} kg fuel";
            if(GameplayUI.i&&(GameManager.IsLocalAircraft(donor)||GameManager.IsLocalAircraft(carrier)))
                GameplayUI.i.GameMessage(report);
            Plugin.InfoLine($"Dorsal delivery #{donor.NetId} to #{carrier.NetId} / "+report);
        }
        internal string Readout(Aircraft a,Vector3 e,Vector3 v,out string hint)
        {
            hint="HOLD ABOVE DECK";
            if(a==donor&&Captured)return LandingCue(out hint);
            if(a==donor&&clearing){hint="CLIMB CLEAR";return "LIFT RELEASED";}
            if(received&&a.NetId==DonorId){hint="CLIMB CLEAR";return "DELIVERY ACCEPTED";}
            if(DonorId!=0&&DonorId!=a.NetId){hint="HOLD CLEAR";return "LIFT BUSY";}
            if(!Available){hint="STAND BY";return "LIFT UNAVAILABLE";}
            if(DonorId==0)
            {
                if(!SupplyCargo.HasLoad(a)){hint="STORES OR FUEL";return "NEED SUPPLY CARGO";}
                hint="STAND BY";return "NO REQUEST";
            }
            var instruction=Guidance(a,e,v);
            if(Wheels(a))
            {
                hint="LAND ON PLATFORM";
                if(instruction==null)return "WHEEL LOCK";
                if(instruction=="LINE UP")
                {
                    if(Abs(e.z)>4)hint=e.z>0?"MOVE BACK":"CLOSE   "+RoundToInt(-e.z)+" m";
                    else if(Abs(e.x)>2.3f)hint=e.x>0?"LEFT":"RIGHT";
                    else hint="DESCEND SLOWLY";
                    return "WHEELS   "+Max(0,e.y).ToString("F1")+" m";
                }
                return instruction;
            }
            if(instruction==null){hint="HOLD STEADY";return "TRANSFER   "+RoundToInt(100*dwell/Hold)+"%";}
            if(instruction!="LINE UP")return instruction;
            int x=RoundToInt(Abs(e.x)),y=RoundToInt(Abs(e.y));
            hint=e.z>7?"FALL BACK":e.z< -7?"CLOSE   "+RoundToInt(-e.z)+" m":"HOLD STATION";
            string lateral=x>2?(e.x>0?"LEFT ":"RIGHT ")+x+" m":"";
            string height=y>2?(e.y>0?"DOWN ":"UP ")+y+" m":"";
            return x<=2&&y<=2?"ON AXIS":(lateral+"   "+height).Trim();
        }
    }
}
