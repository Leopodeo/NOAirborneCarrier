using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal Display scope,defence,energy;
        readonly List<(Renderer renderer,int index,string tag)> lamps=new List<(Renderer,int,string)>();
        readonly List<(Renderer renderer,int index)> feeds=new List<(Renderer,int)>();
        readonly List<(Transform joint,Vector3 position,string name)> grips=new List<(Transform,Vector3,string)>();
        readonly MaterialPropertyBlock instrumentBinding=new MaterialPropertyBlock();
        readonly Dictionary<string,Texture2D> legends=new Dictionary<string,Texture2D>();
        Color[] lampColors;
        float radarCaution,lockCaution;
        bool video;
        Camera targetDisplay;
        internal int scopeRange=40;
        TargetDetector optical;
        global::Radar radarSource;
        float halfCone,scanBearing=float.NaN,lockBearing=float.NaN;
        List<Aircraft> transponders;
        FactionHQ friendlies;
        float nextIdRefresh;
        string timeLabel;
        float lastHours;
        static bool Metric=>PlayerSettings.unitSystem==PlayerSettings.UnitSystem.Metric;
        static float Height(float metres)=>Metric?metres:metres*3.28084f;
        static float SpeedUnits(float mps)=>mps*(Metric?3.6f:1.94384f);
        static int Compass(float angle)=>RoundToInt(Repeat(angle,360))%360;
        static float Azimuth(Vector3 v)=>Atan2(v.x,v.z)*Rad2Deg;
        string sensorMode;
        bool sensorOn;
        void LinkAvionics()
        {
            foreach(var p in pieces)
            {
                if(!p||p.Shape.group!="10")continue;
                string tag=p.name;
                if(tag.StartsWith("Cabin / Column.")||tag.EndsWith("Levers")||tag.EndsWith("handle"))
                    grips.Add((p.transform,p.transform.localPosition,tag));
            }
            LinkMotion();
            plane.onRadarWarning+=Illumination;
            LinkKeys();LinkHardware();
        }
        void Illumination(Aircraft.OnRadarWarning report)
        {
            SurfaceLock(report);
            scanBearing=report.emitter?Azimuth(report.emitter.transform.position-transform.position):float.NaN;
            if(report.isTarget){lockBearing=scanBearing;lockCaution=Time.time+3;}
            radarCaution=Time.time+1.5f;
        }
        void Controls()
        {
            MoveSwitches();
            if(!internalView||!bound)return;
            var input=plane.GetInputs();
            foreach(var p in grips)
            {
                if(!p.joint)continue;
                if(p.name.EndsWith("Levers"))p.joint.localRotation=Quaternion.Euler(-33+62*input.throttle,0,0);
                else if(p.name.EndsWith("handle"))
                {
                    float f=p.name.Contains("Gear")?gear:gear*InverseLerp(155,76,plane.speed);
                    p.joint.localPosition=p.position+new Vector3(0,-.116f*f,-.018f*f);
                }
                else p.joint.localRotation=Quaternion.Euler(input.pitch*14,0,-input.roll*14);
            }
        }
        void Project(Renderer r,int index,Texture tex,float intensity=1.5f)
        {
            var b=instrumentBinding;b.Clear();
            b.SetTexture("_BaseMap",tex);b.SetTexture("_EmissionMap",tex);
            b.SetColor("_BaseColor",new Color(.066f,.084f,.09f));
            b.SetColor("_EmissionColor",Color.white*(intensity*brightness*(goggles?.31f:1)));
            b.SetFloat("_Metallic",.08f);b.SetFloat("_Smoothness",.29f);
            r.SetPropertyBlock(b,index);
        }
        void Indicators(bool powered)
        {
            bool test=testUntil>Time.time;
            bool missile=plane.GetMissileWarningSystem()?.knownMissiles.Count>0;
            bool noseFault=Min(Health("GEAR.P.NOSE"),Health("GEAR.S.NOSE"))<.45f;
            bool portFault=Min(Health("GEAR.P.MAIN"),Health("GEAR.P.BODY"))<.45f;
            bool stbdFault=Min(Health("GEAR.S.MAIN"),Health("GEAR.S.BODY"))<.45f;
            bool fault=isolated!=0||Health("KEEL")<.85f||Health("BOW")<.85f||BayOut(0)||BayOut(1)||
                noseFault||portFault||stbdFault||bus<.30f||plane.GetFuelLevel()<.1f;
            foreach(var g in gauges)if(g.Failed||g.Damaged||plane.Ignition&&!g.Online)fault=true;
            var warning=plane.cockpitWarningLights;
            bool terrain=warning&&Native.Get<bool>(warning,"terrainWarningActive");
            for(int index=0;index<lamps.Count;index++)
            {
                var p=lamps[index];
                if(!p.renderer)continue;
                bool lit=false;Color color=new Color(.14f,1,.18f);
                switch(p.tag)
                {
                    case "missile":lit=missile&&Time.time%1<.62f;color=Color.red;break;
                    case "terrain":lit=terrain;color=Color.red;break;
                    case "scan":lit=Max(radarCaution,lockCaution)>Time.time;color=lockCaution>Time.time?Color.red:Color.yellow;break;
                    case "fault":lit=EngineeringLamp(fault);color=new Color(1,.48f,.03f);break;
                    case "PORT":case "STBD":
                        int side=p.tag=="PORT"?0:1;
                        bool busy=bays[side]?.Busy==true;
                        lit=Stock(side)>0||busy;
                        if(BayOut(side)){lit=true;color=Color.red;}
                        else if(busy||travel[side]>.005f)color=new Color(1,.6f,.03f);
                        break;
                    case "nose":case "port":case "stbd":
                        bool broken=p.tag=="nose"?noseFault:p.tag=="port"?portFault:stbdFault;
                        lit=plane.gearState==LandingGear.GearState.LockedExtended;
                        if(broken){lit=true;color=Color.red;}
                        else if(!lit&&plane.gearState!=LandingGear.GearState.LockedRetracted){lit=true;color=Color.yellow;}
                        break;
                    default:
                        if(p.tag.StartsWith("gen"))
                        {
                            int i=p.tag[3]-'1';
                            bool a=gauges[i].Online,b=gauges[i+4].Online;
                            lit=Connected(i)&&(a||b);
                            if(a!=b&&!test)color=new Color(1,.6f,.03f);
                        }
                        break;
                }
                bool on=powered&&(lit||test);
                var state=on?color:Color.black;
                if(lampColors[index]==state)continue;
                lampColors[index]=state;
                instrumentBinding.Clear();
                string legend=p.tag=="missile"?"MSL":p.tag=="terrain"?"TERR":p.tag=="fault"?"CAUT":p.tag=="scan"?"RWR":null;
                if(legend!=null)
                {
                    if(!legends.TryGetValue(legend,out var t))legends.Add(legend,t=Display.Legend(legend));
                    instrumentBinding.SetTexture("_BaseMap",t);
                    instrumentBinding.SetTexture("_EmissionMap",t);
                    instrumentBinding.SetColor("_EmissionColor",on?color*(goggles?.31f:1.35f):Color.black);
                    instrumentBinding.SetColor("_BaseColor",on?color*(goggles?.31f:.60f):new Color(.125f,.126f,.112f));
                }
                else
                {
                    instrumentBinding.SetColor("_EmissionColor",on?color*(goggles?.153f:1.55f):Color.black);
                    instrumentBinding.SetColor("_BaseColor",on?color*(goggles?.19f:.46f):new Color(.035f,.04f,.039f));
                }
                p.renderer.SetPropertyBlock(instrumentBinding,p.index);
            }
        }

        bool OpticalActive=>optical&&optical.activated&&optical.IsOperational()&&optical.GetScanPoint();
        void SensorStatus()
        {
            var radar=plane.radar as global::Radar;
            if(radarSource!=radar)
            {
                radarSource=radar;
                halfCone=radarSource?Native.Get<float>(radarSource,"radarCone"):0;
            }
            sensorMode=!radarSource?(OpticalActive?"OPT":"NO RDR"):
                !radarSource.IsOperational()||!radarSource.GetScanPoint()?"FAIL":!radarSource.activated?"STBY":radarSource.IsJammed()?"JAMMED":"SEARCH";
            sensorOn=sensorMode=="SEARCH";
        }
        void Situational()
        {
            var d=scope;
            radarPicks.Clear();
            if(page==1){RoutePage(d);return;}
            if(page==2){AirframePage(d);return;}
            if(page==3){LiftOffline(d);return;}
            d.Clear();d.Frame(1,1,510,358,line);
            if(LevelInfo.i&&UnitConverter.TimeOfDay(LevelInfo.i.timeOfDay,true,ref lastHours,out string tod))timeLabel=tod;
            d.Text(66,14,timeLabel??"--:--:--",green);
            d.Fill(130,20,1,314,line);
            var targets=plane.weaponManager?plane.weaponManager.GetTargetList():null;
            for(int i=0;i<5;i++)
            {
                int y=46+i*42;
                d.Frame(17,y,98,29,i==0?green:paper);
                if(i==1)d.Number(66,y+8,scopeRange,amber,suffix:" km");
                else if(i==4)d.Number(66,y+8,targets?.Count??0,amber,prefix:"TGT ");
                else d.Text(66,y+8,i==0?"PPI":i==2?(northUp?"N-UP":"H-UP"):ident?"IFF":"RAW",i==0?green:amber);
            }
            float heading=Heading,up=northUp?0:heading;
            d.Number(66,259,Compass(heading),paper,3,suffix:"°",digits:3);
            d.Text(66,297,sensorMode,sensorOn?green:sensorMode=="JAMMED"?red:amber);
            float nominal=sensorOn?radarSource.GetRadarRange():OpticalActive?optical.GetVisualRange():0;
            if(nominal>0)d.Number(66,326,nominal*.001f,cyan,prefix:sensorOn?"R ":"V ",suffix:" km");
            // Compensate for the non-square pixels on the tactical glass.
            const int x0=320,y0=178,rx=156,ry=164;
            float radius=1000f*scopeRange;
            int X(float a,float r=1)=>x0+RoundToInt(rx*r*Sin(a*Deg2Rad));
            int Y(float a,float r=1)=>y0-RoundToInt(ry*r*Cos(a*Deg2Rad));
            for(int k=0;k<8;k++)d.Stroke(x0,y0,X(45*k),Y(45*k),line,1);
            for(int i=1;i<=4;i++)
            {
                d.Circle(x0,y0,rx*i/4,ry*i/4,line);
                float r=scopeRange*i*.25f;
                int x=x0-28*i,y=y0-29*i;
                int width=r!=Floor(r)?36:r>=10?24:12;
                d.Fill(x-width/2,y-8,width,16,ink);
                d.Number(x,y-7,r,paper,decimals:r==Floor(r)?0:1);
            }
            // Show the actual scanner's azimuth limits and nominal range.
            // A set with unrestricted coverage has no moving sector to draw.
            if(sensorOn&&nominal>0)
            {
                float reach=Min(1,nominal/radius);
                float bearing=Azimuth(radarSource.GetScanPoint().forward)-up;
                bool sector=halfCone>0&&halfCone<180;
                if(sector)
                {
                    d.Stroke(x0,y0,X(bearing-halfCone,reach),Y(bearing-halfCone,reach),cyan,1);
                    d.Stroke(x0,y0,X(bearing+halfCone,reach),Y(bearing+halfCone,reach),cyan,1);
                }
                if(sector||reach<1)
                {
                    int center=RoundToInt(bearing)-90,half=sector?RoundToInt(halfCone):180;
                    d.Circle(x0,y0,RoundToInt(rx*reach),RoundToInt(ry*reach),cyan,2,center-half,center+half);
                }
            }
            int northX=X(-up,.93f),northY=Y(-up,.93f);
            d.Fill(northX-6,northY-8,13,17,ink);d.Text(northX,northY-7,"N",paper);
            float nose=heading-up;
            d.Stroke(X(nose,.055f),Y(nose,.055f),X(nose-132,.05f),Y(nose-132,.05f),green,3);
            d.Stroke(X(nose,.055f),Y(nose,.055f),X(nose+132,.05f),Y(nose+132,.05f),green,3);
            if(Max(lockCaution,radarCaution)>Time.time)
            {
                bool locked=lockCaution>Time.time;
                float a=(locked?lockBearing:scanBearing)-up;
                var tint=locked?red:amber;
                if(!float.IsNaN(a))
                {
                    d.Stroke(X(a-3),Y(a-3),X(a,.89f),Y(a,.89f),tint,3);
                    d.Stroke(X(a+3),Y(a+3),X(a,.89f),Y(a,.89f),tint,3);
                }
                d.Text(177,14,locked?"LOCK":"RWR",tint);
            }
            // Plot flat ground range in a single reference frame. Idle radar
            // scans retain their last contacts in the game and must be gated.
            var rotation=Quaternion.Euler(0,-up,0);
            var origin=transform.position;
            // A fix belongs to navigation. Draw it beneath radar contacts,
            // leave the central ownship symbol and threat indications clear.
            if(hasFix)
            {
                var mark=Leg;
                float bearing=Azimuth(mark)-up;
                float range=mark.magnitude/radius;
                float span=Min(1,range);
                if(OnLeg)
                    for(float k=.09f;k<span-.04f;k+=.074f)
                        d.Stroke(X(bearing,k),Y(bearing,k),X(bearing,k+.038f),Y(bearing,k+.038f),cyan,2);
                if(range>1)
                {
                    d.Stroke(X(bearing-2,.94f),Y(bearing-2,.94f),X(bearing),Y(bearing),paper,2);
                    d.Stroke(X(bearing+2,.94f),Y(bearing+2,.94f),X(bearing),Y(bearing),paper,2);
                }
                else if(range>.092f)
                {
                    int x=X(bearing,range),y=Y(bearing,range);
                    d.Stroke(x-7,y,x,y-7,paper);d.Stroke(x,y-7,x+7,y,paper);
                    d.Stroke(x+7,y,x,y+7,paper);d.Stroke(x,y+7,x-7,y,paper);
                }
            }
            void Blip(Vector3 point,Color32 color,bool priority=false,bool friendly=false,bool missile=false,Unit contact=null)
            {
                Vector3 v=rotation*(point-origin);
                if(v.x*v.x+v.z*v.z>radius*radius)
                {
                    if(missile)
                    {
                        float a=Azimuth(v);
                        d.Stroke(X(a-3,.93f),Y(a-3,.93f),X(a),Y(a),red,3);
                        d.Stroke(X(a+3,.93f),Y(a+3,.93f),X(a),Y(a),red,3);
                    }
                    return;
                }
                int x=x0+RoundToInt(v.x*rx/radius),y=y0-RoundToInt(v.z*ry/radius);
                if(contact&&!(contact is Missile)&&contact.NetworkHQ&&contact.NetworkHQ!=plane.NetworkHQ)
                    radarPicks.Add((contact,x,y));
                if(friendly)d.Circle(x,y,5,5,color,2);
                else d.Frame(x-4,y-4,9,9,color);
                if(priority)d.Circle(x,y,10,10,color,2);
            }
            void Contacts(TargetDetector sensor)
            {
                if(!sensor||!sensor.IsOperational()||!sensor.activated)return;
                foreach(var u in sensor.detectedTargets)
                    if(u&&u!=plane&&!u.disabled)Blip(u.transform.position,paper,contact:u);
            }
            if(sensorOn)Contacts(radarSource);
            if(OpticalActive)Contacts(optical);
            var team=plane.NetworkHQ;
            if(ident&&team)
            {
                // Use the friendly roster only. Raw search results deliberately
                // omit own-team aircraft, so IFF is a separate, optional layer.
                if(transponders==null||team!=friendlies||Time.time>=nextIdRefresh)
                {
                    friendlies=team;nextIdRefresh=Time.time+1;
                    if(transponders==null)transponders=new List<Aircraft>(16);
                    transponders.Clear();
                    foreach(var unit in team.GetActiveAircraft(false))if(unit&&unit!=plane)transponders.Add(unit);
                }
                foreach(var unit in transponders)
                {
                    if(!unit||unit.disabled||unit.NetworkHQ!=team)continue;
                    if((unit.transform.position-origin).sqrMagnitude<100*100)continue;
                    Blip(unit.transform.position,green,friendly:true);
                }
            }
            if(targets!=null&&team)foreach(var u in targets)
            {
                if(!u||u.disabled)continue;
                var known=team.GetKnownPosition(u);
                if(known.HasValue)Blip(known.Value.ToLocalPosition(),amber,true,contact:u);
            }
            var maws=plane.GetMissileWarningSystem();
            if(maws!=null)foreach(var m in maws.knownMissiles)if(m)Blip(m.transform.position,red,true,missile:true);
            d.Number(452,337,scopeRange,green,suffix:" km");
        }
        static int SettingX(int index)=>index==0?89:index==1?256:415;
        void RoutePage(Display d)
        {
            d.Banner("FLT  /  DIRECTOR",guided?(turning?"ORBIT":"HOLD"):"MANUAL");
            var velocity=plane.rb.linearVelocity;
            float track=velocity.x*velocity.x+velocity.z*velocity.z<1?Heading:Azimuth(velocity);
            float air=(velocity-plane.GetWindVelocity()).magnitude;
            d.Text(92,56,"TRACK",cyan);d.Text(256,56,Metric?"ALT m":"ALT ft",cyan);d.Text(415,56,Metric?"TAS km/h":"TAS kt",cyan);
            d.Number(92,88,Compass(track),paper,4,digits:3);
            d.Number(256,88,Height(Altitude),paper,4);
            d.Number(415,88,SpeedUnits(air),paper,4);
            d.Fill(10,138,492,2,line);
            if(guided)
            {
                d.Text(89,159,turning?"RADIUS km":"SET TRK",cyan);
                d.Text(256,159,Metric?"SET m":"SET ft",cyan);d.Text(415,159,Metric?"SET km/h":"SET kt",cyan);
                if(turning)d.Number(89,191,OrbitRadius*.001f,green,4,decimals:1);
                else d.Number(89,191,Compass(course),green,4,digits:3);
                d.Number(256,191,Height(targetAltitude),green,4);
                d.Number(415,191,SpeedUnits(ManagedSpeed),green,4);
                for(int i=0;i<3;i++)
                {
                    if(!SettingVisible(i))continue;
                    for(int delta=-1;delta<=1;delta+=2)
                    {
                        int x=SettingX(i)+delta*35;
                        d.Frame(x-27,229,54,34,cyan,2);
                        d.Text(x,236,delta<0?"-":"+",paper,3);
                    }
                }
            }
            else d.Text(256,180,"MANUAL CONTROL",green,3);
            d.Number(256,279,Height(plane.radarAlt),amber,3,"RAD ALT   ",Metric?" m":" ft");
            d.Text(256,330,directorHint,cyan);
        }
        void AirframePage(Display d)
        {
            d.Banner("SYS  /  STRUCTURE");
            d.Number(442,12,Assets.Sections.Count,cyan,suffix:" ZONES");
            int j=0,worst=100;string fault=null;
            foreach(var section in Assets.Sections)
            {
                int v=RoundToInt(100*Health(section.key));
                d.Section(j++,slate);
                if(v<worst){worst=v;fault=section.key;}
            }
            d.Section(-1,green);
            if(worst<90)
            {
                j=0;
                foreach(var section in Assets.Sections)
                {
                    int v=RoundToInt(100*Health(section.key));
                    if(v<90)d.Section(j,v<35?red:amber);
                    j++;
                }
            }
            d.Text(57,57,"PORT",cyan);d.Text(455,57,"STBD",cyan);
            if(worst<90)
            {
                var tint=worst<35?red:amber;
                int width=(fault.Length+6)*18;
                d.Text(256-width/2,279,fault,tint,3,false);
                d.Number(256+width/2-36,279,worst,tint,3,suffix:"%");
            }
            else
            {
                int motor=-1;
                for(int i=0;i<gauges.Length;i++)
                {
                    if(gauges[i].Failed){motor=i;break;}
                    if(gauges[i].Damaged)motor=i;
                }
                if(motor>=0)
                {
                    bool outOfService=gauges[motor].Failed;
                    d.Number(256,279,motor+1,outOfService?red:amber,3,"ENGINE ",outOfService?"  FAIL":"  DAMAGE");
                }
                else d.Text(256,279,"ALL SYSTEMS NOMINAL",green,3);
            }
            for(int i=0;i<gauges.Length;i++)
            {
                int x=i<4?25:487,y=108+37*(i%4);
                var g=gauges[i];var color=g.Failed?red:g.Damaged?amber:green;
                d.Frame(x-16,y-14,32,28,color);d.Number(x,y-7,i+1,color);
            }
            // Native acceleration is expressed in g and excludes gravity.
            float load=Vector3.Dot(plane.accel+Vector3.up,transform.up);
            d.Number(179,330,bus*100,cyan,prefix:"BUS   ",suffix:"%");
            d.Number(345,330,load,cyan,prefix:"G   ",decimals:1);
        }
        void Stores()
        {
            var d=defence;d.Clear();d.Frame(1,1,510,358,line,3);
            var station=plane.weaponManager?plane.weaponManager.currentWeaponStation:null;
            var info=station?.WeaponInfo;
            bool electric=info&&info.energy;
            int ammo=electric?RoundToInt(bus*100):station?.Ammo??0;
            bool empty=!info||ammo<=0;
            string state=empty?"EMPTY":station.SafetyIsOn(plane)?"SAFE":station.Reloading?"LOAD":
                station.SalvoInProgress?"SALVO":electric||station.Ready()?"READY":"WAIT";
            var tint=empty?red:state=="READY"?green:amber;
            string name=info?info.shortName:"NO STORES";
            d.Text(256,18,name,empty?red:green,name!=null&&name.Length>16?3:4);
            d.Number(143,66,ammo,empty?red:paper,ammo>=1000?6:7,suffix:electric?"%":"");
            d.Text(365,76,state,tint,4);
            // The game groups matching weapons into stations. Keep all
            // types in view and never hide the selected one on a mixed kit.
            int count=plane.weaponStations.Count;
            int first=Max(0,plane.weaponStations.IndexOf(station)/8*8);
            int n=Min(8,count-first);
            for(int i=0;i<n;i++)
            {
                var w=plane.weaponStations[first+i];
                if(w==null||!w.WeaponInfo)continue;
                int columns=Min(4,n),width=484/columns,x=15+width*(i%columns);
                bool chosen=w==station,ew=w.WeaponInfo.energy;
                int y=n>4?117+44*(i/4):134;
                int size=n>4?40:58;
                d.Frame(x,y,width-5,size,chosen?green:line,2);
                bool wide=columns<=2&&w.WeaponInfo.shortName?.Length<=7;
                if(wide)d.Text(x+width/2-35,y+size/2-10,w.WeaponInfo.shortName,chosen?green:cyan,3);
                else d.Number(x+27,y+size/2-7,first+i+1,chosen?green:cyan,2,prefix:"S");
                int scale=ew||w.Ammo>=100?2:3;
                d.Number(x+width-39,y+size/2-3*scale,ew?bus*100:w.Ammo,chosen?paper:cyan,
                    scale,suffix:ew?"%":"");
            }
            if(n==0)d.Text(256,153,"NO STATIONS",cyan,3);
            d.Fill(18,208,476,2,line);
            var cm=plane.countermeasureManager;
            var active=cm?.GetActiveCountermeasure();
            bool ir=active is FlareEjector;
            int flares=cm!=null&&cm.TryGetFlareEjector(out var eject)?eject.GetAmmo():-1;
            bool jammer=cm!=null&&cm.TryGetRadarJammer(out var device)&&device;
            void Select(int x,string code,bool selected)
            {
                if(selected)d.Fill(x,230,78,43,green);
                else d.Frame(x,230,78,43,line,3);
                d.Text(x+39,238,code,selected?ink:green,4);
            }
            Select(23,"IR",ir);
            Select(268,"EW",active is RadarJammer);
            if(flares<0)d.Text(177,239,"--",cyan,4);
            else d.Number(177,239,flares,flares==0?red:flares<=12?amber:green,4);
            if(jammer)d.Number(420,239,bus*100,bus<.35f?amber:green,4,suffix:"%");
            else d.Text(420,239,"--",cyan,4);
            d.Text(134,282,sensorMode,sensorOn?green:sensorMode=="JAMMED"?red:amber,3);
            d.Text(375,282,lockCaution>Time.time?"RWR LOCK":radarCaution>Time.time?"RWR SCAN":"RWR CLEAR",
                lockCaution>Time.time?red:radarCaution>Time.time?amber:cyan,3);
            int belt=CramBattery.Rounds(this);
            string laser=LaserBattery.Status(this);
            d.Fill(18,311,476,2,line);
            d.Text(129,322,"LAS "+laser,laser=="OFF"?red:laser=="FIRE"||laser=="AUTO"?green:amber,3);
            d.Number(373,322,belt,belt==0?red:belt<CramBattery.Capacity/5?amber:green,3,"RAM ");
        }
        void Energy(float fuel,float thrust)
        {
            var d=energy;d.Clear();d.Frame(1,1,510,358,line,3);
            for(int i=0;i<2;i++)
            {
                int x=i==0?123:383;
                float value=Clamp01(i==0?plane.GetFuelLevel():plane.GetInputs().throttle);
                int f=RoundToInt(139*value);
                d.Frame(x-51,34,102,147,cyan,4);
                d.Fill(x-41,177-f,82,f,i==0?(value<.1f?red:amber):green);
                d.Text(x,9,i==0?"FUEL":"THR",green);
                d.Number(x,189,value*100,green,suffix:"%");
                for(int k=1;k<5;k++)d.Fill(x+47,34+29*k,21,2,paper);
            }
            float mass=0;
            foreach(var part in plane.partLookup)if(part&&!part.IsDetached())mass+=part.GetMass();
            if(mass<=0)mass=Max(1,plane.rb.mass);
            d.Fill(20,215,470,2,line);
            d.Number(256,228,fuel,green,prefix:"F ",suffix:" t");
            d.Number(256,257,mass*.001f,green,prefix:"M ",suffix:" t");
            d.Number(256,286,thrust/(9.81f*mass),green,prefix:"T/W ",decimals:2);
            d.Fill(20,311,470,2,line);
            d.Number(256,326,bus*100,bus<.35f?amber:green,prefix:"BUS ",suffix:"%");
        }
        void Attitude(Vector3 velocity)
        {
            var d=flight;d.Clear();
            d.Number(256,6,Compass(Heading),green,4,suffix:"°",digits:3);
            d.Number(256,39,SpeedUnits(plane.speed),green,3,suffix:Metric?"km/h":"kt");
            d.Ball(Pitch,Bank);
            float vertical=velocity.y;
            d.Number(256,282,Metric?vertical:vertical*196.8504f,green,3,
                suffix:Metric?"m/s":"fpm",decimals:Metric&&Abs(vertical)<10?1:0,signed:vertical>.5f);
            d.Number(256,316,Height(plane.radarAlt),green,4,suffix:Metric?"m":"ft",decimals:Metric&&plane.radarAlt<10?1:0);
            Vector3 local=transform.InverseTransformDirection(velocity);
            float aoa=plane.speed>10?-Atan2(local.y,local.z)*Rad2Deg:0;
            for(int i=0;i<2;i++)
            {
                int x=i==0?54:455;d.Fill(x,95,3,155,cyan);
                d.Text(x,66,i==0?"AOA":"VSI",green,3);
                for(int k=0;k<=6;k++)d.Fill(x+(i==0?-17:0),95+25*k,k%3==0?17:10,2,cyan);
                int y=170-RoundToInt(Clamp(i==0?aoa/30:vertical/50,-1,1)*74);
                int tail=x+(i==0?-20:20);
                d.Stroke(tail,y-7,x,y,paper,3);d.Stroke(tail,y+7,x,y,paper,3);
                d.Fill(tail,y-7,3,16,paper);
            }
        }
    }
}
