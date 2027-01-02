using HarmonyLib;
using NuclearOption.Jobs;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal enum FlapSchedule { Automatic, Up, Down }
        internal FlapSchedule flaps;
        internal bool speedBrake,wheelHold;
        // The native job normally drives the four 48 m2 flaps together with
        // the undercarriage. Override only those channels on this aircraft.
        // Leave the actual gear and every pitch/roll control independent.
        internal static void InstallFlaps(Harmony hooks)
        {
            hooks.Patch(AccessTools.Method(typeof(ControlSurface),nameof(ControlSurface.UpdateJobFields)),
                postfix:new HarmonyMethod(typeof(Palisade),nameof(ScheduleFlap)));
        }
        static void ScheduleFlap(bool ___flap,Aircraft ___aircraft,UnitPart ___attachedSurface,
            PtrAllocation<ControlSurfaceFields> ___JobFields,float ___pitchRange,float ___servoSpeed)
        {
            if(!___flap||!Plugin.IsOurs(___aircraft)||!___JobFields.IsCreated||
                !___aircraft.TryGetComponent<Palisade>(out var ship))return;
            ref var job=ref ___JobFields.Ref();
            if(job.IsDetached)return;
            bool captain=___aircraft.LocalSim&&___aircraft.Player&&ship.LiveCrew;
            var schedule=captain?ship.flaps:FlapSchedule.Automatic;
            if(schedule!=FlapSchedule.Automatic)job.gearState=schedule==FlapSchedule.Up?
                LandingGear.GearState.LockedRetracted:LandingGear.GearState.LockedExtended;
            // Each wing opens its inboard/outboard panels in opposition,
            // limiting the net pitching moment. Their real AeroParts supply
            // the drag. Native servos also fly them back to neutral on release.
            bool split=captain&&ship.speedBrake;
            if(split||!job.flap&&Abs(job.currentPitch)>.3f)
            {
                job.flap=false;
                job.pitchRange=22;job.servoSpeed=12;
                job.controlInputs.pitch=split?(___attachedSurface.name.EndsWith(".06")?-1:1):0;
                job.controlInputs.roll=0;
                job.controlInputs.yaw=0;
            }
            else if(!job.flap)
            {
                job.flap=true;job.pitchRange=___pitchRange;job.servoSpeed=___servoSpeed;
            }
        }
        bool WheelsDown()
        {
            foreach(var pair in trucks)
                if(pair.Value.controller&&pair.Key&&!pair.Key.IsDetached()&&pair.Value.controller.WeightOnWheel(.01f))return true;
            return false;
        }
        bool CanSplit=>!guided&&plane.speed>108&&plane.radarAlt>130&&
            plane.gearState==LandingGear.GearState.LockedRetracted&&!DirectorTraffic&&Powered&&
            Health("FLAP.P.06")>.2f&&Health("FLAP.S.06")>.2f&&
            Health("FLAP.P.08")>.2f&&Health("FLAP.S.08")>.2f;
        void ApplyFlightControls()
        {
            if(!Active||!LiveCrew){wheelHold=speedBrake=false;flaps=FlapSchedule.Automatic;return;}
            if(flaps==FlapSchedule.Down&&plane.speed>125)flaps=FlapSchedule.Automatic;
            if(speedBrake&&!CanSplit)speedBrake=false;
            if(wheelHold)
            {
                if(!WheelsDown()||guided||plane.GetInputs().throttle>.65f)wheelHold=false;
                else plane.GetInputs().brake=1;
            }
        }
        internal string BrakeSelect()
        {
            if(wheelHold||speedBrake){speedBrake=wheelHold=false;return "BRAKES RELEASED";}
            if(WheelsDown())
            {
                if(plane.GetInputs().throttle>.65f)return "REDUCE THROTTLE";
                wheelHold=true;
                return "WHEEL BRAKES HELD";
            }
            if(!CanSplit)return guided?"SPEED BRAKE   MANUAL FLIGHT ONLY":"SPEED BRAKE INHIBITED";
            speedBrake=true;
            return "SPEED BRAKE OUT";
        }
        internal string FlapSelect()
        {
            if(speedBrake)return "RETRACT SPEED BRAKE";
            if(flaps==FlapSchedule.Automatic)
            {
                flaps=FlapSchedule.Up;
                return "FLAPS UP";
            }
            if(flaps==FlapSchedule.Up&&plane.speed<=120)
            {
                flaps=FlapSchedule.Down;
                return "FLAPS DOWN";
            }
            bool high=flaps==FlapSchedule.Up;
            flaps=FlapSchedule.Automatic;
            return high?"FLAPS AUTO   HIGH SPEED":"FLAPS FOLLOW GEAR";
        }
    }
}
