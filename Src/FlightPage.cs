using System;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal void FlightPage(Mfd m)
        {
            bool auto=guided&&plane.radarAlt>45;
            bool recovery=Receiving(bays[0])||Receiving(bays[1]);
            bool canGuide=plane.radarAlt>60&&Powered;
            void Mode(int i,string title,bool lit,bool allowed)
            {
                m.Key(4+i*101,42,99,36,title,allowed?()=>SetDirectorMode(i):null,
                    lit?amber:allowed?green:cyan);
            }
            Mode(0,"MAN",!auto,true);
            Mode(1,"TRK",auto&&!turning&&!OnLiftSpeed&&!OnLeg,canGuide);
            Mode(2,"ORB L",auto&&turning&&leftOrbit,canGuide&&!DirectorTraffic);
            Mode(3,"ORB R",auto&&turning&&!leftOrbit,canGuide&&!DirectorTraffic);
            Mode(4,"LIFT",OnLiftSpeed,canGuide&&(!recovery||OnLiftSpeed));

            var velocity=plane.rb?plane.rb.linearVelocity:Vector3.zero;
            var ground=Flat(velocity);
            float track=ground.sqrMagnitude>4?Azimuth(ground):Heading;
            float air=(velocity-plane.GetWindVelocity()).magnitude;
            bool radius=auto&&turning;
            var mode=radius?"RAD KM":OnLeg?"DIRECT":"TRK";
            void Demand(int i,string title,string target,string actual)
            {
                int x=5+i*169;
                bool enabled=DirectorAdjustable(i);
                m.Text(x+81,85,title,cyan);
                m.Key(x,107,36,37,"-",enabled?()=>DirectorDial(i,-1):null);
                m.Text(x+81,115,target,auto?green:paper,3);
                m.Key(x+126,107,36,37,"+",enabled?()=>DirectorDial(i,1):null);
                m.Text(x+81,151,actual,paper);
            }
            string hdg=Compass(track).ToString("000")+"°";
            Demand(0,mode,!auto?"---":radius?(OrbitRadius*.001f).ToString("F1"):Compass(course).ToString("000"),"TRK "+hdg);
            Demand(1,Metric?"ALT M":"ALT FT",auto?RoundToInt(Height(targetAltitude)).ToString():"---",
                "ALT "+RoundToInt(Height(Altitude)));
            Demand(2,Metric?"TAS KM/H":"TAS KT",auto?RoundToInt(SpeedUnits(ManagedSpeed)).ToString():"---",
                "TAS "+RoundToInt(SpeedUnits(air)));
            m.d.Fill(4,171,504,1,line);
            bool groundBrake=wheelHold||WheelsDown();
            string gearText=plane.gearState==LandingGear.GearState.LockedExtended?"GEAR DN":
                plane.gearState==LandingGear.GearState.LockedRetracted?"GEAR UP":"GEAR ...";
            m.Key(5,178,150,37,gearText,WheelsDown()?null:SwitchGear);
            string flapText=flaps==FlapSchedule.Automatic?"AUTO":flaps==FlapSchedule.Up?"UP":"DN";
            m.Key(160,178,170,37,speedBrake?"SPLIT":"FLAP "+flapText,speedBrake?null:FlapSelect);
            m.Key(335,178,172,37,groundBrake?wheelHold?"PARK ON":"PARK OFF":speedBrake?"SPD BRK ON":"SPD BRK",
                groundBrake||speedBrake||CanSplit?BrakeSelect:null,wheelHold||speedBrake?amber:(Color32?)null);

            m.Key(5,221,119,37,"MAP",()=>RoutePicker.Begin(this));
            m.Key(129,221,119,37,"BASE",NearestFix);
            m.Key(253,221,132,37,OnLeg?"STOP":"DIRECT",
                OnLeg||hasFix&&canGuide&&!DirectorTraffic?Direct:null,OnLeg?amber:(Color32?)null);
            m.Key(390,221,117,37,"CLR",hasFix?()=>{hasFix=directTo=false;return "WAYPOINT CLEAR";}:null);
            if(hasFix)
            {
                var delta=Leg;
                float closing=Vector3.Dot(ground,delta.normalized);
                int seconds=CeilToInt(delta.magnitude/Max(1,closing));
                var eta=closing<10?"--:--":(seconds/60).ToString("00")+":"+(seconds%60).ToString("00");
                m.Text(256,267,fixName+"  "+Compass(Azimuth(delta)).ToString("000")+"°   "+
                    (delta.magnitude*.001f).ToString("F1")+" KM   ETE "+eta,OnLeg?green:paper);
            }
            else m.Text(256,267,"MARK ON MAP OR USE NEAREST BASE",cyan);
            bool limited=auto&&CruiseDemand<targetSpeed;
            string state=recovery?"RECOVERY SPEED":OnLiftSpeed?"LIFT HOLD":
                OnLeg&&routeFloor>targetAltitude?"TERRAIN CLIMB":limited?"TURN SPEED LIMIT":
                !canGuide?"DIRECTOR INHIBIT":DirectorTraffic?"TRAFFIC":OnLeg?"WAYPOINT":"";
            m.Text(256,294,"AGL "+RoundToInt(Height(plane.radarAlt))+(Metric?" M":" FT")+"   "+state,
                state.Length>0?amber:paper);
        }
    }
}
