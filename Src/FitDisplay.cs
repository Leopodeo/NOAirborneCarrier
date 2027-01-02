using System;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Display;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal sealed partial class FlightFit
        {
            static string Short(string label,int length)
            {
                if(string.IsNullOrEmpty(label))return "---";
                return label.Length>length?label.Substring(0,length-1)+">":label;
            }
            internal void Draw(Mfd m)
            {
                switch(screen)
                {
                    case Screen.Edit: Edit(m);break;
                    case Screen.Roles:case Screen.Point: Options(m);break;
                    case Screen.Library: Library(m);break;
                    case Screen.Name:case Screen.Fuel: Keyboard(m);break;
                    default: Confirm(m);break;
                }
            }
            string Choose(int delta)
            {
                if(!Current)return "RECHECK BERTH";
                return seat==Operations.StepDispatch(bay,delta)?"NO OTHER CLEAR TRACK":"BERTH SELECTED";
            }
            string Shift(int side)
            {
                if(side!=ship.lane){ship.lane=side;ship.armedUntil=0;}
                return side==0?"PORT":"STARBOARD";
            }
            void Edit(Mfd m)
            {
                m.Key(6,42,90,32,"PORT",()=>Shift(0),bay.side==0?green:paper);
                m.Key(100,42,90,32,"STBD",()=>Shift(1),bay.side==1?green:paper);
                m.Key(198,42,48,32,"<",()=>Choose(-1));
                m.Text(350,51,Short(type.code,10)+" / "+(seat+1).ToString("00"),paper);
                m.Key(458,42,48,32,">",()=>Choose(1));
                m.Key(6,78,249,32,Wing.Name(type,profile),()=>Show(Screen.Roles));
                m.Key(259,78,52,32,"-5",Spec.fuel>Presets.MinFuel?()=>Fuel(Max(Presets.MinFuel,Spec.fuel-5)):null);
                m.Key(315,78,135,32,"FUEL "+Spec.fuel+"%",()=>Show(Screen.Fuel));
                m.Key(454,78,52,32,"+5",Spec.fuel<100?()=>Fuel(Min(100,Spec.fuel+5)):null);
                int start=4*row;
                Diagram(m,start);
                bool paired=false;
                for(int i=0;i<choices.Length;i++)if(Presets.Mate(type,i)>=0)paired=true;
                for(int i=start;i<Min(choices.Length,start+4);i++)
                {
                    int n=i;
                    var opts=choices[i];int ix=Array.FindIndex(opts,o=>o.key==Spec.mounts[n]);
                    string item=ix<0?"UNAVAILABLE":opts[ix].label;
                    string tag=Short(Presets.Station(type,i),8);
                    m.Key(170,114+35*(n-start),336,32,(i+1).ToString("00")+" "+tag+" / "+item,
                        ()=>{point=n;return Show(Screen.Point);},ix<0?amber:ix==0?paper:green);
                }
                if(choices.Length==0)m.Text(336,165,"NO STATIONS",paper);
                string stats=kit.error??("FUEL "+RoundToInt(kit.dispatchFuel)+"KG  LOAD "+RoundToInt(kit.mass)+"KG  COST "+
                    UnitConverter.ValueReading(kit.cost).Replace("$",""));
                m.Text(256,258,Short(stats,41),kit.error!=null||ship.AvailableFuel<15000+kit.dispatchFuel?amber:paper);
                m.Key(6,281,105,36,"SAVED",OpenLibrary);
                m.Key(115,281,94,36,"RESET",()=>{
                    if(!Authorized||!Operations.SelectDispatch(bay,seat,true))return "RECHECK BERTH";
                    Refresh();return "BERTH PLAN RESTORED";
                });
                m.Key(213,281,98,36,pair?"LINK ON":"LINK OFF",paired?()=>{pair=!pair;return pair?"MIRROR PYLONS":"SINGLE PYLON";}:null,pair?green:paper);
                m.Key(315,281,108,36,"ASSIGN",DeckLink.Client||kit.error!=null?null:()=>Show(Screen.Copy));
                int pages=(choices.Length+3)/4;
                m.Key(427,281,79,36,pages<2?"END":(row+1)+"/"+pages+" >",pages<2?null:()=>{
                    row=(row+1)%pages;return "STATIONS";
                });
            }

            // Nose up. Pins use the guest's own hardpoint transforms. Numbered
            // callouts stay separate even where two racks share one location.
            void Diagram(Mfd m,int start)
            {
                var d=m.d;
                d.Frame(6,114,160,137,line,1);
                int kind=bay.manifest[seat].kind;
                int sweep=kind==0?6:kind==1?35:kind==2?25:32;
                const int cx=86;
                for(int s=-1;s<=1;s+=2)
                {
                    void L(int a,int b,int c,int e)=>d.Stroke(cx+s*a,b,cx+s*c,e,cyan);
                    L(0,121,7,143);L(7,143,9,161);L(9,161,49,161+sweep);
                    L(49,161+sweep,49,174+sweep);L(49,174+sweep,9,kind==1?201:188);
                    L(9,kind==1?201:188,6,213);L(6,213,24,226);L(24,226,24,233);
                    L(24,233,6,229);L(6,229,4,239);L(4,239,0,239);
                }
                var root=type.unitPrefab.transform;
                var sets=type.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
                for(int i=start;i<Min(start+4,choices.Length);i++)
                {
                    int n=i,s=(i-start)%2==0?-1:1;
                    int y=i-start<2?138:221;
                    var tone=string.IsNullOrEmpty(Spec.mounts[n])?paper:green;
                    foreach(var h in sets[i].hardpoints)
                    {
                        if(h==null||!h.transform)continue;
                        Vector3 pos=root.InverseTransformPoint(h.transform.position);
                        int x=cx+Clamp(RoundToInt(pos.x*99/Max(1,type.width)),-48,48);
                        int z=182-Clamp(RoundToInt(pos.z*116/Max(1,type.length)),-55,55);
                        d.Stroke(cx+s*46,y,x,z,line,1);
                        d.Fill(x-3,z-3,7,7,tone);
                    }
                    m.Key(s<0?9:129,y-15,34,30,(i+1).ToString("00"),()=>{point=n;return Show(Screen.Point);},tone);
                }
            }
            void Pager(Mfd m,int count,int per,Screen back)
            {
                m.Key(6,281,97,36,"BACK",()=>Show(back));
                m.Key(109,281,86,36,"<",list>0?()=>{list--;return "PREVIOUS";}:null);
                m.Text(297,292,(list+1)+" / "+Max(1,(count+per-1)/per),paper);
                m.Key(410,281,96,36,">",count>(list+1)*per?()=>{list++;return "NEXT";}:null);
            }
            void Options(Mfd m)
            {
                const int per=6;
                bool mission=screen==Screen.Roles;
                int total=mission?roles.Length:choices[point].Length;
                string label=mission?"MISSION LOADOUT":Presets.Station(type,point);
                m.Text(256,48,Short(type.code+" / "+label,39),paper);
                for(int i=0;i<per&&i+list*per<total;i++)
                {
                    int n=i+list*per;
                    if(mission)
                    {
                        var role=roles[n]??=new Sortie(type,team,n);
                        string name=Wing.Name(type,n);
                        string status=role.error==null?role.spec.fuel+"%":"RESTRICTED";
                        m.Key(6,69+35*i,500,32,name+"   /   "+status,role.error==null?()=>Change(n,null):null,profile==n?green:paper);
                    }
                    else
                    {
                        var item=choices[point][n];
                        string name=item.label+"   /   "+RoundToInt(item.mass)+" KG";
                        m.Key(6,69+35*i,500,32,name,()=>Station(point,item.key),item.key==Spec.mounts[point]?green:paper);
                    }
                }
                Pager(m,total,per,Screen.Edit);
            }
            void Library(Mfd m)
            {
                m.Text(141,53,Short(type.code,11)+" PRESETS",paper);
                m.Key(281,42,225,34,"SAVE NEW",kit.error==null?()=>Show(Screen.Name):null);
                if(saved.Length==0)m.Text(256,156,"NO LOCAL PRESETS",paper);
                const int per=5;
                for(int i=0;i<per&&i+list*per<saved.Length;i++)
                {
                    var item=saved[i+list*per];int y=81+40*i;
                    m.Key(6,y,307,36,item.name,()=>Change(Presets.Custom,item.equipment),Presets.Same(Spec,item.equipment)?green:paper);
                    m.Key(317,y,111,36,"REPLACE",kit.error==null?()=>{pending=item;return Show(Screen.Replace);}:null);
                    m.Key(432,y,74,36,"DEL",()=>{pending=item;return Show(Screen.Delete);},amber);
                }
                Pager(m,saved.Length,per,Screen.Edit);
            }
            void Confirm(Mfd m)
            {
                if(screen==Screen.Copy)
                {
                    m.Text(256,65,"UPDATE HANGAR PLAN",amber);
                    m.Text(256,107,bay.label+" "+(seat+1).ToString("00")+" / "+type.code+" / "+Spec.fuel+"% FUEL",paper);
                    m.Text(256,148,Copies()+" MATCHING AIRCRAFT IN IDLE BAYS",paper);
                    m.Text(256,179,"APPLIES TO DEPLOY ALL",green);
                    m.Key(8,232,146,49,"CANCEL",()=>Show(Screen.Edit));
                    m.Key(161,232,159,49,"SET ONE",()=>Assign(false));
                    m.Key(327,232,177,49,"ALL "+type.code,()=>Assign(true),amber);
                    return;
                }
                m.Text(256,73,screen==Screen.Delete?"DELETE PRESET?":"REPLACE PRESET?",amber);
                m.Text(256,121,pending.name,paper);
                m.Text(256,166,"LOCAL LIBRARY",green);
                m.Key(25,232,218,49,"CANCEL",()=>Show(Screen.Library));
                m.Key(269,232,218,49,"CONFIRM",()=>Write(pending,screen==Screen.Delete?null:pending.name),amber);
            }
            void Keyboard(Mfd m)
            {
                bool fuel=screen==Screen.Fuel;
                m.Text(256,46,fuel?"FUEL PERCENT 25 - 100":"NAME THIS "+type.code+" LOADOUT",paper);
                m.d.Frame(6,67,500,33,line);
                m.Text(256,76,input.Length==0?"...":input,green);
                string keys=fuel?"1234567890":"1234567890QWERTYUIOPASDFGHJKL-ZXCVBNM./ ";
                int columns=fuel?5:10,width=500/columns,height=fuel?84:42;
                for(int i=0;i<keys.Length;i++)
                {
                    string key=keys[i].ToString();
                    m.Key(6+width*(i%columns),106+height*(i/columns),width-4,height-4,key==" "?"SP":key,()=>Input(key));
                }
                m.Key(6,281,158,36,"CANCEL",()=>Show(fuel?Screen.Edit:Screen.Library));
                m.Key(170,281,160,36,"CLR",()=>Input("CLR"));
                m.Key(336,281,170,36,"ENT",()=>Input("ENT"),green);
            }
        }
    }
}
