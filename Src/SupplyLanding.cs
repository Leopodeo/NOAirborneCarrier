using System;
using UnityEngine;
using static UnityEngine.Mathf;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    internal sealed partial class SupplyLift
    {
        // The pad supports the undercarriage only. Both rotor discs remain in
        // free air. Contact height is measured to the loaded tires on each rig.
        enum LandingPhase { Free,Settle,Lower,Parked,Opening,Slide,Service,Ready,Raise,Evacuate }
        const float Drop=.9f,Travel=1.65f;
        LandingPhase phase;
        float age,depth,slide,loadKg,loadFuel;
        bool expand,clearing,ibis,ownsSuspension;
        CargoRamp ramp;
        CarriedUnit sliding;
        readonly System.Collections.Generic.List<Renderer> hidden=new System.Collections.Generic.List<Renderer>();
        FixedJoint clamp;
        Vector3 initial;
        string caution;
        int packages;
        internal bool Captured=>phase!=LandingPhase.Free;
        internal float Depth=>depth;
        internal float Slide=>slide;
        internal bool LandingMoving=>phase==LandingPhase.Lower||phase==LandingPhase.Raise||
            phase==LandingPhase.Evacuate||phase==LandingPhase.Slide;
        static bool IsIbis(Aircraft a)=>a.definition.jsonKey=="UtilityHelo1";
        static float TireHeight(Aircraft a)=>IsIbis(a)?2.87f:5.11f;
        // The existing private deck link represents a hovering hand-off only.
        // Never attach a donor simulated by another peer to a local joint.
        static bool Wheels(Aircraft a)=>!DeckLink.Online&&!SupplyCargo.Slung(a);
        float Height(Aircraft a)=>DeckLink.Online?13:TireHeight(a)-(Captured&&a==donor?depth*Drop:0);
        static bool WheelsDown(Aircraft a)=>a.gearDeployed&&a.gearState==LandingGear.GearState.LockedExtended;
        internal static bool Secured(Aircraft a)
        {
            if(!SupplyCargo.IsDonor(a))return false;
            foreach(var owner in Palisade.Fleet)
                if(owner&&owner.supply!=null&&owner.supply.Captured&&owner.supply.donor==a)return true;
            return false;
        }
        internal string ActionLabel=>phase==LandingPhase.Parked?"UNLOAD":phase==LandingPhase.Ready?"RAISE":null;
        internal string LandingStatus
        {
            get
            {
                switch(phase)
                {
                    case LandingPhase.Settle:return "Securing wheels";
                    case LandingPhase.Lower:return "Lowering";
                    case LandingPhase.Parked:return "Open cargo ramp";
                    case LandingPhase.Opening:return "Ramp opening";
                    case LandingPhase.Slide:return "Unloading   "+(packages+1);
                    case LandingPhase.Service:return "Servicing";
                    case LandingPhase.Ready:return caution??"Ready to raise";
                    case LandingPhase.Raise:return "Raising";
                    case LandingPhase.Evacuate:return "Emergency lift";
                    default:return "Clear";
                }
            }
        }
        string LandingCue(out string hint)
        {
            hint="HOLD POSITION";
            if(ActionLabel!=null)hint=Plugin.Assist.Value+"  "+ActionLabel+"   /   AUTO "+CeilToInt(Max(0,6-age))+" s";
            else if(phase==LandingPhase.Slide)hint="RAMP   "+RoundToInt(100*slide)+"%";
            else if(phase==LandingPhase.Raise||phase==LandingPhase.Evacuate)hint="PREPARE TO CLIMB";
            return LandingStatus.ToUpperInvariant();
        }
        void Change(LandingPhase next)
        {
            phase=next;age=0;
        }
        void BeginLanding()
        {
            if(!donor.LocalSim||!carrier.LocalSim||Secured(donor)||!WheelsDown(donor))return;
            ramp=donor.GetComponentInChildren<CargoRamp>(true);
            if(!ramp)return;
            ibis=IsIbis(donor);
            loadKg=loadFuel=depth=slide=0;packages=0;caution=null;
            expand=!donor.simplePhysics;
            ownsSuspension=Bay.Suspended.Add(donor);
            if(expand)donor.SetSimplePhysics();
            Change(LandingPhase.Settle);
            Sound(Fx.Coupler);
            Plugin.InfoLine($"Top lift securing #{donor.NetId} on #{carrier.NetId}");
        }
        internal void FixedLanding()
        {
            if(!Captured||!donor||!donor.rb||!carrier||!carrier.rb)return;
            var body=donor.rb;
            var deck=carrier.rb;
            if(phase==LandingPhase.Settle&&!clamp)
            {
                // Capture only at the wheel approach. The joint constrains the
                // two dynamic bodies together and suppresses hull contact.
                initial=Quaternion.Inverse(deck.rotation)*(body.position-deck.position);
                if((initial-Vector3.up*(Surface+TireHeight(donor))).sqrMagnitude>49)
                {
                    EndLanding(false);return;
                }
                body.rotation=deck.rotation;
                clamp=body.gameObject.AddComponent<FixedJoint>();
                clamp.enableCollision=false;
                clamp.autoConfigureConnectedAnchor=false;
                clamp.anchor=Vector3.zero;
                clamp.connectedBody=deck;
                clamp.connectedAnchor=initial;
            }
            if(!clamp)return;
            var goal=Vector3.up*(Surface+TireHeight(donor)-depth*Drop);
            clamp.connectedAnchor=phase==LandingPhase.Settle?
                Vector3.Lerp(initial,goal,SmoothStep(0,1,age/1.6f)):goal;
        }
        void BeginRaising(bool emergency)
        {
            FinishSlide(false);
            CloseRamp();
            Change(emergency?LandingPhase.Evacuate:LandingPhase.Raise);
            Sound(emergency?Fx.Reject:Fx.Hydraulic);
        }
        bool StartSlide()
        {
            sliding=SupplyCargo.NextPallet(ship,donor);
            if(!sliding)return false;
            // Keep the cargo in the donor's real inventory, with live mass
            // and damage, until the conveyor finishes. Avoid drawing a second
            // copy back inside the cargo hold while the load is on the belt.
            if(art)
            {
                foreach(var r in sliding.GetComponentsInChildren<Renderer>(true))
                    if(r&&!r.forceRenderingOff){hidden.Add(r);r.forceRenderingOff=true;}
            }
            Change(LandingPhase.Slide);
            Sound(Fx.Loader);
            return true;
        }
        void FinishSlide(bool accepted)
        {
            if(!accepted)foreach(var r in hidden)if(r)r.forceRenderingOff=false;
            hidden.Clear();
            sliding=null;slide=0;
        }
        void CloseRamp()
        {
            if(!ramp||!ramp.enabled)return;
            // Native ramp otherwise stays open while a pilot is using less
            // than 90% throttle in flight. Let its own actuator fold and latch.
            var field=Native.Field(ramp,"rampState");
            field.SetValue(ramp,Enum.Parse(field.FieldType,"closing"));
        }
        internal void PilotCommand(Aircraft a)
        {
            if(a==donor&&Captured)Command();
        }
        internal bool Command()
        {
            if(!carrier||!carrier.IsServer||!donor||!Available)return false;
            if(phase==LandingPhase.Parked&&ramp)
            {
                // No UnitCargo.Fire call here. A normal drop would create a
                // second live pallet, consume stores too early and hit the deck.
                ramp.OpenDoor(60);
                Change(LandingPhase.Opening);
                return true;
            }
            if(phase==LandingPhase.Ready)
            {
                BeginRaising(false);
                return true;
            }
            return false;
        }
        void LandingStep(float dt)
        {
            if(!Friend(donor)||!donor.LocalSim||!carrier.rb||!ship.Active||
               (phase!=LandingPhase.Settle&&!clamp))
            {
                EndLanding(true);return;
            }
            age+=dt;
            // Loss of lift power or retraction of the transport's gear
            // triggers the accumulator return without accepting more cargo.
            if(phase!=LandingPhase.Evacuate&&(!Available||!WheelsDown(donor)||!ramp||
                !donor.pilots[0]||donor.pilots[0].dead||donor.pilots[0].ejected))
                BeginRaising(true);
            switch(phase)
            {
                case LandingPhase.Settle:
                    if(age>=1.65f&&clamp)
                    {
                        Sound(Fx.Hydraulic);
                        Change(LandingPhase.Lower);
                    }
                    break;
                case LandingPhase.Lower:
                    depth=SmoothStep(0,1,age/Travel);
                    if(age>=Travel){depth=1;Change(LandingPhase.Parked);Sound(Fx.Latch);}
                    break;
                case LandingPhase.Parked:
                case LandingPhase.Ready:
                    if(!donor.Player&&!carrier.Player&&age>=.9f||age>=6)Command();
                    break;
                case LandingPhase.Opening:
                    // The native cargo ramp opens 30/33 degrees under power.
                    if(Abs(Native.Get<float>(ramp,"currentAngle")-Native.Get<float>(ramp,"hingeAngle"))<.2f)
                    {
                        if(!StartSlide())BeginRaising(true);
                    }
                    else if(age>6)BeginRaising(true);
                    break;
                case LandingPhase.Slide:
                    slide=SmoothStep(0,1,age/2.1f);
                    if(age<2.1f)break;
                    // Recheck headroom and the actual rear pallet at the lip of
                    // the receiver. An interrupted or refused slide costs nothing.
                    if(sliding&&SupplyCargo.NextPallet(ship,donor)==sliding&&
                        SupplyCargo.Transfer(ship,donor,out var stores,out var fuel,1))
                    {
                        FinishSlide(true);
                        packages++;
                        loadKg+=stores;loadFuel+=fuel;
                        Sound(Fx.Transfer);
                        if(packages<24&&StartSlide())break;
                    }
                    else FinishSlide(false);
                    CloseRamp();
                    if(packages>0)
                    {
                        Report(loadKg,loadFuel);
                        Change(LandingPhase.Service);
                    }
                    else
                    {
                        caution="No cargo space";Change(LandingPhase.Ready);
                    }
                    break;
                case LandingPhase.Service:
                    if(age<3.6f)break;
                    Change(LandingPhase.Ready);
                    Bay.ServiceGuest(ship,donor,"Top deck",true,donor.GetFuelQuantity(),out caution,out _,out _);
                    Sound(Fx.Confirm);
                    break;
                case LandingPhase.Raise:
                case LandingPhase.Evacuate:
                    depth=MoveTowards(depth,0,dt/(phase==LandingPhase.Raise?Travel:.72f));
                    if(depth<=0&&age>.15f){EndLanding(true);return;}
                    break;
            }
            if(art)
            {
                art.Pose(1,1,2,false);
                art.Landing(depth,slide,ibis,true);
            }
        }
        void Unlock(bool launch)
        {
            FinishSlide(false);
            CloseRamp();
            var latch=clamp;
            if(clamp)U.Destroy(clamp);
            clamp=null;
            if(ownsSuspension&&!ReferenceEquals(donor,null))Bay.Suspended.Remove(donor);
            if(donor&&donor.LocalSim&&donor.rb&&!donor.disabled)
            {
                bool push=launch&&carrier&&carrier.rb;
                bool restore=expand&&donor.simplePhysics&&donor.networked;
                if(push||restore)
                {
                    if(restore)Bay.Suspended.Add(donor);
                    var release=donor.gameObject.AddComponent<TransportDeparture>();
                    release.aircraft=donor;release.retiring=latch;
                    release.expand=restore;release.deck=push?carrier:null;
                    release.wheelDatum=Surface+TireHeight(donor);
                }
            }
            expand=ownsSuspension=false;
            ramp=null;
            Change(LandingPhase.Free);
        }
        void EndLanding(bool launch)
        {
            Unlock(launch);
            depth=slide=0;
            if(art)art.Landing(0,0,ibis,false);
            clearing=true;receiptUntil=Time.time+5;
            if(carrier&&carrier.rb)Sound(Fx.Release);
        }
        internal void Detach()
        {
            if(Captured)Unlock(false);
        }
    }

    // Transport rotors have to take up the load on release. The underside
    // fighter ejector's single impulse is insufficient to lift a loaded VTOL
    // against gravity and the airflow over a moving carrier.
    public sealed class TransportDeparture:MonoBehaviour
    {
        internal Aircraft aircraft,deck;
        internal FixedJoint retiring;
        internal bool expand;
        internal float wheelDatum;
        float elapsed;
        void FixedUpdate()
        {
            if(retiring)return;
            bool flying=aircraft&&aircraft.rb&&aircraft.LocalSim&&!aircraft.disabled;
            if(flying&&deck&&deck.rb&&elapsed<6f)
            {
                var body=aircraft.rb;
                var baseBody=deck.rb;
                var up=baseBody.rotation*Vector3.up;
                var local=Quaternion.Inverse(baseBody.rotation)*(body.position-baseBody.position);
                // Lift-only assist inside a bounded departure corridor. The
                // pilot retains all attitude, throttle and horizontal control.
                if(local.y-wheelDatum<32f&&local.y>0&&Abs(local.z)<76f&&Abs(local.x)<36f)
                {
                    float rate=Vector3.Dot(body.linearVelocity-baseBody.GetPointVelocity(body.position),up);
                    float accel=Clamp((10f-rate)*6f-Vector3.Dot(Physics.gravity,up),0,29f);
                    body.AddForce(up*accel,ForceMode.Acceleration);
                    elapsed+=Time.fixedDeltaTime;
                    return;
                }
            }
            if(expand)
            {
                if(!ReferenceEquals(aircraft,null))Bay.Suspended.Remove(aircraft);
                if(flying&&aircraft.simplePhysics&&aircraft.networked)aircraft.SetComplexPhysics();
            }
            aircraft=null;
            Destroy(this);
        }
        void OnDestroy()
        {
            if(expand&&!ReferenceEquals(aircraft,null))Bay.Suspended.Remove(aircraft);
        }
    }
}
