using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using HarmonyLib;
using NuclearOption.Networking;
using static UnityEngine.Mathf;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    // One approach controller per returning aircraft. It enters through the
    // normal pilot state machine and hands the original crew back on release.
    internal sealed partial class Approach:PilotBaseState
    {
        internal readonly Bay bay;
        internal readonly PilotBaseState original;
        float bias;
        internal static float Glide(float aft,float depth)
        {
            float down=Lerp(4,47,InverseLerp(8,310,Abs(aft)));
            return depth<.98f?Max(down,18):down;
        }
        internal Approach(Bay b,Pilot crew)
        {
            bay=b;original=crew.currentState;
            bias=b.type.jsonKey=="COIN"?.9f:.215f;
        }
        public override void EnterState(Pilot crew)
        {
            Initialize(crew);pilot=crew;stateDisplayName="Carrier approach";
            if(aircraft.gearDeployed)aircraft.SetGear(false);
            if(aircraft.countermeasureTrigger)aircraft.Countermeasures(false,aircraft.countermeasureManager.activeIndex);
        }
        public override void UpdateState(Pilot crew){}
        public override void LeaveState(){}
        public override void FixedUpdateState(Pilot crew)
        {
            if(!bay.ship||!bay.carrier||!aircraft||aircraft.disabled||bay.guest!=aircraft)return;
            if(bay.stage>=Stage.Capture)
            {
                controlInputs.pitch=controlInputs.yaw=controlInputs.roll=controlInputs.brake=0;
                controlInputs.throttle=bay.stage==Stage.Depart?Lerp(.08f,.82f,bay.depth):bay.stage==Stage.Capture?.48f:0;
                if(bay.stage==Stage.Capture)bay.Reel();
                return;
            }
            if(bay.stage!=Stage.Approach)return;
            if(!aircraft.Player&&bay.ship.guided&&(bay.ship.turning||MixedReturn()))
            {
                FlyReturn();
                return;
            }
            var tr=bay.ship.transform;
            var p=aircraft.transform.position;
            var point=bay.Point;
            var tangent=bay.PointVelocity;
            var correction=point-p;
            float range=correction.magnitude;
            float along=Vector3.Dot(correction,tr.forward);
            float across=Vector3.Dot(correction,tr.right);
            float dy=Vector3.Dot(correction,tr.up);
            var direction=tangent.normalized;
            float target=tangent.magnitude;
            var guestVelocity=aircraft.rb.linearVelocity;
            float speed=guestVelocity.magnitude;
            float align=Vector3.Dot(guestVelocity.normalized,direction);
            // Fly parallel while passing below the keel. A circling
            // re-entry from 50 m ahead can cut straight through the wing.
            bool line=along>-850&&Abs(across)<Max(125,along*.7f)&&align>.64f;
            float catchup=bay.type.jsonKey=="COIN"?20:48;
            if(!line||range>1000)
            {
                // Intercept the moving approach corridor from below and astern.
                float lead=Clamp(range/Max(speed,80),1,42);
                Vector3 ahead=tangent*(lead+.75f);
                if(bay.ship.turning&&bay.ship.guided)
                {
                    Vector3 center=bay.ship.station.ToLocalPosition();
                    float deg=bay.ship.OrbitSign*lead*tangent.magnitude/bay.ship.OrbitRadius*Rad2Deg;
                    ahead=Quaternion.Euler(0,deg,0)*(point-center)+center-point;
                }
                var waypoint=point+ahead-direction*(line?110:415)-Vector3.up*Clamp(range*.069f+24,48,350);
                direction=(waypoint-p).normalized;
                target+=along>0?catchup:Max(-23,aircraft.GetAircraftParameters().landingSpeed*1.25f-target);
                if(range>2800)target+=Min(46,range*.0028f);
            }
            else
            {
                float below=Glide(along,bay.depth);
                float close=ApproachCue.Closure(bay,along,across,dy-below);
                float sideways=Clamp(across*.22f,-24,24);
                float vertical=Clamp((dy-below)*.21f,-10,10);
                Vector3 steer=tangent+tr.forward*close+tr.right*sideways+tr.up*vertical;
                steer+=Vector3.Cross(bay.carrier.rb.angularVelocity,tangent)*.75f;
                direction=steer.normalized;target=steer.magnitude;
            }
            var aim=p+direction*2400;
            aircraft.autopilot.AutoAim(aim.ToGlobalPosition(),true,true,line,1,line?22:64,false,
                Max(420,bay.carrier.radarAlt-65),line?Vector3.zero:tangent);
            float diff=target-speed;
            bias=Clamp(bias+Time.fixedDeltaTime*diff*.007f,.12f,.97f);
            controlInputs.throttle=Clamp(bias+diff*.058f,.02f,1);
            controlInputs.brake=Clamp01((-diff-3)/10);
        }
    }

    // Restore the separate wing and wheel rigid bodies during a physics
    // step. Render poses may trail a fast jet by metres between physics steps.
    public sealed class ReleasePhysics:MonoBehaviour
    {
        internal Aircraft aircraft;
        internal FixedJoint retiring;
        internal bool push,expand;
        internal Vector3 down;
        internal float target;
        float time;
        // Deliver up to 7.2 m/s over the cradle stroke with a smooth force
        // profile. A single velocity step injures the crew at normal tick rates.
        internal const float Stroke=.72f;
        internal static float Travel(float seconds)
        {
            float t=Clamp01(seconds/Stroke);
            return t*t*(3-2*t);
        }
        void FixedUpdate()
        {
            // Remote frames can arrive before physics. Destroy removes a
            // joint at frame end. Until then it must stay on the carrier.
            if(retiring)return;
            var a=aircraft;
            float dt=Time.fixedDeltaTime;
            if(push&&a&&a.LocalSim&&a.rb&&!a.disabled&&time<Stroke)
            {
                // Inherit the actual velocity and spin. The shoes can only
                // press away from the keel. They cannot pull the jet back.
                float remaining=target-Vector3.Dot(a.rb.linearVelocity,down);
                float dv=Min(remaining,7.2f*(Travel(time+dt)-Travel(time)));
                if(dv>0)a.rb.AddForce(down*(dv/dt),ForceMode.Acceleration);
            }
            time+=dt;
            // Keep the wings on the compound body through the final impulse.
            if(time<(push?Stroke+.08f:expand?.36f:0))return;
            if(a)Bay.Suspended.Remove(a);
            if(expand&&a&&a.LocalSim&&a.simplePhysics&&!a.disabled)a.SetComplexPhysics();
            aircraft=null;
            Destroy(this);
        }
        void OnDestroy(){if(!ReferenceEquals(aircraft,null))Bay.Suspended.Remove(aircraft);}
    }

    internal sealed partial class Bay
    {
        internal Aircraft guest;
        internal int serviced,recovered;
        internal float fuelTransferred,ordnance;
        internal float duration;
        internal bool park;
        internal FixedJoint latch;
        internal readonly List<Aircraft> wing=new List<Aircraft>();
        internal Aircraft Recallable=>!carrier.IsServer?FindFlight(companion):wing.LastOrDefault(a=>a&&!a.disabled&&!a.Player&&a.NetworkHQ==carrier.NetworkHQ&&a.LocalSim&&a.radarAlt>100&&a.pilots[0]&&!a.pilots[0].dead&&!a.pilots[0].ejected);
        Approach director;
        internal static readonly HashSet<Aircraft> Suspended=new HashSet<Aircraft>();
        bool restore;
        bool flyingIn;
        float strength;
        internal Vector3 Error=>guest?ship.transform.InverseTransformDirection(guest.transform.position-Point):Vector3.zero;
        internal Vector3 Closing=>guest?ship.transform.InverseTransformDirection(guest.rb.linearVelocity-PointVelocity):Vector3.zero;

        static Bay controls;
        internal static void InstallPilot(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(PilotPlayerState),"FixedUpdateState"),prefix:new HarmonyMethod(typeof(Bay),nameof(Drive)));
            h.Patch(AccessTools.Method(typeof(PilotPlayerState),"UpdateState"),prefix:new HarmonyMethod(typeof(Bay),nameof(Inputs)));
        }
        static bool Inputs(Pilot __0)=>controls==null||!__0||controls.guest!=__0.aircraft||!controls.flyingIn;
        static bool Drive(Pilot __0)
        {
            if(Inputs(__0))return true;
            controls.director.FixedUpdateState(__0);
            return false;
        }
        void Couple()
        {
            flyingIn=true;
            if(!guest.LocalSim)return;
            var crew=guest.pilots[0];
            if(guest.Player&&GameManager.IsLocalAircraft(guest))
            {
                controls=this;director.EnterState(crew);
            }
            else crew.SwitchState(director);
        }
        internal string CanReceive(Aircraft a)
        {
            if(!ship.Active||Damaged)return "Hangar damaged";
            if(!a||!a.rb||!a.networked||a.disabled||a==carrier||a.NetworkHQ!=carrier.NetworkHQ||!Wing.Fits(a.definition))return "Incompatible airframe";
            if(Busy)return "Cycle in progress";
            if(!Wing.Permitted(a.definition,carrier.NetworkHQ))return "Restricted by mission";
            if(!HasSpace(a.definition))return "Bay full";
            if(a.radarAlt<100)return "Climb above 100 m AGL";
            if(!a.pilots[0]||a.pilots[0].dead||a.pilots[0].ejected)return "No flight crew";
            if(Palisade.Fleet.Any(x=>x&&x.bays.Any(b=>b!=null&&b.guest==a)))return "Already assigned";
            var reason=ship.UnsafeFlight(a.definition);
            if(!a.Player&&ship.guided&&ship.Powered&&(reason=="Increase airspeed"||reason=="Reduce airspeed"))return null;
            return reason;
        }
        internal string Recover(Aircraft a,bool stow,bool coupled=true)
        {
            string reason=CanReceive(a);
            if(reason!=null)return reason;
            if(!carrier.IsServer||!a.LocalSim&&(!DeckLink.Online||!DeckLink.CanRequest||!a.Player||a.Player.Owner==null))return "Requires local flight authority";
            var crew=a.pilots[0];
            int kind=Array.IndexOf(Wing.Types,a.definition.jsonKey);
            slot=RecoverySlot(kind);
            if(slot<0)return "No clear berth";
            Focus(kind);
            director=new Approach(this,crew);
            faction=carrier.NetworkHQ;
            stage=Stage.Approach;state="INBOUND";duration=strokeRate=0;
            guest=a;park=stow;flyingIn=coupled;
            message=null;fuelTransferred=ordnance=0;emergency=blocked=restart=kick=false;strength=0;sampleTime=-100;contactAt=Time.unscaledTime;contact=0;
            if(coupled)Couple();
            Plugin.InfoLine($"{label} recovery request / #{a.NetId} / {type.code} / "+(stow?"Stow":"Service"));
            return null;
        }
        // Physics owns hoist travel. Moving the joint's connected anchor a little
        // at every fixed step avoids large impulses on a slow rendering frame.
        internal Vector3 Cradle=>slot<0?center-Vector3.up*(Length*Ease(depth)):Axis(slot);
        internal Vector3 Displacement=>guest?ship.transform.InverseTransformPoint(guest.transform.position)-Cradle:Vector3.zero;
        const float TravelTime=3.55f,AnchorSpeed=15.5f;
        internal float ServiceTime=>park?1.5f:4f;
        float strokeRate;
        bool emergency,blocked,restart;
        internal bool kick;
        internal bool Evacuating=>stage==Stage.Depart&&emergency;
        internal bool Retracting=>stage==Stage.Depart&&blocked&&!emergency;
        Vector3 hooked,railRate;
        Vector3 HookTarget=>Cradle+hooked*Ease(depth);
        bool AnchorSettled=>latch&&railRate.sqrMagnitude<=.25f&&
            (latch.connectedAnchor-HookTarget).sqrMagnitude<=.015625f;
        bool HostHasGuest=>carrier&&carrier.IsServer&&guest;
        bool Remote=>guest&&!guest.LocalSim;
        void MoveHoist(bool lower,float dt)
        {
            // Depth already eases to a stop at either end of the stroke.
            // A retraction or a wave-off can reverse it in mid-air. Brake
            // through zero instead of instantly reversing the joint velocity.
            strokeRate=MoveTowards(strokeRate,(lower?1f:-1f)/TravelTime,dt*.8f);
            depth=Clamp01(depth+strokeRate*dt);
            if(depth<=0||depth>=1)strokeRate=0;
        }
        internal void DriveHook()
        {
            if(!latch)
            {
                if(!carrier.IsServer&&stage>=Stage.Hoist)Lock();
                if(!latch)return;
            }
            if(carrier.IsServer||backupLower)
            {
                if(stage==Stage.Hoist||Retracting)MoveHoist(false,Time.fixedDeltaTime);
                else if(stage==Stage.Depart&&open>=1&&!blocked)MoveHoist(true,Time.fixedDeltaTime);
            }
            var goal=HookTarget;
            // Give the diagonal transfer its extra speed only at mid-stroke.
            // A remote owner follows coarser position samples with bounded
            // acceleration. Its physical endpoint is acknowledged separately.
            var head=latch.connectedAnchor;
            float dt=Time.fixedDeltaTime;
            if(carrier.IsServer)
            {
                float limit=Lerp(6.6f,AnchorSpeed,4*depth*(1-depth));
                latch.connectedAnchor=Vector3.MoveTowards(head,goal,limit*dt);
            }
            else
            {
                var acceleration=Vector3.ClampMagnitude((goal-head)*81-railRate*18,24);
                railRate=Vector3.ClampMagnitude(railRate+acceleration*dt,AnchorSpeed);
                latch.connectedAnchor=head+railRate*dt;
            }
        }
        void Lock()
        {
            if(!guest.LocalSim||latch)return;
            railRate=Vector3.zero;strokeRate=0;
            latch=guest.rb.gameObject.AddComponent<FixedJoint>();
            latch.enableCollision=false;
            latch.anchor=Vector3.zero;
            // Unity calculates the automatic connected anchor on the next
            // solver pass. Switching it off immediately can leave (0,0,0).
            // Initialize the actual fixed-step pickup pose before the first tick.
            var at=Quaternion.Inverse(carrier.rb.rotation)*(guest.rb.position-carrier.rb.position);
            latch.autoConfigureConnectedAnchor=false;
            latch.connectedBody=carrier.rb;
            latch.connectedAnchor=at;
            hooked=Vector3.ClampMagnitude(at-(center-Vector3.up*Length),1.25f);
            Plugin.InfoLine($"{label} latch at {at:F2} anchor {latch.connectedAnchor:F2}");
        }
        internal string Engage()
        {
            if(!HostHasGuest||stage!=Stage.Approach)return "No approach clearance";
            if(!flyingIn)Couple();
            return null;
        }
        internal string Finish(bool leave)
        {
            if(!HostHasGuest||stage!=Stage.Inside)return "Service incomplete";
            if(leave){Secure();return null;}
            var reason=ship.UnsafeFlight(type);
            if(reason!=null)return reason;
            if(!Clear(guest))return "Airspace below occupied";
            StartDown(false);
            return null;
        }
        void StartDown(bool abort)
        {
            emergency=abort;blocked=false;message=null;
            StartEngines();
            stage=Stage.Depart;state=abort?"EVACUATE":"LAUNCH";duration=0;
        }
        void StartEngines()
        {
            if(restart&&guest&&guest.IsServer&&!guest.disabled)
                guest.NetworkIgnition=true;
            restart=false;
        }
        void ReleaseGuest()
        {
            if(!emergency)message="Aircraft away";
            Unhook(true);
            stage=Stage.Return;state=emergency?"WAVE OFF":"AWAY";
            emergency=false;
        }
        bool HoistHome(float dt)
        {
            if(Remote)MoveHoist(false,dt);
            if(depth>0)return false;
            if(!Remote)return AnchorSettled;
            if(open<1||Confirms(3))return true;
            if(duration>13)WaveOff("Lift confirmation lost");
            return false;
        }
        void DockedStep(float dt)
        {
            if(!Remote&&(!latch||!emergency&&Displacement.magnitude>7))
            {
                if(latch){WaveOff("Dock out of travel");return;}
                WaveOff("Dock lost");return;
            }
            if(stage==Stage.Hoist)
            {
                if(!HoistHome(dt))return;
                open=MoveTowards(open,0,dt/DoorTime);
                if(open>0)return;
                state=park?"DOCKED":"SERVICE";stage=Stage.Service;duration=0;
                Plugin.InfoLine($"{label} / #{guest.NetId} / secured inside");
            }
            else if(stage==Stage.Service)
            {
                if(duration<ServiceTime)return;
                if(park){Secure();return;}
                Replenish();
                servedLast=guest;serviced++;
                if(message==null)message=$"Service complete   +{fuelTransferred:F0} kg";
                stage=Stage.Inside;state="READY";duration=0;
                if(!guest.Player)StartDown(false);
            }
            else if(stage==Stage.Depart)
            {
                string caution=emergency?null:ship.UnsafeFlight(type);
                // Once the lift reverses, complete retraction even if an
                // obstruction clears. Only the pilot can order another launch.
                if(!emergency&&!blocked&&(caution!=null||!Clear(guest)))
                {
                    blocked=true;duration=0;
                    message=caution??"Airspace below occupied";
                    state="RETRACT";
                    restart=guest.Ignition;
                    if(restart)guest.NetworkIgnition=false;
                    Plugin.InfoLine(label+" retracting / "+message);
                }
                if(Retracting)
                {
                    if(!HoistHome(dt))return;
                    open=MoveTowards(open,0,dt/DoorTime);
                    if(open<=0){stage=Stage.Inside;state="READY";blocked=false;duration=0;}
                    return;
                }
                if(!emergency)message=null;
                open=MoveTowards(open,1,dt/DoorTime);
                if(open<1)return;
                if(Remote)MoveHoist(true,dt);
                if(depth>=1&&(Remote?Confirms(4)||duration>16:AnchorSettled&&Displacement.magnitude<1.6f||duration>14))ReleaseGuest();
            }
        }
        internal void RecoverStep(float dt)
        {
            if(!guest||!guest.rb||guest.disabled||!carrier||!carrier.IsServer||!guest.pilots[0]||
                guest.pilots[0].dead||guest.pilots[0].ejected)
            {WaveOff("Recovery aborted",true);return;}
            duration+=dt;
            // Keep a live crew on the rails until clear even after a shutter
            // or power failure. The emergency cycle runs from an accumulator.
            if(emergency&&stage==Stage.Depart){DockedStep(dt);return;}
            // A live pilot may wait indefinitely. A vanished pilot's peer
            // must not hold an empty lift and the approach speed forever.
            if(Remote&&Time.unscaledTime-contactAt>4.5f)
            {WaveOff("Guest link lost");return;}
            if(!ship.Active||carrier.NetworkHQ!=faction||Damaged||guest.NetworkHQ!=faction)
            {WaveOff("Recovery aborted");return;}
            if(guest.LocalSim&&flyingIn&&guest.pilots[0].currentState!=(controls==this?director.original:director))
            {WaveOff("Pilot override");return;}
            string caution=ship.UnsafeFlight(type);
            if(caution!=null&&stage==Stage.Capture){WaveOff(caution);return;}
            if(stage>=Stage.Hoist&&caution=="Deck power lost"){WaveOff(caution);return;}
            float range=Error.magnitude;
            switch(stage)
            {
                case Stage.Approach:
                    if(duration>480||guest.radarAlt<45){WaveOff("Approach expired");break;}
                    if(!flyingIn&&duration>2&&(range>3000||Error.z>80||guest.gearDeployed&&range>500||
                       Vector3.Dot(guest.transform.forward,ship.transform.forward)<.45f))
                    {WaveOff("Clear of approach");break;}
                    if(range>900&&depth>0){depth=MoveTowards(depth,0,dt/EmptyTravel);state="INBOUND";break;}
                    if(range>900&&open<=0){state="INBOUND";break;}
                    open=MoveTowards(open,range<900?1:0,dt/DoorTime);
                    index=MoveTowards(index,open>=.1f?1:0,dt/IndexTime());
                    if(open>=1&&index>=1)depth=MoveTowards(depth,1,dt/EmptyTravel);
                    else depth=MoveTowards(depth,0,dt/EmptyTravel);
                    state=depth>=1?"READY":"EXTENDING";
                    message=caution;
                    if(caution!=null||depth<1||guest.gearDeployed||guest.gearState!=LandingGear.GearState.LockedRetracted)break;
                    if(Remote&&!Confirms(1)||!Envelope(Error,Remote)||!Clear(guest))break;
                    if(!flyingIn)Couple();
                    stage=Stage.Capture;duration=0;state="CATCH";strength=0;
                    if(guest.LocalSim)
                    {
                        restore=!guest.simplePhysics;
                        Suspended.Add(guest);
                        if(restore)guest.SetSimplePhysics();
                    }
                    Plugin.InfoLine($"{label} / #{guest.NetId} / capture at {range:F1} m");
                    break;
                case Stage.Capture:
                    if(duration>12||range>42+(Remote?LagDistance:0)){WaveOff("Capture missed");break;}
                    if(StableAtHook())
                    {
                        Lock();
                        restart=guest.Ignition;
                        if(restart)guest.NetworkIgnition=false;
                        state="HOISTING";stage=Stage.Hoist;duration=0;
                        Plugin.InfoLine($"{label} / #{guest.NetId} / hard dock");
                    }
                    break;
                default:DockedStep(dt);break;
            }
        }
        internal Aircraft servedLast;
        internal void Reel()
        {
            // A damped winch pulls only inside the pickup envelope. Match the
            // carrier's angular motion before the fixed mechanical latch closes.
            float dt=Time.fixedDeltaTime;
            var body=guest.rb;
            var rotation=ship.transform.rotation*Quaternion.Inverse(body.rotation);
            rotation.ToAngleAxis(out float angle,out var axis);
            if(angle>180)angle-=360;
            var w=carrier.rb.angularVelocity;
            if(angle>.001f||angle<-.001f)w+=axis*Clamp(angle*Deg2Rad*3,-.54f,.54f);
            var target=PointVelocity+Vector3.ClampMagnitude((Point-body.position)*1.45f,8);
            strength=MoveTowards(strength,1,dt*2);
            var accel=Vector3.ClampMagnitude((target-body.linearVelocity)*9,22);
            body.AddForce(strength*accel,ForceMode.Acceleration);
            body.AddTorque(Vector3.ClampMagnitude((w-body.angularVelocity)*16,3),ForceMode.Acceleration);
        }
        void Unhook(bool release)
        {
            RestoreWings();
            kick=release;
            StartEngines();
            // Setting connectedBody to null would anchor the joint at a
            // world-space coordinate until Destroy runs at the end of frame.
            var retiring=latch;
            if(latch){U.Destroy(latch);latch=null;}
            var a=guest;
            if(a)Arrival.Released(this,a);
            if(!ReferenceEquals(a,null))Suspended.Remove(a);
            if(a&&!a.disabled)
            {
                bool push=release&&a.LocalSim&&a.rb&&carrier&&carrier.rb;
                bool expand=restore&&a.simplePhysics&&a.networked&&a.LocalSim;
                if(push||expand)
                {
                    if(expand)Suspended.Add(a);
                    var transfer=a.gameObject.AddComponent<ReleasePhysics>();
                    transfer.aircraft=a;transfer.retiring=retiring;
                    transfer.push=push;transfer.expand=expand;
                    if(push)
                    {
                        transfer.down=-ship.transform.up;
                        transfer.target=Vector3.Dot(PointVelocity,transfer.down)+7.2f;
                    }
                }
                var crew=a.pilots[0];
                if(director!=null&&crew&&crew.currentState==director&&!crew.dead&&!crew.ejected)
                    crew.SwitchState(director.original??(a.Player?(PilotBaseState)crew.playerState:crew.AICombatState));
            }
            if(controls==this)
            {
                if(a&&a.pilots[0]&&director!=null&&release)
                    Native.Set(a.pilots[0].playerState,"simulatedThrottle",.82f);
                controls=null;
            }
            flyingIn=false;restore=false;director=null;guest=null;
        }
        internal void WaveOff(string reason,bool immediate=false)
        {
            if(stage<Stage.Approach)return;
            if(!immediate&&stage>=Stage.Hoist&&(latch||Remote)&&guest&&guest.rb&&!guest.disabled&&carrier&&depth<.995f)
            {
                if(!emergency)StartDown(true);
                message=reason;
                return;
            }
            Unhook(stage>=Stage.Hoist||stage==Stage.Capture&&Error.magnitude<6);
            state="WAVE OFF";message=reason;stage=Stage.Return;
            Plugin.InfoLine(label+" / "+reason);
        }
    }
}
