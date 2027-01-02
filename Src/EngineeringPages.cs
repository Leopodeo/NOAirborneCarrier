using System;
using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        static readonly string[] plantTabs={"ENG","ELEC","FUEL","DMG","LOG","CAUT"};
        int plantTab,enginePick,damageOffset,warningOffset;
        bool faultsOnly;
        string inspected;
        readonly List<string> damageRows=new List<string>();
        static string TrimPlant(string text,int limit)=>text.Length<=limit?text:text.Substring(0,limit-1)+">";
        static Color32 SectionTint(float fraction)=>fraction<.35f?red:fraction<.85f?amber:green;
        static void PlantBar(Display d,int x,int y,int width,float ratio,Color32 tone)
        {
            d.Fill(x,y,width,5,line);
            d.Fill(x,y,RoundToInt(Clamp01(ratio)*width),5,tone);
        }
        string SelectPlant(int tab)
        {
            confirmCut=-1;
            plantTab=tab;
            if(tab==3)inspected=null;
            return plantTabs[tab];
        }
        internal void EngineeringPage(Mfd m)
        {
            CacheStructure();
            for(int i=0;i<plantTabs.Length;i++)
            {
                int tab=i;
                int x=5+84*i;
                var tone=i==5&&alerts.Count>0?NewWarnings>0?red:amber:i==plantTab?paper:cyan;
                m.Key(x,41,81,34,plantTabs[i],()=>SelectPlant(tab),tone);
                if(plantTab==tab)m.d.Fill(x,76,81,3,tone);
            }
            switch(plantTab)
            {
                case 0: EngineControls(m);break;
                case 1: ElectricalControls(m);break;
                case 2: FuelReadings(m);break;
                case 3: SectionReadings(m);break;
                case 4: LogisticsReadings(m);break;
                case 5: CautionReadings(m);break;
            }
        }
        void EngineControls(Mfd m)
        {
            for(int i=0;i<8;i++)
            {
                int n=i,x=6+(i/4)*253,y=85+(i%4)*40;
                bool lost=EngineLost(i);
                var e=lost?null:engines[i];
                int spin=e?RoundToInt(100*e.GetRPMRatio()):0;
                string state=lost?"FAIL":Cut(i)?"CUT":!plane.Ignition?"OFF":
                    gauges!=null&&gauges[i].Damaged?"DMG":e.GetRPM()<e.GetMinRPM()*.9f?"START":"RUN";
                var tone=lost?red:state=="RUN"?green:amber;
                m.Key(x,y,247,34,$"{(enginePick==i?">":" ")}{i+1} {spin,3}%  {state}",()=>{
                    enginePick=n;confirmCut=-1;return "TF-91  ENGINE "+(n+1);
                },tone);
                PlantBar(m.d,x+1,y+33,245,spin*.01f,tone);
            }
            var pick=enginePick;
            bool failed=EngineLost(pick);
            if(!failed)
            {
                var fan=engines[pick];
                m.Text(256,251,$"E{pick+1}    {fan.GetRPM():0} RPM    {Max(0,fan.GetThrust())*.001f:0} KN",paper);
            }
            else m.Text(256,251,"ENGINE "+(pick+1)+"   UNAVAILABLE",red);
            bool start=!plane.Ignition;
            m.Key(6,277,247,40,start?"START ENGINES":Confirmed(8)?"CONFIRM STOP ALL":"STOP ALL",
                MasterIgnition,start?green:Confirmed(8)?red:amber);
            string valve=Cut(pick)?"FUEL ON":Confirmed(pick)?"CONFIRM CUT":"FUEL CUT";
            m.Key(259,277,247,40,"ENG "+(pick+1)+" "+valve,failed?null:()=>EngineValve(pick),
                Cut(pick)?green:Confirmed(pick)?red:amber);
        }
        void ElectricalControls(Mfd m)
        {
            var p=plane.GetPowerSupply();
            if(!p){m.Text(256,163,"NO POWER SUPPLY",red);return;}
            float charge=Clamp01(p.GetCharge());
            var tone=charge<.3f?red:charge<.65f?amber:green;
            m.Text(9,88,$"CAP {p.GetChargeKJ():0} KJ  {charge*100:0}%",tone,2,false);
            m.Text(408,88,$"NET {netPower:+0;-0;0} KW",paper);
            PlantBar(m.d,8,111,496,charge,tone);
            for(int i=0;i<4;i++)
            {
                int n=i,x=6+253*(i%2),y=126+51*(i/2);
                bool On(int a)=>!EngineLost(a)&&engines[a].GetRPM()>=engines[a].GetMinRPM()*.9f;
                bool a=On(i),b=On(i+4),open=!Connected(i);
                string state=open?"ISO":a&&b?"ON":a||b?"ONE":"LOW";
                m.Key(x,y,247,44,$"GEN {i+1}   {i+1}/{i+5}  {state}",()=>ToggleGenerator(n),
                    state=="ON"?green:open||a||b?amber:red);
            }
            m.Text(256,236,$"BUS {100*p.GetPowerAvailable():0}%    DECK "+(Powered?"ON":"OFF"),Powered?paper:red);
            m.Key(6,272,247,44,"CONNECT ALL",()=>{
                if(!MayOperate)return "NO CONTROL";
                SetGenerators(0);return "GEN BUS CONNECTED";
            },green);
            m.Key(259,272,247,44,"LAMP TEST",()=>{testUntil=Time.time+3;return "LAMP TEST   3 S";},paper);
        }
        void FuelReadings(Mfd m)
        {
            float total=plane.GetFuelQuantity();
            string flow=fuelRate<0?"--":fuelRate.ToString("0.0",System.Globalization.CultureInfo.InvariantCulture);
            m.Text(256,88,$"{total:0} KG    FLOW {flow} KG/S",paper);
            for(int n=0;n<9;n++)
            {
                int x=n==8?132:7+253*(n/4),y=n==8?244:116+(n%4)*32;
                var cell=Cell(n);
                float left=cell?cell.GetLevel():0;
                string fault=FuelFault(cell);
                float frac=cell?left/Max(1,cell.GetCapacity()):0;
                var tone=fault=="LEAK"?amber:fault!=null?red:frac<.1f?amber:green;
                string status=fault??RoundToInt(100*frac)+"%";
                m.Text(x+2,y,cellIds[n],cyan,2,false);
                m.Text(x+139,y,RoundToInt(left).ToString(),paper);
                m.Text(x+211,y,status,tone);
                PlantBar(m.d,x,y+19,242,frac,tone);
            }
            int minutes=fuelRate>.05f?RoundToInt(total/(60*fuelRate)):0;
            m.Text(256,289,"EST ENDURANCE   "+(minutes>0?minutes/60+" H "+minutes%60+" MIN":"--"),paper,3);
        }
        readonly Push structuralTouch=new Push{id="adjustStructure"};
        string sectionTarget;
        Push StructureKey(float x,float y)
        {
            int side=Abs(x-25)<=17?0:Abs(x-487)<=17?1:-1;
            int row=RoundToInt((y-108)/37);
            if(side!=-1&&row>=0&&row<4&&Abs(y-108-row*37)<=15)
                sectionTarget="ENGINE."+(side==0?"P":"S")+".0"+(row+1);
            else
            {
                int zone=StructureAt((int)x,(int)y);
                if(zone<0||zone>=Assets.Sections.Count)return null;
                sectionTarget=Assets.Sections[zone].key;
            }
            structuralTouch.label="INSPECT "+sectionTarget;
            structuralTouch.action=InspectStructure;
            return structuralTouch;
        }
        string InspectStructure()
        {
            if(!Powered||!parts.ContainsKey(sectionTarget))return "NO DATA";
            SelectTab(4);SelectPlant(3);CacheStructure();
            faultsOnly=false;damageRows.Clear();damageRows.AddRange(inspectedSections);
            return inspected=sectionTarget;
        }
        void SectionReadings(Mfd m)
        {
            if(inspected!=null)
            {
                string id=inspected;
                float hp=Health(id);
                int zone=Assets.Sections.FindIndex(s=>s.key==id);
                for(int j=0;j<Assets.Sections.Count;j++)
                {
                    float other=Health(Assets.Sections[j].key);
                    m.d.CompactSection(j,other<.85f?SectionTint(other):slate);
                }
                m.d.CompactSection(-1,green);
                if(zone>=0)m.d.CompactSection(zone,hp>=.85f?paper:SectionTint(hp));
                // Components added after the original atlas have physical
                // positions but no raster tile. Mark those mounts directly.
                else if(parts[id]&&!parts[id].IsDetached())
                {
                    Vector3 pos=transform.InverseTransformPoint(parts[id].transform.position);
                    var target=CompactPoint(pos);
                    m.d.Frame(target.x-8,Clamp(target.y-8,111,240),16,16,hp<.35f?red:paper);
                }
                m.Text(256,83,id+"  "+RoundToInt(hp*100)+"%",SectionTint(hp),3);
                m.Text(58,146,"PORT",cyan);
                m.Text(454,146,"STBD",cyan);
                m.Text(256,263,!parts[id]||parts[id].IsDetached()?"SEPARATED":hp<=0?"DESTROYED":
                    zone>=0?TrimPlant(Assets.Sections[zone].role,38):"WEAPON MOUNT",paper);
                m.Key(6,284,119,33,"<",()=>StepInspection(-1));
                m.Key(131,284,250,33,"SECTIONS",()=>{inspected=null;return "STRUCTURE";});
                m.Key(387,284,119,33,">",()=>StepInspection(1));
                return;
            }
            damageRows.Clear();
            foreach(string k in inspectedSections)if(!faultsOnly||Health(k)<.999f)damageRows.Add(k);
            int count=damageRows.Count;
            damageOffset=Clamp(damageOffset,0,Max(0,(count-1)/8*8));
            for(int i=0;i<8&&damageOffset+i<count;i++)
            {
                string id=damageRows[damageOffset+i];
                float hp=Health(id);
                int x=6+253*(i%2),y=85+47*(i/2);
                m.Key(x,y,247,40,id+" "+RoundToInt(100*hp)+"%",()=>{inspected=id;return id;},SectionTint(hp));
                PlantBar(m.d,x,y+39,247,hp,SectionTint(hp));
            }
            if(count==0)m.Text(256,165,"NO DAMAGE",green,3);
            m.Key(6,279,90,38,"<",damageOffset>0?()=>{damageOffset-=8;return "PREVIOUS";}:null);
            m.Key(103,279,306,38,(faultsOnly?"DMG":"ALL")+" "+(count==0?0:damageOffset+1)+"-"+Min(count,damageOffset+8)+"/"+count,()=>{
                faultsOnly=!faultsOnly;damageOffset=0;return faultsOnly?"DAMAGED ONLY":"ALL SECTIONS";
            });
            m.Key(416,279,90,38,">",damageOffset+8<count?()=>{damageOffset+=8;return "NEXT";}:null);
        }
        string StepInspection(int delta)
        {
            if(damageRows.Count==0)return "NO SECTIONS";
            int i=(damageRows.IndexOf(inspected)+delta+damageRows.Count)%damageRows.Count;
            damageOffset=i/8*8;
            return inspected=damageRows[i];
        }
        void LogisticsReadings(Mfd m)
        {
            float available=Max(0,AvailableFuel-ServiceReserve);
            m.Text(256,88,$"MAGAZINE   {Max(0,magazine):0} / 24000 KG",magazine<2400?amber:green);
            PlantBar(m.d,9,110,494,magazine/24000,magazine<2400?amber:green);
            m.Text(256,126,$"ISSUABLE FUEL   {available:0} KG",available<1?amber:green);
            m.Text(256,149,"RESERVE 15000 KG",paper);
            for(int i=0;i<2;i++)
            {
                var b=bays[i];
                if(b==null)continue;
                int x=6+253*i;
                m.d.Frame(x,177,247,58,line);
                m.Text(x+124,184,(i==0?"PORT":"STBD")+"  "+b.stock+"/"+b.capacity,cyan);
                string state=b.Damaged?"OFFLINE":b.stage==Stage.Service?"SERVICE "+CeilToInt(Max(0,b.ServiceTime-b.duration))+" S":b.state;
                m.Text(x+124,208,TrimPlant(state??"--",19),b.Damaged?red:green);
            }
            string lift=supply?.Status??(supply?.Available==true?"STANDBY":"INHIBITED");
            m.Text(256,248,"TOP LIFT  "+TrimPlant(lift,30),paper);
            string action=supply?.ActionLabel;
            m.Key(6,277,500,40,action??"AUTOMATIC TRANSFER",
                 action==null?null:()=>supply.ActionLabel==action&&supply.Command()?action:"LIFT BUSY",green);
        }
        // Follow a caution directly to the affected component. Merely
        // inspecting a warning must not acknowledge any other failure.
        string InspectAlert(string message)
        {
            if(message.StartsWith("ENGINE ",StringComparison.Ordinal))
            {
                enginePick=Clamp(message[7]-'1',0,7);
                return SelectPlant(0);
            }
            if(message.StartsWith("GEN ",StringComparison.Ordinal)||message=="LOW CAPACITOR"||message=="BUS OFFLINE")
                return SelectPlant(1);
            if(message.Contains(" TANK ")||message=="SERVICE RESERVE"||message=="LOW FUEL")return SelectPlant(2);
            if(message=="MASTER IGNITION OFF")return SelectPlant(0);
            if(message=="MAGAZINE EMPTY"||message.EndsWith(" BAY OFFLINE",StringComparison.Ordinal))return SelectPlant(4);
            var id=message.Split(' ')[0];
            if(!parts.ContainsKey(id))return "NO SECTION";
            SelectPlant(3);faultsOnly=false;
            damageRows.Clear();damageRows.AddRange(inspectedSections);
            damageOffset=Max(0,damageRows.IndexOf(id))/8*8;
            return inspected=id;
        }
        void CautionReadings(Mfd m)
        {
            int count=alerts.Count;
            m.Text(256,85,$"ACTIVE {count}     NEW {NewWarnings}",NewWarnings>0?amber:green);
            const int perPage=5;
            warningOffset=Clamp(warningOffset,0,Max(0,(count-1)/perPage*perPage));
            if(count==0)m.Text(256,177,"NO ACTIVE CAUTIONS",green,3);
            for(int i=0;i<perPage&&warningOffset+i<count;i++)
            {
                string text=alerts[warningOffset+i];
                bool seen=acknowledged.Contains(text);
                int y=108+i*33;
                m.Key(6,y,432,31,TrimPlant(text,33)+" >",()=>InspectAlert(text),seen?paper:amber);
                m.Text(474,y+8,seen?"ACK":"NEW",seen?cyan:red);
            }
            m.Key(6,279,90,38,"<",warningOffset>0?()=>{warningOffset-=perPage;return "PREVIOUS";}:null);
            m.Key(103,279,306,38,"ACK CAUTIONS",Acknowledge,NewWarnings>0?amber:paper);
            m.Key(416,279,90,38,">",warningOffset+perPage<count?()=>{warningOffset+=perPage;return "NEXT";}:null);
        }
    }
}
