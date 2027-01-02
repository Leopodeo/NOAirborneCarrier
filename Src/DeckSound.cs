using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        AudioSource touch,indicator;
        float nextClick,nextIndication,nextReject;
        internal void Indicate(Fx cue)
        {
            if(!plane||Mechanics.Signals<=0||Time.timeScale<=0)return;
            // A real warning takes precedence over a recent button tick.
            if(Time.unscaledTime<(cue==Fx.Reject?nextReject:nextIndication))return;
            if(cue==Fx.Reject)nextReject=Time.unscaledTime+.55f;
            if(!indicator)indicator=Mechanics.Source(plane,"Intercom",false);
            nextIndication=Time.unscaledTime+(cue==Fx.Tick?.095f:.38f);
            // The short low reject tone has much less energy than a key tick.
            Mechanics.Once(indicator,cue,Mechanics.Signals*(cue==Fx.Tick?.16f:cue==Fx.Reject?.73f:.37f),
                cue==Fx.Tick?.69f:cue==Fx.Reject?.74f:.57f);
        }
        void Click(string id)
        {
            if(!InSeat||Time.unscaledTime<nextClick)return;
            nextClick=Time.unscaledTime+.032f;
            if(id.StartsWith("adjust"))
            {
                if(Powered)Indicate(Fx.Tick);
                return;
            }
            if(Mechanics.Gain<=0)return;
            if(!touch)touch=Mechanics.Source(plane,"Instrument switch",false);
            Fx cue=Fx.Switch;float pitch=1;
            if(id=="gear"){cue=Fx.Lever;pitch=.88f;}
            else if(id=="arm"||id.StartsWith("guard")){cue=Fx.Guard;pitch=.76f;}
            else if(id=="release"){cue=Fx.Push;pitch=.71f;}
            else if(id.StartsWith("dial")||id=="port"||id=="starboard"||id=="brt"||id=="flood"||id=="ew")
            {cue=Fx.Detent;pitch=id=="port"?.87f:.96f;}
            else if(id.StartsWith("pad")||id.StartsWith("cmd")||id.StartsWith("key")||id.StartsWith("page")||id=="view")
            {cue=Fx.Push;pitch=1.015f+.021f*(id[id.Length-1]%5);}
            else if(id.StartsWith("gen")||id=="nav"||id=="radar"||id=="iff")
            {cue=Fx.Toggle;pitch=.84f+.03f*(id[id.Length-1]%4);}
            else pitch=id=="flare"?.76f:.926f;
            float level=cue switch
            {
                Fx.Toggle=>.38f,
                Fx.Detent=>.50f,
                Fx.Push=>.45f,
                Fx.Lever=>.42f,
                _=>.40f
            };
            Mechanics.Once(touch,cue,level*Mechanics.Gain,pitch);
        }
        void SwitchResponse(string id,string result)
        {
            if(!InSeat||!Powered)return;
            if(id=="release"&&bays[lane]?.stage!=Stage.Traverse&&result!="REQUEST SENT"||
               id=="arm"&&armedUntil<=Time.time&&result!="SAFE"&&result!="REQUEST SENT"||
               id=="gear"&&(result=="GEAR LOCKED ON GROUND"||result=="GEAR IN TRANSIT"))
                Indicate(Fx.Reject);
            else if(id=="arm"&&armedUntil>Time.time)Indicate(Fx.Tick);
        }
    }

    internal sealed partial class Bay
    {
        Stage heard;
        float oldHeight,oldDoor,oldIndex,runUntil;
        AudioSource mechanism,drive,pump,serviceRig;
        bool oldBlocked,oldEmergency;
        int progress;

        internal void Signal(Fx id)
        {
            if(ship&&carrier&&guest&&GameManager.IsLocalAircraft(guest))ship.Indicate(id);
        }
        int ServiceMarker=>stage!=Stage.Service||park?0:duration>=ServiceTime*.84f?4:
            duration>=ServiceTime*.61f?3:duration>=ServiceTime*.375f?2:duration>=ServiceTime*.1f?1:0;
        void ServiceAudio(float gain,int marker,bool crossed)
        {
            bool fresh=carrier.IsServer||ship.linked&&Time.unscaledTime-ship.receivedAt<.55f;
            bool operating=stage==Stage.Service&&fresh&&!park&&ship.Powered;
            if(operating&&crossed)
            {
                if(!serviceRig)serviceRig=Mechanics.Source(carrier,label+" station",true,16,215);
                serviceRig.transform.localPosition=center+new Vector3(side==0?-4.1f:4.1f,1.3f,1.8f);
                Fx cue=marker==1?Fx.Coupler:marker==2?Fx.Transfer:marker==3?Fx.Loader:Fx.Vent;
                float volume=marker==1?.37f:marker==2?.36f:marker==3?.17f:.20f;
                Mechanics.Once(serviceRig,cue,gain*volume,marker==3?.88f:.95f);
            }
            bool running=operating&&duration>=ServiceTime*.165f&&duration<ServiceTime*.845f;
            Mechanics.Loop(ref pump,carrier,Fx.Pump,center+Vector3.up*2,running?gain*.16f:0,
                .87f,17,210,.16f+side*.37f,.43f);
        }
        internal void AudioStep()
        {
            if(stage==Stage.Stowed&&heard==Stage.Stowed&&(!drive||drive.volume<=0)&&(!pump||pump.volume<=0))return;
            var before=heard;
            float priorDepth=oldHeight;
            bool moving=Abs(oldDoor-open)>.0001f||Abs(priorDepth-depth)>.0001f||Abs(oldIndex-index)>.0001f;
            bool opening=open>0&&oldDoor==0;
            bool closing=open==0&&oldDoor>0;
            bool rising=depth<priorDepth;
            bool retracting=stage==Stage.Depart&&Retracting;
            bool emergencyNow=stage==Stage.Depart&&Evacuating;
            bool alarm=retracting&&!oldBlocked||emergencyNow&&!oldEmergency;
            heard=stage;oldHeight=depth;oldDoor=open;oldIndex=index;
            oldBlocked=retracting;oldEmergency=emergencyNow;
            // Advance the clock even outside earshot. When joining mid-service,
            // wait for the next physical event instead of replaying the last one.
            int marker=ServiceMarker;
            bool crossed=marker>progress&&(before==Stage.Service||before==Stage.Hoist);
            progress=marker;
            if(!GameManager.IsHeadless&&Time.timeScale>0)
            {
                if(alarm)Signal(Fx.Reject);
                else if(stage==Stage.Inside&&before==Stage.Service)
                    Signal(!string.IsNullOrEmpty(message)&&!message.StartsWith("Service complete")?Fx.Reject:Fx.Confirm);
                else if(stage==Stage.Capture&&before==Stage.Approach)Signal(Fx.Tick);
            }
            float gain=Mechanics.Gain;
            if(gain<=0||Time.timeScale<=0||!CameraStateManager.i||!carrier||!ship.parts[wall]||
                ship.parts[wall].IsDetached()||(CameraStateManager.i.transform.position-ship.transform.position).sqrMagnitude>255*255)
            {
                Mechanics.Quiet(drive);Mechanics.Quiet(pump);return;
            }
            if(!mechanism)
            {
                if(!Busy&&!moving)return;
                mechanism=Mechanics.Source(carrier,label+" catches",true,17,260);
                drive=Mechanics.Source(carrier,label+" motor",true,17,265);
                drive.clip=Mechanics.Clip(Fx.Hoist);drive.loop=true;drive.volume=0;
            }
            mechanism.transform.localPosition=Cradle;
            bool away=stage==Stage.Return&&(before==Stage.Depart&&kick||
                (before==Stage.Lower||before==Stage.Hold)&&type&&message==type.code+" away");
            if(stage==Stage.Hoist&&(before==Stage.Capture||before==Stage.Approach))
                Mechanics.Once(mechanism,Fx.Latch,gain*.485f,.75f);
            else if(away)Mechanics.Once(mechanism,Fx.Release,gain*.43f,.89f);
            else if(closing)Mechanics.Once(mechanism,Fx.Seal,gain*.295f,.78f);
            else if(opening)Mechanics.Once(mechanism,Fx.Shutter,gain*.39f,.78f);
            else if((priorDepth<1&&depth>=1||priorDepth>0&&depth==0)&&stage!=Stage.Capture)
                Mechanics.Once(mechanism,Fx.Downlock,gain*.265f,.72f);
            // Direction and load affect the motor. The hold band bridges
            // the owner's 10 Hz deck samples between consecutive frames.
            if(moving)runUntil=Time.time+.185f;
            float power=Time.time<runUntil?gain*(open<.99f?.095f:.16f):0;
            float rate=open<.99f?.71f:!moving&&drive?drive.pitch:rising?.97f:.84f;
            Mechanics.Loop(ref drive,carrier,Fx.Hoist,center+Vector3.up*2,power,rate,17,265,side*.37f);
            ServiceAudio(gain,marker,crossed);
        }
    }
}
