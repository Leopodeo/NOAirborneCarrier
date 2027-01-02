using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    // Commands are built from the same rectangles as the glass. Coordinates
    // are always in physical display pixels, independent of resolution/FOV.
    internal sealed class Mfd
    {
        internal readonly Display d;
        internal readonly List<Palisade.Push> keys=new List<Palisade.Push>();
        int used;
        internal Mfd(Display display){d=display;}
        internal void Begin(){used=0;d.Clear();}
        internal void End()
        {
            if(keys.Count>used)keys.RemoveRange(used,keys.Count-used);
            d.Upload();
        }
        internal void Text(int x,int y,string text,Color32 color,int scale=2,bool center=true)
        {
            if(string.IsNullOrEmpty(text))return;
            int width=center?2*Min(x,512-x):512-x;
            float aspect=Clamp(width/(float)(Max(1,text.Length)*6*scale),.68f,1);
            d.Text(x,y,text.ToUpperInvariant(),color,scale,center,aspect);
        }
        internal void Key(int x,int y,int w,int h,string label,Func<string> click,Color32? tone=null)
        {
            var c=tone??(click==null?cyan:green);
            d.Fill(x,y,w,h,click==null?ink:slate);
            d.Frame(x,y,w,h,click==null?line:c,click==null?1:2);
            if(!string.IsNullOrEmpty(label))
            {
                int scale=h>=35&&label.Length*16<=w-8?3:2;
                int count=Max(1,(w-5)*10/(41*scale));
                string text=label.Length>count?label.Substring(0,Max(0,count-1))+">":label;
                d.Text(x+w/2,y+(h-7*scale)/2,text.ToUpperInvariant(),c,scale,true,
                    Clamp((w-6f)/(6*scale*text.Length),.67f,1));
            }
            if(click==null)return;
            if(used==keys.Count)keys.Add(new Palisade.Push{id="adjustTouch"+used});
            var k=keys[used++];
            k.position=new Vector3(x+w*.5f,y+h*.5f,0);k.w=w*.5f;k.h=h*.5f;
            k.label=label;k.action=click;
        }
        internal Palisade.Push At(float x,float y)
        {
            for(int i=used-1;i>=0;i--)
            {
                var k=keys[i];
                if(Abs(k.position.x-x)<=k.w&&Abs(k.position.y-y)<=k.h)return k;
            }
            return null;
        }
    }

    public sealed partial class Palisade
    {
        internal Mfd command;
        internal int commandTab;
        int wingOffset,feedMode;
        string feedbackLine;
        float feedbackEnd;
        static readonly string[] tabs={"DECK","WING","FIT","WPN","ENG","FLT","CAM"};
        static readonly Quaternion terminalFace=Quaternion.Euler(0,-.72f*Rad2Deg,0)*Quaternion.Euler(.65f*Rad2Deg,0,0);
        static readonly Vector3 terminal=new Vector3(-1.401f,4.981f,66.59f);
        static readonly Quaternion padFace=Quaternion.Euler(1.13f*Rad2Deg,0,0);
        static readonly Quaternion overhead=Quaternion.Euler(-90+.185f*Rad2Deg,0,0);
        internal readonly List<Push> hardware=new List<Push>();
        readonly float[] dialTurn=new float[4];
        int dialFocus;
        string digits="";
        float digitExpiry;
        internal string SelectTab(int tab,bool mirror=false)
        {
            if(!Powered)return "NO POWER";
            if(commandTab!=tab){digits="";batchDeadline=0;}
            commandTab=tab;
            if(mirror)page=4;
            nextPage=0;
            return tabs[tab]+" SELECTED";
        }
        internal void ReportAction(string response)
        {
            feedbackLine=response;
            feedbackEnd=Time.unscaledTime+2.6f;
            nextPage=0;
        }
        void RenderTerminal()
        {
            var m=command;
            m.Begin();
            for(int i=0;i<tabs.Length;i++)
            {
                int index=i;
                int x=i*73+1;
                m.Key(x,1,71,35,"",()=>SelectTab(index),i==commandTab?amber:green);
                m.keys[i].label=tabs[i];
                m.d.Text(x+35,9,tabs[i],i==commandTab?amber:green,3,true,.84f);
            }
            switch(commandTab)
            {
                case 0:DeckControl(m);break;
                case 1:WingControl(m);break;
                case 2:FitPage(m);break;
                case 3:WeaponsPage(m);break;
                case 4:EngineeringPage(m);break;
                case 5:FlightPage(m);break;
                case 6:CameraControl(m);break;
            }
            bool notice=Time.unscaledTime<feedbackEnd&&!string.IsNullOrEmpty(feedbackLine);
            string line=notice?feedbackLine:armedUntil>Time.time?(lane==0?"PORT":"STBD")+" ARMED  "+CeilToInt(armedUntil-Time.time)+" S":
                (lane==0?"PORT":"STBD")+"   "+Stock(0)+"/"+Stock(1)+"   FUEL "+RoundToInt(plane.GetFuelQuantity()/1000)+" T";
            m.Text(196,333,line.Length>43?line.Substring(0,42)+">":line,notice||armedUntil>Time.time?amber:paper);
            m.Key(395,323,115,35,page==4?"RADAR":"MIRROR",()=>{page=page==4?0:4;return page==4?"MAIN DISPLAY":"RADAR";});
            m.End();
        }
        internal Vector3 TerminalPoint(float x,float y,bool mirror=false)=>transform.TransformPoint(mirror?
            origin+face*new Vector3(-.809f+(x/512-.5f)*.398f,.001f+(.5f-y/360)*.268f,-.008f):
            terminal+terminalFace*new Vector3((x/512-.5f)*.389f,.039f+(.5f-y/360)*.268f,-.016f));
        Push TerminalPick(Vector3 eye,Vector3 dir)
        {
            // Each panel has its own basis. Only accept hits in front of the seat.
            Push pick=null;float nearest=float.PositiveInfinity;
            void Panel(Vector3 center,Quaternion rotation,float width,float height)
            {
                var inv=Quaternion.Inverse(rotation);
                var p=inv*(eye-center);var v=inv*dir;
                if(v.z<=.001f)return;
                float t=-p.z/v.z;
                if(t<0||t>=nearest)return;
                var hit=p+t*v;
                if(Abs(hit.x)>width/2||Abs(hit.y)>height/2)return;
                nearest=t;
                pick=command.At((.5f+hit.x/width)*512,(.5f-hit.y/height)*360);
            }
            if(!blank&&command!=null&&(startup==null||startup.Complete))
            {
                Panel(terminal+terminalFace*new Vector3(0,.039f,-.016f),terminalFace,.389f,.268f);
                if(page==4)Panel(origin+face*new Vector3(-.809f,.001f,-.008f),face,.398f,.268f);
            }
            if(!blank&&(page==0||page==2)&&!video&&(startup==null||startup.Complete))
            {
                var inv=Quaternion.Inverse(face);
                var p=inv*(eye-origin)-new Vector3(-.809f,.001f,-.008f);
                var v=inv*dir;
                if(v.z>.001f&&p.z<0)
                {
                    var q=p-v*(p.z/v.z);
                    if(Abs(q.x)<.199f&&Abs(q.y)<.134f)
                    {
                        float x=(.5f+q.x/.398f)*512,y=(.5f-q.y/.268f)*360;
                        var target=page==2?StructureKey(x,y):RadarKey(x,y);
                        if(target!=null)return target;
                    }
                }
            }
            foreach(var k in hardware)
            {
                var inv=Quaternion.Inverse(k.rot);
                var p=inv*(eye-k.position);var v=inv*dir;
                if(v.z<=.001f)continue;
                float t=-p.z/v.z;
                if(t<0||t>=nearest)continue;
                var a=p+t*v;
                if(Abs(a.x)<=k.w&&Abs(a.y)<=k.h){nearest=t;pick=k;}
            }
            return pick;
        }
        void LinkHardware()
        {
            void Key(string id,string label,Vector3 pos,Quaternion rot,float w,float h,Func<string> action)
            {
                hardware.Add(new Push{id=id,label=label,position=pos,rot=rot,w=w,h=h,action=action});
            }
            void Front(string id,string label,float x,float y,float w,float h,Func<string> action,float z=-.008f)
                =>Key(id,label,origin+face*new Vector3(x,y,z),face,w,h,action);
            Front("caution","MASTER CAUTION / ACK",-.757f,.15f,.022f,.012f,Acknowledge,-.084f);
            Front("monitorL","PORT DECK", -1.264f,.021f,.069f,.066f,()=>SelectLane(0,true));
            Front("monitorR","STARBOARD DECK",-1.124f,.021f,.069f,.066f,()=>SelectLane(1,true));
            Front("storesMfd","ARMAMENT",-.506f,.073f,.071f,.058f,()=>SelectTab(3,true));
            Front("engineMfd","ENGINEERING",0,-.021f,.263f,.109f,()=>SelectTab(4,true));
            Front("flightMfd","FLIGHT DIRECTOR",-.506f,-.088f,.071f,.071f,()=>SelectTab(5,true));
            string[] labels={"MASTER ARM","CIWS AUTO","LASER AUTO","VLS ENABLE","DEPLOY ALL","CANCEL / WAVE OFF","EMERGENCY POWER"};
            Func<string>[] tasks={ToggleMaster,ToggleGuns,ToggleLaser,ToggleVls,Batch,AbortDeck,EmergencyPower};
            for(int i=0;i<7;i++)
            {
                int n=i;float x=(n-3)*.058f;
                Key("cmd"+i,tabs[i],terminal+terminalFace*new Vector3(x,-.126f,-.023f),terminalFace,.026f,.017f,()=>SelectTab(n));
                Key(i<4?"guard"+i:"cmd"+(i+3),labels[i],terminal+terminalFace*new Vector3(x,-.195f,i<4?-.042f:-.026f),terminalFace,.024f,.025f,tasks[i]);
            }
            for(int i=0;i<8;i++)
            {
                int n=i;
                var pivot=new Vector3(i<4?-.679f:.679f,5.783f,66.326f);
                var strip=pivot+Quaternion.Euler(-90-.165f*Rad2Deg,0,0)*new Vector3(0,-.301f,.006f);
                Key("start"+n,"ENGINE "+(n+1)+" FUEL VALVE",strip+overhead*new Vector3(-.321f+(i%4-1.5f)*.064f,0,-.037f),overhead,.026f,.028f,()=>EngineValve(n));
            }
            string[] keys={"1","2","3","SEL","4","5","6","CLR","7","8","9","FIT","-","0","+","ENT"};
            for(int i=0;i<2;i++)
            {
                var pad=new Vector3((i-.5f)*.315f,4.814f,66.733f);
                for(int j=0;j<16;j++)
                {
                    string key=keys[j];
                    Key("pad"+(16*i+j),"ENTRY  "+key,pad+padFace*new Vector3((j%4-1.5f)*.055f,.019f-j/4*.051f,-.016f),padFace,.023f,.021f,()=>EntryKey(key));
                }
                for(int j=0;j<2;j++)
                {
                    int n=2*i+j;
                    Key("dial"+n,new[]{"COURSE / RADIUS","ALTITUDE","SPEED","RADAR RANGE"}[n]+"  /  SCROLL TO ADJUST",pad+padFace*new Vector3((j*2-1)*.081f,.123f,-.028f),padFace,.031f,.033f,()=>ChooseDial(n));
                }
            }
        }
        string ChooseDial(int n)
        {
            dialFocus=n;digits="";
            if(n==3){page=0;return "RADAR RANGE";}
            SelectTab(5,true);
            return new[]{"SET COURSE","SET ALTITUDE M","SET SPEED KM/H"}[n];
        }
        internal string TurnDial(int n,int step)
        {
            Click("dial"+n);dialTurn[n]+=step*20;dialFocus=n;digits="";
            if(n==3)
            {
                scopeRange=Clamp(step>0?scopeRange*2:scopeRange/2,10,80);
                page=0;return "RANGE "+scopeRange+" KM";
            }
            return DirectorDial(n,step);
        }
        string EntryKey(string key)
        {
            if(!Powered)return "NO POWER";
            if(key=="FIT")return SelectTab(2,true);
            if(commandTab==2)return FitInput(key);
            if(key=="SEL")return ChooseDial((dialFocus+1)%3);
            if(key=="+"||key=="-")return TurnDial(dialFocus,key=="+"?1:-1);
            if(key=="CLR"){digits="";return "ENTRY CLEARED";}
            if(Time.unscaledTime>digitExpiry)digits="";
            digitExpiry=Time.unscaledTime+12;
            if(key!="ENT")
            {
                if(digits.Length<4)digits+=key;
                return new[]{"HDG ","ALT M ","SPD KM/H ","RNG "}[dialFocus]+digits;
            }
            if(!int.TryParse(digits,out var v))return "ENTER VALUE";
            if(dialFocus==3)
            {
                if(v!=10&&v!=20&&v!=40&&v!=80)return "USE 10 20 40 80";
                digits="";scopeRange=v;return "RANGE "+v+" KM";
            }
            if(!guided)return "ENGAGE HDG OR ORB";
            if(!DirectorAdjustable(dialFocus))return "LIFT ACTIVE";
            if(dialFocus==0)
            {
                if(turning)return "USE DIAL FOR RADIUS";
                if(v>360)return "COURSE 000 TO 360";
                directTo=false;course=v%360;
            }
            else if(dialFocus==1)
            {
                if(v<650||v>8000)return "ALT 650 TO 8000 M";
                targetAltitude=v;
            }
            else
            {
                if(DirectorTraffic)return "LIFT ACTIVE";
                if(v<360||v>640)return "SPEED 360 TO 640 KM/H";
                targetSpeed=v/3.6f;
            }
            digits="";PatrolOrder();return "DIRECTOR SET  "+v;
        }
    }
}
