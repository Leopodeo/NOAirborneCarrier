using System;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        float batchDeadline,recallDeadline;
        internal void SafeDeck(){armedUntil=batchDeadline=recallDeadline=0;}
        int batchSide,batchRevision;
        uint batchStock;
        internal string SelectLane(int side,bool mirror=false)
        {
            lane=side;armedUntil=batchDeadline=0;
            if(mirror)SelectTab(0,true);
            return side==0?"PORT SELECTED":"STARBOARD SELECTED";
        }
        bool PendingBatch(Bay b)=>b!=null&&batchSide==lane&&batchDeadline>Time.unscaledTime&&batchRevision==b.revision&&batchStock==b.inventory;
        internal string Batch()
        {
            var b=bays[lane];
            if(b==null||!Operations.Local(out var captain)||!CanDirect(captain)||!Powered)return "NO DECK CONTROL";
            armedUntil=0;
            if(b.Deploying)return b.StopDeployment(captain)??"QUEUE CANCELLED";
            string stop=b.Ready(b.Next());
            if(stop!=null){batchDeadline=0;return stop;}
            if(!PendingBatch(b))
            {
                batchSide=lane;batchRevision=b.revision;batchStock=b.inventory;batchDeadline=Time.unscaledTime+4;
                return "CONFIRM "+b.label+" ALL / "+b.stock+" SAVED FITS";
            }
            batchDeadline=0;
            return b.DeployAll(captain)??(DeckLink.Client?"REQUEST SENT":"DEPLOYMENT STARTED");
        }
        string AbortDeck()
        {
            var b=bays[lane];
            if(armedUntil>Time.time||PendingBatch(b)){armedUntil=batchDeadline=0;return "SAFE";}
            if(b==null||!b.Busy&&!b.Deploying)return "NO ACTIVE CYCLE";
            if(b.Deploying)return Batch();
            if(!Operations.Local(out var captain)||!CanDirect(captain))return "NO DECK CONTROL";
            bool wave=b.stage==Stage.Approach;
            if(!wave&&(b.stage<Stage.Traverse||b.stage>Stage.Hold))return "LIFT COMMITTED";
            if(DeckLink.Client)return DeckLink.Ask(new DeckRequest(wave?Order.WaveOff:Order.Cancel,plane.NetId,lane))??"REQUEST SENT";
            if(!plane.IsServer)return "HOST REQUIRED";
            if(wave)b.WaveOff("Wave off");else b.Cancel("Launch cancelled");
            return wave?"WAVE OFF":"CANCELLED";
        }
        string LaunchOne()
        {
            var b=bays[lane];
            if(b==null||!Powered)return "NO DECK CONTROL";
            batchDeadline=0;
            if(armedUntil>Time.time)return Release();
            var why=b.Ready(Operations.DispatchSlot(b));
            if(why!=null)return why;
            armedUntil=Time.time+10;
            return "ARMED / PRESS RELEASE";
        }
        void DeckControl(Mfd m)
        {
            for(int i=0;i<2;i++)
            {
                int side=i;
                var bay=bays[i];
                if(bay==null)continue;
                string state=bay.Damaged?"OFFLINE":bay.Deploying?"ALL":bay.stage==Stage.Standby?"OPEN "+CeilToInt(bay.duration)+"S":bay.state;
                m.Key(2+255*i,41,252,36,(i==0?"PORT ":"STBD ")+bay.stock+" "+state,()=>SelectLane(side),bay.Damaged?red:lane==i?amber:green);
            }
            var b=bays[lane];
            if(b==null){m.Text(256,165,"HANGAR OFFLINE",amber,3);return;}
            int slot=Operations.DispatchSlot(b);
            m.d.Frame(2,81,507,102,line);
            int revision=b.revision;
            for(int j=0;j<b.capacity;j++)
            {
                int rail=j;
                var p=b.berths[j];
                int x=256-RoundToInt((p.z+.5f*p.longitudinal)*500/Berths.Length);
                int y=132+RoundToInt(((lane==0?-p.x:p.x)-.5f*p.wide)*96/Berths.Width);
                int w=Max(4,RoundToInt(p.longitudinal*500/Berths.Length)-2);
                int h=Max(4,RoundToInt(p.wide*96/Berths.Width)-2);
                bool present=b.Loaded(j);
                if(!present){m.d.Frame(x,y,w,h,line,1);continue;}
                bool reachable=!b.Busy&&b.Gate(j,out _);
                string code=Wing.Type(b.manifest[j].kind).code;
                string tag=w>=73?code:(j+1).ToString("00");
                m.Key(x,y,w,h,h>=66?"":tag,reachable?()=>{
                    if(b.side!=lane||b.revision!=revision||!Operations.SelectDispatch(b,rail))return "RAIL CHANGED";
                    batchDeadline=0;
                    return code+"  RAIL "+(rail+1);
                }:(Func<string>)null,j==slot?amber:reachable?green:cyan);
                if(h>=66)
                {
                    int cx=x+w/2,cy=y+h/2-9,r=Min(26,Min((h-24)/2,w/3));
                    var tint=j==slot?amber:reachable?green:cyan;
                    m.d.Stroke(cx-r,cy,cx+r-4,cy,tint,3);
                    for(int s=-1;s<=1;s+=2)
                    {
                        m.d.Stroke(cx-r/2,cy,cx+r/5,cy+s*(r-3),tint,2);
                        m.d.Stroke(cx+r/5,cy+s*(r-3),cx+r/4+3,cy,tint,2);
                        m.d.Stroke(cx+r/2,cy,cx+r-4,cy+s*r/3,tint,2);
                    }
                    m.Text(cx,y+h-21,tag,tint);
                }
            }
            if(b.Busy)
            {
                m.Text(256,190,"DOOR "+RoundToInt(b.open*100)+"%     LIFT "+RoundToInt(b.depth*100)+"%    "+b.state,green);
                string line2=b.guest?(b.stage==Stage.Service?"SERVICE "+CeilToInt(Max(0,b.ServiceTime-b.duration))+" S":
                    $"RANGE {b.Error.magnitude:F0} M   CLOSURE {b.Closing.magnitude:F1} M/S"):b.message;
                m.Text(256,213,line2??(b.Deploying?"DEPLOY ALL   "+b.stock+" LEFT":"RAIL "+(slot+1)),paper);
                if(b.guest&&b.stage==Stage.Approach)m.Text(256,246,$"OFFSET M    X {b.Error.x:F1}    Y {b.Error.y:F1}    Z {b.Error.z:F1}",cyan);
                else m.Text(256,246,b.message,amber);
            }
            else
            {
                var type=Operations.DispatchType(b);
                string name=type&&b.Loaded(slot)?type.code+"  "+Wing.Name(type,Operations.Dial(b,0)):"EMPTY";
                m.Text(256,189,name.Length>38?name.Substring(0,37)+">":name,paper);
                m.Text(256,212,b.message??b.Ready(slot)??"READY   /   RAIL "+(slot+1),amber);
                m.Key(3,234,61,38,"<",()=>StepRail(-1));
                m.Key(68,234,119,38,"STORES",()=>SelectTab(2));
                m.Key(191,234,63,38,">",()=>StepRail(1));
                m.Key(259,234,248,38,"RECOVER AI",b.Recallable?CallHome:(Func<string>)null);
            }
            bool armed=armedUntil>Time.time;
            m.Key(3,277,142,40,b.Busy?b.stage==Stage.Approach?"WAVE OFF":"STOP":armed?"RELEASE":"ARM ONE",
                b.Busy?AbortDeck:(Func<string>)LaunchOne,b.Busy||armed?amber:green);
            m.Key(150,277,202,40,b.Deploying?"STOP ALL":PendingBatch(b)?"CONFIRM ALL":"DEPLOY ALL",
                !b.Busy||b.Deploying?Batch:(Func<string>)null,PendingBatch(b)?red:amber);
            m.Key(357,277,151,40,"CAMERA",()=>CameraSelect(0));
        }
        string StepRail(int step)
        {
            batchDeadline=0;
            int n=Operations.StepDispatch(bays[lane],step);
            return n<0?"NO RAIL":"RAIL "+(n+1);
        }
        void WingControl(Mfd m)
        {
            var list=WingRoster();
            m.Key(3,42,165,40,WingModeLabel,()=>CycleWingMode(1));
            m.Key(171,42,177,40,"STRIKE SEL",StrikeSelected,amber);
            m.Key(351,42,158,40,AutoWing?"AUTO ON":"AUTO OFF",ToggleAutoWing);
            int selected=plane.weaponManager?.GetTargetList()?.Count??0;
            m.Text(256,90,$"ESCORTS {list.Count}    SELECTED {selected}    ASSIGNED {strikeList.Count}",paper);
            wingOffset=Clamp(wingOffset,0,Max(0,(list.Count-1)/4));
            if(list.Count==0)m.Text(256,167,DeckLink.Client?"HOST FLIGHT CONTROL":"NO AIRBORNE ESCORTS",cyan);
            for(int j=0;j<4&&j+wingOffset*4<list.Count;j++)
            {
                var a=list[j+wingOffset*4];
                int y=111+j*41;
                m.Text(5,y+1,a.definition.code+" "+a.NetId+"  "+WingAssignment(a),green,2,false);
                int rounds=0,damaged=0;
                foreach(var station in a.weaponStations)
                {
                    var info=station.WeaponInfo;
                    if(info&&(info.missile||info.bomb||info.glideBomb||info.gun))rounds+=Max(0,station.GetAmmoTotal());
                }
                foreach(var part in a.GetAllParts())if(!part||part.IsDetached()||part.hitPoints<90)damaged++;
                m.Text(5,y+20,$"F {a.GetFuelLevel()*100:F0}%  AMMO {rounds}  DMG {damaged}  {(a.transform.position-transform.position).magnitude*.001f:F1}KM",damaged>0?amber:paper,2,false);
                m.Key(358,y,150,37,RecallPending(a)?"CANCEL":"RECALL",()=>RecallFlight(a));
            }
            m.Key(3,280,62,37,"<",()=>{wingOffset=Max(0,wingOffset-1);return "PREVIOUS";});
            m.Key(69,280,62,37,">",()=>{wingOffset++;return "NEXT";});
            m.Key(136,280,210,37,Time.unscaledTime<recallDeadline?"CONFIRM RTB":"RECALL ALL",()=>{
                if(Time.unscaledTime>=recallDeadline){recallDeadline=Time.unscaledTime+4;return "CONFIRM RECALL ALL";}
                recallDeadline=0;return RecallAllFlights();
            },amber);
            m.Key(350,280,159,37,"DECK",()=>SelectTab(0));
        }
        static readonly string[] views={"LIFT","HOOK","TOP LIFT","LANDING","AFT","VLS"};
        string CameraSelect(int mode)
        {
            feedMode=mode;page=3;nextPage=0;
            return views[mode]+" ON MAIN DISPLAY";
        }
        void CameraControl(Mfd m)
        {
            for(int i=0;i<8;i++)
            {
                int n=i,mode=i<4?i/2:i-2;
                string name=(i<4?(i%2==0?"PORT ":"STBD "):"")+views[mode];
                m.Key(4+(i%2)*253,43+(i/2)*49,249,44,name,()=>{
                    if(n<4)SelectLane(n%2);
                    return CameraSelect(mode);
                },page==3&&feedMode==mode&&(n>=4||n%2==lane)?amber:green);
            }
            m.Text(256,249,supply?.Status??"TOP LIFT STANDBY",paper);
            m.Key(3,277,80,40,"RADAR",()=>{page=0;return "RADAR";});
            m.Key(86,277,80,40,"TGT",()=>{
                if(!plane.targetCam||!plane.targetCam.isActiveAndEnabled)return "NO SENSOR";
                var cam=Native.Get<Camera>(plane.targetCam,"cam");
                if(!cam||!cam.isActiveAndEnabled||!cam.targetTexture)return "NO TARGET IMAGE";
                page=5;return "TARGET CAMERA";
            });
            m.Key(172,277,164,40,"STRUCTURE",()=>{page=2;return "STRUCTURE";});
            m.Key(341,277,166,40,"DIRECTOR",()=>{page=1;return "DIRECTOR";});
        }
    }
}
