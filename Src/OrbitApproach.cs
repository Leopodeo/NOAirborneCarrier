using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal sealed partial class Approach
    {
        bool paired;
        float turnTrim;
        bool MixedReturn()
        {
            var other=bay.ship.bays[1-bay.side];
            if(other!=null&&other.stage>=Stage.Approach&&other.type!=bay.type)paired=true;
            return paired;
        }

        // A banked deck projects an escort kilometres out on the inner
        // track hundreds of metres above the wing. Work in a horizontal
        // frame until contact. The physical pickup still uses deck axes.
        void FlyReturn()
        {
            var ship=bay.ship;
            var p=aircraft.transform.position;
            var hook=bay.Point;
            var velocity=bay.PointVelocity;
            var delta=hook-p;
            var track=new Vector3(velocity.x,0,velocity.z);
            float speed=track.magnitude;
            var forward=track.normalized;
            var right=Vector3.Cross(Vector3.up,forward);
            float aft=Vector3.Dot(delta,forward);
            float across=Vector3.Dot(delta,right);
            float yaw=0,ratio=1,inwardSpeed=0;
            bool prop=bay.type.jsonKey=="COIN";
            bool holding=prop?ship.ManagedSpeed>108:ship.ManagedSpeed<Wing.MinSpeed(bay.type)||ship.ManagedSpeed>Wing.MaxSpeed(bay.type);
            if(ship.turning)
            {
                var center=ship.station.ToLocalPosition();
                var inward=Vector3.ProjectOnPlane(center-hook,Vector3.up);
                var radial=Vector3.ProjectOnPlane(center-p,Vector3.up);
                float radius=inward.magnitude,distance=radial.magnitude;
                var tangent=Vector3.Cross(inward.normalized,Vector3.up)*ship.OrbitSign;
                float around=Vector3.Dot(track,tangent);
                if(radius>ship.OrbitRadius*.5f&&distance>250&&around>speed*.8f)
                {
                    // Track the angle still to fly, and the ground speed at
                    // this radius. A trailing aircraft turns on a different
                    // tangent and travels a different distance per second.
                    right=radial.normalized;
                    forward=Vector3.Cross(right,Vector3.up)*ship.OrbitSign;
                    yaw=around/radius;
                    inwardSpeed=Vector3.Dot(track,inward.normalized);
                    ratio=Clamp(distance/radius,.45f,1.35f);
                    aft=Vector3.SignedAngle(forward,tangent,Vector3.up)*Deg2Rad*radius*ship.OrbitSign;
                    across=distance-radius;
                    speed=around;
                    if(holding)
                    {
                        // Keep the Cricket on the shorter orbit while a
                        // faster jet is using the deck. A jet waiting on a
                        // slow approach has more room outside the patrol.
                        float cruise=prop?100:121;
                        float offset=radius*(cruise/Max(65,ship.ManagedSpeed)-1);
                        across-=Clamp(offset,-4200,3600);
                    }
                }
            }

            float side=Abs(across);
            float spread=InverseLerp(18,180,side);
            float below=Glide(aft,bay.depth)+spread*(bay.side==0?32:86);
            if(holding)below=bay.side==0?98:152;
            below=Min(below,Max(25,bay.carrier.radarAlt-155));
            float low=delta.y-below;
            // Reserve room to finish the turn and climb into the corridor
            // before closing the last few aircraft lengths. Keep a faster
            // aircraft that overran the approach parallel and underneath.
            float trail=Min(500,Max(0,side-22)*.95f+Max(0,low-18)*1.6f);
            if(holding)trail=Max(trail,510);
            if(aft< -12)below=Max(below,32);
            float close=ApproachCue.Closure(bay,aft-trail,0,0);
            // Correct a persistent outward slip at matched speed. An
            // aircraft that is still crossing the approach must not wind
            // the trim up before reaching its own lane.
            if(!holding&&Abs(aft)<85&&side<20&&Abs(Vector3.Dot(aircraft.rb.linearVelocity-velocity,right))<3)
                turnTrim=Clamp(turnTrim+across*.015f*Time.fixedDeltaTime,-3,3);
            else if(holding||side>45||Abs(aft)>200)turnTrim=0;
            float path=across;
            float advance=(speed+close)*ratio;
            if(prop&&!holding&&yaw>0&&across<0&&aft>520)
            {
                // A Cricket gains very little on the carrier's own radius.
                // Spend the first part of the intercept on the shorter arc,
                // merging progressively as the angular gap closes. Keep the
                // last 520 m for lining up and braking on the normal path.
                path=Min(0,across+Min(2650,(aft-520)*1.2f));
                advance=Lerp(advance,Max(advance,107),InverseLerp(120,500,aft-trail));
            }
            float shift=inwardSpeed+turnTrim+Clamp(path*Lerp(.21f,.074f,spread),-42,42);
            float climb=velocity.y+Clamp((delta.y-below)*.19f,-13,13);
            if(aircraft.radarAlt<180)climb=Max(climb,Min(16,(180-aircraft.radarAlt)*.18f));
            // Turn the flight path ahead of the hook to cover the response
            // time of the native autopilot. Use its normal terrain avoidance.
            // The plane controller rolls into the new path more slowly at
            // jet speed. Lead by a fraction of the coordinated turn time.
            float ahead=ship.OrbitSign*yaw*Rad2Deg*Clamp(speed*.017f,1.35f,2.55f);
            var desired=forward*advance+right*shift+Vector3.up*climb;
            var aim=p+Quaternion.AngleAxis(ahead,Vector3.up)*desired.normalized*2400;
            bool aligned=side<105&&Abs(aft)<650;
            aircraft.autopilot.AutoAim(aim.ToGlobalPosition(),true,false,aligned,1,aligned?24:42,false,140,Vector3.zero);

            float wind=Vector3.Dot(aircraft.GetWindVelocity(),desired.normalized);
            float min=aircraft.GetAircraftParameters().landingSpeed*1.1f;
            float command=Clamp(desired.magnitude,min+wind,(prop?111:205)+wind);
            float diff=command-aircraft.rb.linearVelocity.magnitude;
            bias=Clamp(bias+Time.fixedDeltaTime*diff*.007f,.12f,.97f);
            controlInputs.throttle=Clamp(bias+diff*.058f,.02f,1);
            controlInputs.brake=Clamp01((-diff-3)/10);
        }
    }
}
