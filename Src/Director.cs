using System;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Fly the same eight engines and sixteen control surfaces as the player.
    // The station lives in world coordinates, so origin shifts leave it intact.
    internal sealed class CarrierPilot:PilotBaseState
    {
        readonly Palisade ship;
        internal CarrierPilot(Palisade owner){ship=owner;}
        public override void EnterState(Pilot crew)
        {
            Initialize(crew);
            pilot=crew;pilot.flightInfo.HasTakenOff=true;
            stateDisplayName="Carrier patrol";
            ship.Guide(true);
        }
        public override void UpdateState(Pilot crew){}
        public override void FixedUpdateState(Pilot crew)
        {
            if(ship)ship.Fly();
        }
        public override void LeaveState(){if(ship)ship.guided=false;}
    }

    public sealed partial class Palisade
    {
        internal const float Radius=9800;
        internal const float MinOrbit=7000, MaxOrbit=12500;
        internal float OrbitRadius=Radius;
        internal bool leftOrbit;
        internal float OrbitSign=>leftOrbit?-1:1;
        internal GlobalPosition station;
        internal float targetAltitude,course,targetSpeed=145;
        internal bool guided,turning;
        static bool Receiving(Bay b)=>b!=null&&b.stage>=Stage.Approach;
        static bool Cricket(Bay b)=>b.type.jsonKey=="COIN";
        static bool Vortex(Bay b)=>Wing.MinSpeed(b.type)>98;
        static bool Human(Bay b)=>b.guest&&b.guest.Player;
        float PickupSpeed(Bay b)
        {
            if(Cricket(b))return 90;
            float low=Wing.MinSpeed(b.type),high=Wing.MaxSpeed(b.type);
            float margin=Min(6,(high-low)*.25f);
            return Clamp(Clamp(targetSpeed,123,Human(b)?147:132),low+margin,high-margin);
        }
        internal float ManagedSpeed
        {
            get
            {
                var a=bays[0];var b=bays[1];
                if(!Receiving(a))return Receiving(b)?PickupSpeed(b):supply?.Speed(CruiseDemand)??CruiseDemand;
                if(!Receiving(b))return PickupSpeed(a);
                // Once locked to the returning lift a parked escort no longer
                // needs flying speed. Give the other approach the whole window.
                if(a.park&&a.stage>=Stage.Hoist)return PickupSpeed(b);
                if(b.park&&b.stage>=Stage.Hoist)return PickupSpeed(a);
                if(Cricket(a)==Cricket(b))
                {
                    float low=Max(Wing.MinSpeed(a.type),Wing.MinSpeed(b.type));
                    float high=Min(Wing.MaxSpeed(a.type),Wing.MaxSpeed(b.type));
                    var first=Human(b)?b:a;
                    return low+4<high?Clamp(PickupSpeed(first),low+2,high-2):PickupSpeed(first);
                }
                var slow=Cricket(a)?a:b;
                var fast=slow==a?b:a;
                if(Human(slow)!=Human(fast))return PickupSpeed(Human(slow)?slow:fast);
                // The Q-4D and trainer can share the Cricket's upper speed
                // range. The Vortex needs 115 m/s and gets the first pass.
                if(!Vortex(fast))return 98;
                if(slow.stage==Stage.Capture||slow.stage==Stage.Approach&&slow.duration>3&&
                    slow.guest&&slow.Error.sqrMagnitude<260*260&&plane.speed<108)return PickupSpeed(slow);
                return PickupSpeed(fast);
            }
        }
        float trim,speedBias;
        static Vector3 Flat(Vector3 v){v.y=0;return v;}
        // Keep the commanded turn inside the usable bank envelope. Returning
        // traffic temporarily takes precedence over the stored cruise speed.
        internal float CruiseDemand=>OnLiftSpeed?90:guided&&turning?
            Min(targetSpeed,Sqrt(OrbitRadius*9.81f*Tan(18.5f*Deg2Rad))):targetSpeed;
        internal float RadiusError=>Flat(station.ToLocalPosition()-transform.position).magnitude-OrbitRadius;
        internal bool Active=>bound&&plane&&plane.networked&&!plane.disabled&&plane.NetworkHQ;
        internal bool LiveCrew=>plane.pilots!=null&&plane.pilots.Length>0&&plane.pilots[0]&&!plane.pilots[0].dead&&!plane.pilots[0].ejected;
        internal void Guide(bool circle)
        {
            if(!plane.Player){leftOrbit=false;OrbitRadius=Radius;}
            if(!guided||!plane.Player)targetAltitude=Max(Altitude,Altitude-plane.radarAlt+650);
            turning=circle;guided=true;directTo=liftHold=speedBrake=wheelHold=false;
            var along=plane.rb?Flat(plane.rb.linearVelocity):Vector3.zero;
            if(along.sqrMagnitude<100)along=Flat(transform.forward);
            course=Repeat(Azimuth(along),360);
            CaptureOrbit(along);
            speedBias=Clamp(.47f*Pow(plane.speed/145f,2),.23f,.74f);trim=0;
        }
        void Watch()
        {
            if(!Active||!plane.LocalSim||!plane.IsServer||!LiveCrew||plane.Player)return;
            var commander=plane.pilots[0];
            if(plane.radarAlt>40&&commander.currentState==commander.AICombatState&&commander.currentState!=null)
                commander.SwitchState(new CarrierPilot(this));
        }
        internal static void Steer(Aircraft __instance)
        {
            if(!Plugin.IsOurs(__instance)||!__instance.Player||!__instance.LocalSim)return;
            var p=__instance.GetComponent<Palisade>();
            if(!p)return;
            if(p.guided)p.Fly();
            p.ApplyFlightControls();
        }
        internal void Fly()
        {
            if(!Active||!LiveCrew||!guided||!plane.rb||!plane.LocalSim)return;
            if(plane.Player&&plane.radarAlt<45){guided=false;return;}
            var c=plane.GetInputs();var rb=plane.rb;
            var velocity=rb.linearVelocity;
            var air=velocity-plane.GetWindVelocity();
            var rates=transform.InverseTransformDirection(rb.angularVelocity)*Rad2Deg;
            float dt=Time.fixedDeltaTime,v=air.magnitude;
            float climb=velocity.y;
            if(plane.Player&&directTo)TrackWaypoint(velocity);
            float over=Altitude-(directTo?Max(targetAltitude,routeFloor):targetAltitude);
            float aim=Clamp(-.082f*over,-15,14);
            if(plane.radarAlt<540)aim=Max(aim,Clamp((540-plane.radarAlt)*.09f,0,17));
            if(v<100)aim=Min(aim,Max(-4,(v-81)*.54f));
            float altError=climb-aim;
            trim=Clamp(trim+dt*.0017f*altError,-.22f,.22f);
            float pitch=(altError*.044f-rates.x*.064f+trim);
            var toward=Flat(station.ToLocalPosition()-transform.position);
            float track=Atan2(velocity.x,velocity.z)*Rad2Deg;
            float speed=Flat(velocity).magnitude;
            float err=DeltaAngle(track,course),bank=0;
            if(turning)
            {
                float tangent=Atan2(toward.x,toward.z)*Rad2Deg-90*OrbitSign;
                err=DeltaAngle(track,tangent+OrbitSign*Atan2(toward.magnitude-OrbitRadius,2100)*Rad2Deg);
                bank=-OrbitSign*Atan(speed*speed/(9.81f*OrbitRadius))*Rad2Deg;
            }
            // The deck limits releases to 22 degrees. Reserve margin for
            // roll transients on AI turns without constraining a human pilot.
            float limit=plane.Player?23:19;
            float targetBank=Clamp(bank-err*1.35f,-limit,limit);
            if(v<105)targetBank=Clamp(targetBank,-8,8);
            float roll=DeltaAngle(targetBank,Bank)*.139f+rates.z*.21f;
            float slip=Atan2(Vector3.Dot(air,transform.right),Max(20,Vector3.Dot(air,transform.forward)))*Rad2Deg;
            float yawRate=-Sin(Bank*Deg2Rad)*9.81f*Rad2Deg/Max(v,60);
            c.pitch=Clamp(pitch,-.74f,.74f);
            c.roll=Clamp(roll,-.84f,.84f);
            c.yaw=Clamp(.042f*slip+.18f*(yawRate-rates.y),-.38f,.38f);
            float delta=ManagedSpeed-v;
            speedBias=Clamp(speedBias+.00048f*delta*dt,.18f,.91f);
            c.throttle=Clamp(speedBias+delta*.025f+aim*.014f,.025f,1);
            c.brake=0;
        }
    }
}
