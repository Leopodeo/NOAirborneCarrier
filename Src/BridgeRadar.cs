using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        readonly List<(Unit target,int x,int y)> radarPicks=new List<(Unit,int,int)>();
        readonly Push plot=new Push{id="adjustPpi"};
        Unit plotTarget;
        Push RadarKey(float x,float y)
        {
            if(x>=17&&x<116&&y>=46&&y<244)
            {
                int row=(int)((y-46)/42);
                if(y>76+42*row)return null;
                if(row==4){plot.label="AIR WING COMMAND";plot.action=()=>SelectTab(1,true);return plot;}
                return buttons.Find(b=>b.id==(row==0?"key0":row==1?"key1":row==2?"view":"key3"));
            }
            float distance=169;
            Unit closest=null;
            foreach(var p in radarPicks)
            {
                float dx=p.x-x,dy=p.y-y,r=dx*dx+dy*dy;
                if(r<distance&&p.target&&!p.target.disabled){distance=r;closest=p.target;}
            }
            if(!closest||!plane.weaponManager)return null;
            plotTarget=closest;
            plot.label=plane.weaponManager.GetTargetList().Contains(closest)?"DESELECT TRACK":"SELECT TRACK";
            plot.action=ToggleTrack;
            return plot;
        }
        string ToggleTrack()
        {
            var unit=plotTarget;
            var wm=plane.weaponManager;
            if(!wm||!unit||unit.disabled||!unit.NetworkHQ||unit.NetworkHQ==plane.NetworkHQ)return "TRACK LOST";
            if(wm.GetTargetList().Contains(unit)){wm.RemoveTargetList(unit);return "TRACK REMOVED";}
            if(!KnownEnemy(unit))return "NO TRACK SOLUTION";
            wm.AddTargetList(unit);
            return "SELECTED "+unit.definition.code+"   /   WING  STRIKE SEL";
        }
        float checkStarted=-1;
        void BootTerminal()
        {
            var m=command;
            m.Begin();
            m.d.Banner("AC-91   /   START CHECK","BIT");
            if(plane.Ignition&&checkStarted<0)checkStarted=Time.time;
            int stage=checkStarted<0?0:Min(6,1+FloorToInt((Time.time-checkStarted)*2.8f));
            void Row(int index,string tag,bool good)
            {
                int y=55+index*42;
                m.Text(24,y,tag,paper,3,false);
                var tone=index>=stage?cyan:good?green:amber;
                m.Text(430,y,index>=stage?"WAIT":good?"PASS":"CHECK",tone,3);
                m.d.Fill(21,y+28,470,2,line);
            }
            Row(0,"ESSENTIAL BUS",Powered);
            Row(1,"ENGINE CHANNELS",engines.Count==8);
            Row(2,"FLIGHT CONTROLS",Health("BOW")>.25f);
            Row(3,"HANGAR LIFTS",!BayOut(0)&&!BayOut(1));
            Row(4,"CARGO RECEIVER",supply!=null);
            Row(5,"MISSION DISPLAY",scope!=null&&defence!=null);
            m.Text(256,329,stage==0?"ADVANCE THROTTLE":stage==6?"CHECK COMPLETE":"TESTING",green);
            m.End();
        }
    }
}
