using System;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal Display flight,propulsion,systems,pedestal;
        internal readonly float[] travel=new float[2];
        internal readonly string[] activity={"STOWED","STOWED"};
        float nextPage,nextAux;
        bool blank;
        internal bool goggles;
        UnityEngine.Rendering.Volume nightVolume;
        void AdaptLighting()
        {
            // Observe the active camera effect, including manual NVG changes.
            // Leave both the user's brightness detent and the scene volume alone.
            if(!nightVolume&&NightVision.i)
                nightVolume=Native.Get<UnityEngine.Rendering.Volume>(NightVision.i,"postProcessing");
            bool active=nightVolume&&nightVolume.isActiveAndEnabled;
            if(active==goggles)return;
            goggles=active;
            Repaint();
        }
        EngineGauge[] gauges;
        float bus;
        string directorHint,carrierHint,notice,noticeText;
        internal float Heading=>transform.eulerAngles.y;
        internal float Pitch=>-DeltaAngle(0,transform.eulerAngles.x);
        internal float Bank=>DeltaAngle(0,transform.eulerAngles.z);
        internal float Altitude=>transform.position.GlobalY();
        internal int Stock(int lane)=>bays[lane]?.stock??0;
        internal float Health(string key)
        {
            var part=parts[key];
            return part&&!part.IsDetached()?Clamp01(part.hitPoints*.01f):0;
        }
        void ConnectPanels()
        {
            // The texture is shared across crew stations. Compensate for the
            // different physical width/height of each instrument face.
            command=new Mfd(new Display("Command"));
            flight=new Display("Flight",1.44f);propulsion=new Display("Propulsion",.61f);
            systems=new Display("Deck",.69f);pedestal=new Display("Navigation",1.10f);
            scope=new Display("Scope");defence=new Display("Stores",1.19f);energy=new Display("Bus",4.45f);
            directorHint="HDG / ORB    MANUAL  "+Plugin.Assist.Value.ToString().ToUpperInvariant();
            carrierHint="CARRIER OPERATIONS     "+Plugin.Toggle.Value;
            gauges=new EngineGauge[8];
            for(int i=0;i<gauges.Length;i++)gauges[i]=new EngineGauge(i<engines.Count?engines[i]:null);
            foreach(var sensor in plane.GetComponentsInChildren<TargetDetector>())
                if(sensor.GetType()==typeof(TargetDetector)&&sensor.GetAttachedUnit()==plane&&sensor.GetVisualRange()>0){optical=sensor;break;}
            foreach(var p in pieces)
            {
                if(!p||p.Shape.group!="10"||!p.surface)continue;
                int index=0;
                foreach(var m in p.Shape.materials)
                {
                    string role=m.name.Substring(m.name.IndexOf('@')+1);
                    var screen=role=="Command"?command.d:role=="Primary display"?flight:role=="Engine display"?propulsion:
                        role=="Systems display"?systems:role=="Auxiliary"?pedestal:role=="Tactical"?scope:
                        role=="Weapons"?defence:role=="Power"?energy:null;
                    if(screen!=null)
                    {
                        Project(p.surface,index,screen.texture);
                        displays.Add((p.surface,index,screen));
                        if(screen==scope)feeds.Add((p.surface,index));
                    }
                    if(role.StartsWith("lamp "))lamps.Add((p.surface,index,role.Substring(5)));
                    index++;
                }
            }
            lampColors=new Color[lamps.Count];
        }
        void InstrumentUpdate()
        {
            if(liftCamera)liftCamera.enabled=false;
            if(!internalView||!bound||!plane.rb)
            {
                if(video||liftCamera)Video(false);
                nextPage=0;
                return;
            }
            if(Time.time<nextPage)return;
            if(flight==null)ConnectPanels();
            AdaptLighting();
            bool aux=nextPage==0||blank||Time.time>=nextAux;
            nextPage=Time.time+.098f;
            var power=plane.GetPowerSupply();
            bus=power?Clamp01(power.GetCharge()):0;
            bool lost=plane.disabled||Health("BOW")<=0||power&&power.GetPowerAvailable()<=.001f;
            Video(!lost);
            if(lost&&blank)return;
            blank=lost;
            Indicators(!lost);
            if(lost)
            {
                command.d.PowerOff();flight.PowerOff();propulsion.PowerOff();systems.PowerOff();pedestal.PowerOff();
                scope.PowerOff();defence.PowerOff();energy.PowerOff();
                return;
            }
            SensorStatus();
            var velocity=plane.CockpitRB().linearVelocity;
            Attitude(velocity);
            flight.Upload();
            if(startup!=null&&!startup.Complete)BootTerminal();else RenderTerminal();
            if(!video&&page!=4){Situational();scope.Upload();}
            // Engine, stores and deck data are slower than the attitude and PPI.
            // A key press invalidates the interval for immediate visual feedback.
            if(!aux)return;
            nextAux=Time.time+.19f;
            Stores();
            EnginePage();
            DeckPage();
            Navigation(velocity.y);
            propulsion.Upload();systems.Upload();pedestal.Upload();defence.Upload();energy.Upload();
        }

        // A stopped engine, an engine failure and a separated nacelle are
        // different events. Keep the native engine damage state across views.
        sealed class EngineGauge
        {
            internal readonly Turbofan fan;
            readonly AeroPart mount;
            bool failed,damaged;
            internal bool Failed=>failed||!fan||!mount||mount.hitPoints<=0||mount.IsDetached();
            internal bool Damaged=>damaged||mount&&mount.hitPoints<65;
            internal bool Online=>!Failed&&fan.GetRPM()>=Max(1,fan.GetMinRPM()*.9f);
            internal EngineGauge(Turbofan engine)
            {
                fan=engine;
                if(!fan)return;
                mount=fan.GetComponentInParent<AeroPart>();
                failed=!Native.Get<bool>(fan,"operable");
                damaged=Native.Get<float>(fan,"condition")<.999f;
                fan.OnEngineDisable+=Fail;fan.OnEngineDamage+=Damage;
            }
            void Fail()=>failed=true;
            void Damage()=>damaged=true;
            internal void Release()
            {
                if(!fan)return;
                fan.OnEngineDisable-=Fail;fan.OnEngineDamage-=Damage;
            }
        }
        void EnginePage()
        {
            var d=propulsion;d.Clear();
            float thrust=0;
            for(int i=0;i<gauges.Length;i++)
            {
                int x=65+i%4*127,y=89+i/4*178;
                var g=gauges[i];var e=g.fan;
                bool failed=g.Failed;
                string status=failed?"FAIL":g.Damaged?"DMG":Cut(i)?"CUT":!plane.Ignition?"OFF":!g.Online?"LOW":"NOM";
                var tint=failed?red:status=="NOM"?green:amber;
                float spin=e?Clamp01(e.GetRPMRatio()):0;
                float force=failed?0:Max(0,e.GetThrust());
                thrust+=force;
                d.Frame(x-63,y-84,125,171,line);
                d.Number(x-25,y-74,i+1,tint,3,"ENG ");
                d.Text(x+31,y-74,status,tint,3);
                for(int j=0;j<2;j++)
                {
                    int u=x+(j==0?-30:30),v=y+15;
                    float value=j==0?spin:failed?0:Clamp01(force/Max(1,e.GetMaxThrust()));
                    if(j==0)d.Number(u,y-47,spin*100,tint,3,suffix:"%");
                    else d.Number(u,y-47,force*.001f,tint,3);
                    d.Circle(u,v,23,37,line,2,-225,45);
                    d.Circle(u,v,23,37,tint,2,-225,-225+RoundToInt(value*270));
                    float theta=(-225+value*270)*Deg2Rad;
                    d.Stroke(u,v,u+RoundToInt(21*Cos(theta)),v+RoundToInt(34*Sin(theta)),paper,2);
                    d.Fill(u-1,v-2,4,6,paper);
                    d.Text(u,y+56,j==0?"RPM":"kN",tint,3);
                }
            }
            Energy(plane.GetFuelQuantity()*.001f,thrust);
        }

        bool BayOut(int side)=>bays[side]?.Damaged??(Health(side==0?"BAY.P":"BAY.S")<.35f);
        void DeckPage()
        {
            var d=systems;
            d.Banner("DECK",scale:3);
            int load=Stock(0)+Stock(1);
            foreach(var bay in bays)
                if(bay!=null&&bay.stage>=Stage.Capture&&bay.slot>=0&&!bay.Loaded(bay.slot))load++;
            d.Number(192,9,magazine*.001f,magazine>0?cyan:amber,3,"MAG "," t",1);
            d.Number(363,9,load,green,3,"LOAD ");
            d.Number(445,9,Capacity,green,3,"/ ");
            bool live=page==3&&liftCamera&&feedMode<=1;
            for(int i=0;i<2;i++)
            {
                int x=i==0?128:384;
                var b=bays[i];
                float hull=Health(i==0?"BAY.P":"BAY.S");
                float h=b==null?hull:Min(hull,Min(Health(b.hinges[0]),Health(b.hinges[1])));
                bool offline=BayOut(i);
                bool waiting=b!=null&&(b.stage==Stage.Hold||b.stage==Stage.Approach&&!string.IsNullOrEmpty(b.message));
                bool inbound=b!=null&&b.stage>=Stage.Approach;
                var tint=offline?red:h<.7f?amber:green;
                if(lane==i)d.Text(x-101,53,">",green,3);
                d.Text(x-53,53,i==0?"PORT":"STBD",lane==i?green:paper,3);
                int pick=b==null?-1:Operations.DispatchSlot(b);
                string code=pick>=0&&b.Usable(pick)?Wing.Type(b.manifest[pick].kind).code:b?.Label??"---";
                d.Text(x+41,53,code,cyan,3);
                if(live&&lane==i)d.Fill(x-84,80,169,2,green);
                d.Text(x,95,offline?"OFFLINE":waiting?"HOLD":activity[i],offline?red:waiting?amber:tint,3);
                if(b!=null)for(int j=0;j<b.capacity;j++)
                {
                    var p=b.berths[j];
                    // Top of the plan is inboard. The long axis is fore to aft.
                    int u=x+RoundToInt((-p.z-.5f*p.longitudinal)*3.58f)+1;
                    int y=133+RoundToInt((.5f+(i==0?-p.x:p.x)/Berths.Width-.5f*p.wide/Berths.Width)*60);
                    int w=RoundToInt(p.longitudinal*3.58f)-2;
                    int height=RoundToInt(p.wide/Berths.Width*60)-2;
                    bool here=pick==j;
                    d.Frame(u,y,w,height,offline?red:here?amber:line,here?2:1);
                    bool hooked=here&&inbound&&b.stage!=Stage.Approach;
                    if(!b.Loaded(j)&&!hooked)continue;
                    var icon=offline?line:here?b.Busy?amber:cyan:green;
                    int mid=u+w/2;
                    d.Fill(u+2,y+2,w-4,height-4,slate);
                    int scale=height>=25?2:1;
                    d.Fill(mid-scale,y+3,scale*2,height-6,icon);
                    d.Stroke(u+5,y+height*2/3,mid,y+height/3,icon,scale);
                    d.Stroke(mid,y+height/3,u+w-5,y+height*2/3,icon,scale);
                    d.Fill(mid-5,y+height-5,10,scale,icon);
                }
                d.Number(x,204,travel[i]*100,travel[i]>.01f?amber:paper,3,"DOOR ","%");
                if(offline)
                {
                    d.Text(x,256,hull<.35f?"BAY DAMAGE":"DOOR DAMAGE",red,3);
                }
                else if(inbound&&b.guest&&!b.guest.disabled&&b.guest.rb)
                {
                    if(b.stage==Stage.Approach||b.stage==Stage.Capture)
                    {
                        Vector3 error=b.Error;
                        float range=error.magnitude,closing=-Vector3.Dot(error.normalized,b.Closing);
                        if(range>=1000)d.Number(x,241,range*.001f,paper,3,"RNG "," km",1);
                        else d.Number(x,241,range,paper,3,"RNG "," m");
                        d.Number(x,276,closing,closing< -1?amber:green,3,"CLS "," m/s",1,signed:true);
                    }
                    else
                    {
                        d.Number(x,241,100*Clamp01(b.guest.GetFuelLevel()),paper,3,"FUEL ","%");
                        if(b.stage==Stage.Hoist||b.stage==Stage.Depart)
                            d.Number(x,276,Bay.Length*SmoothStep(0,1,b.depth),amber,3,"LIFT "," m",1);
                        else d.Number(x,276,b.duration,green,3,"TIME "," s");
                    }
                }
                else
                {
                    d.Number(x,240,h*100,tint,3,"HEALTH ","%");
                    d.Frame(x-103,275,206,16,line);
                    d.Fill(x-99,279,RoundToInt(198*h),8,tint);
                }
            }
            d.Fill(255,52,2,248,line);
            int damaged=0;foreach(var p in parts.Values)if(!p||p.hitPoints<90||p.IsDetached())damaged++;
            var b0=bays[lane];
            string issue=null;
            if(b0!=null)
            {
                if(!b0.Busy)issue=b0.Ready(Operations.DispatchSlot(b0));
                else if(b0.stage==Stage.Approach||b0.stage==Stage.Hold||b0.state=="WAVE OFF")issue=b0.message;
            }
            if(notice!=issue){notice=issue;noticeText=issue?.ToUpperInvariant();}
            if(BayOut(0)||BayOut(1))d.Text(256,328,BayOut(0)?BayOut(1)?"BOTH BAYS OFFLINE":"PORT BAY OFFLINE":"STBD BAY OFFLINE",red,3);
            else if(armedUntil>Time.time)d.Number(256,328,CeilToInt(armedUntil-Time.time),amber,3,lane==0?"PORT LAUNCH ARMED   ":"STBD LAUNCH ARMED   "," s");
            else if(!string.IsNullOrEmpty(notice))d.Text(256,328,noticeText,amber,notice.Length>38?2:3);
            else if(b0!=null&&b0.Deploying)d.Number(256,328,b0.stock,cyan,3,"DEPLOY ALL   /   "," LEFT");
            else if(b0!=null&&b0.stage==Stage.Standby&&b0.duration>0)
                d.Number(256,328,CeilToInt(b0.duration),green,3,"DOOR CLOSES IN "," s");
            else if(page==3&&liftCamera)d.Text(256,328,(feedMode<=1?(lane==0?"PORT ":"STBD "):"")+views[feedMode]+"   /   VIDEO",green,3);
            else if(damaged>0)d.Number(256,328,damaged,amber,3,suffix:" SECTIONS DAMAGED");
            else if(b0!=null&&b0.Busy)d.Number(256,328,b0.slot+1,cyan,3,lane==0?"PORT   /   RAIL ":"STBD   /   RAIL ");
            else d.Text(256,328,"STRUCTURE NOMINAL",green,3);
        }
        void Navigation(float vertical)
        {
            var d=pedestal;
            d.Banner("AC-91     FLIGHT DATA","NAV");
            for(int i=0;i<3;i++)
            {
                int x=86+i*170;
                d.Text(x,73,i==0?"HDG":i==1?Metric?"VS m/s":"VS fpm":Metric?"ALT m":"ALT ft",cyan,3);
                d.Frame(x-78,118,156,76,line);
            }
            d.Number(86,136,Compass(Heading),paper,5,digits:3);
            d.Number(256,141,Metric?vertical:vertical*196.8504f,paper,Metric?4:3,signed:true);
            d.Number(426,141,Height(Altitude),paper,4);
            d.Number(256,238,bus*100,bus<.35f?amber:green,3,"BATT ","%");
            d.Text(256,330,carrierHint,cyan);
        }
        void DropPanels()
        {
            if(flight==null)return;
            Video(false);
            foreach(var gauge in gauges)gauge.Release();
            foreach(var legend in legends.Values)if(legend)Destroy(legend);
            legends.Clear();
            Destroy(command.d.texture);command=null;
            Destroy(flight.texture);Destroy(propulsion.texture);Destroy(systems.texture);Destroy(pedestal.texture);Destroy(scope.texture);Destroy(defence.texture);Destroy(energy.texture);
            displays.Clear();feeds.Clear();lamps.Clear();grips.Clear();instrumentBinding.Clear();
            gauges=null;lampColors=null;transponders=null;
            flight=propulsion=systems=pedestal=scope=defence=energy=null;
        }
    }
}
