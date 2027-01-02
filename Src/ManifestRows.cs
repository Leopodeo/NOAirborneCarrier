using System;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal static partial class ManifestPanel
    {
        static void Select(int n,int index)
        {
            side=n;
            cursor=Clamp(index,-1,wing[n].Length-1);
        }
        static string AccessHint()
        {
            if(compact)return Definition==Plugin.Type?
                "Each VLS bank takes one missile type. Link banks to edit both wings together.":
                "Changes apply to this launch.";
            var rack=wing[side];
            if(Focus==null||!Berths.Pack(rack,out var slots))
                return "Select a position to set stores or reserve a berth for recovery.";
            uint loaded=Berths.InitialStock(rack);
            var z=new float[rack.Length];
            if(!Berths.Align(slots,loaded,cursor,z))return Focus.empty?
                "Reserved. A nearer aircraft must launch before this berth can accept a recovery.":
                "A nearer aircraft on this track must launch first.";
            if(Focus.empty)return "Open for recovery. The lift can reach this position.";
            int first=Berths.FirstReady(slots,loaded,z);
            return first==cursor?"Selected for the first launch from this bay.":
                "Available on the lift. The default launch is #"+(first+1).ToString("00")+".";
        }
        static void Lane(int n,int x)
        {
            var rack=wing[n];
            bool current=n==side;
            int free=rack.Count(a=>a.empty);
            string title=(n==0?"PORT":"STARBOARD")+"     "+(rack.Length-free)+" aboard";
            if(free>0)title+="   /   "+free+" reserved";
            if(rack.Length>0)title+="      "+RoundToInt(100*Berths.Used(rack))+"% deck";
            Key(x,58,current?416:521,36,title,"lane-"+n,()=>Select(n,0),current?lit:dim,17);
            if(current)Key(x+421,58,100,36,"CLEAR","clear",rack.Length==0?null:(Action)(()=>{
                wing[n]=Array.Empty<BerthSpec>();Select(n,-1);
            }),dim,15);
            Node(x,99,521,146,null,text,emptyCell);
            if(rack.Length==0)
            {
                Node(x+6,107,509,129,"EMPTY BAY",faint,Color.clear,18,"empty-"+n,()=>Select(n,-1));
                return;
            }
            if(!Berths.Pack(rack,out var layout))return;
            int edge=RoundToInt(515*(.5f-Berths.Hatch/Berths.Length));
            Node(x+3+edge,101,515-edge*2,2,null,text,current?hot:faint);
            Node(x+3+edge,241,515-edge*2,2,null,text,current?hot:faint);
            for(int i=0;i<rack.Length;i++)
            {
                int index=i;
                var entry=rack[i];var p=layout[i];var d=Wing.Type(entry.kind);
                int l=x+3+RoundToInt((.5f-(p.z+p.longitudinal*.5f)/Berths.Length)*515);
                int top=106+RoundToInt((.5f+(p.x-p.wide*.5f)/Berths.Width)*133);
                int w=RoundToInt(p.longitudinal*515/Berths.Length)-2,h=RoundToInt(p.wide*133/Berths.Width)-2;
                bool selected=current&&cursor==index;
                string label=(index+1).ToString("00")+"  "+(entry.empty?"OPEN":d.code);
                var cell=Node(l,top,w,h,label,entry.empty?gold:text,selected?lit:entry.empty?secondary:dim,h>40?16:14,
                    "seat-"+n+"-"+i,()=>Select(n,index));
                if(!entry.empty)Icon(cell,entry.kind,Min(55,h-29));
            }
        }
        static bool Room(int n,BerthSpec item)
        {
            var rack=wing[n];
            if(rack.Length>=Berths.Limit)return false;
            var next=new BerthSpec[rack.Length+1];
            Array.Copy(rack,next,rack.Length);next[rack.Length]=item;
            return Berths.Pack(next,out _);
        }
        static void Append(BerthSpec entry)
        {
            var rack=wing[side];
            Array.Resize(ref rack,rack.Length+1);
            rack[rack.Length-1]=entry.Copy();
            wing[side]=rack;cursor=rack.Length-1;
        }
        static void AddRow()
        {
            bool more=Wing.Types.Length>4;
            Label(20,257,more?145:185,40,side==0?"ADD TO PORT":"ADD TO STBD",faint,17);
            int pitch=more?186:220;
            for(int i=0;i<Min(4,Wing.Types.Length);i++)
            {
                int kind=i;var def=Wing.Type(kind);
                var entry=new BerthSpec{kind=kind};
                bool allowed=Wing.Fits(def)&&(!faction||Wing.Permitted(def,faction));
                bool fits=allowed&&Room(side,entry);
                string name=def?def.unitName:Wing.Types[kind];
                Key((more?167:205)+pitch*i,257,pitch-6,40,(fits?"+  ":"")+name,"add-"+i,
                    fits?(Action)(()=>Append(entry)):null,dim,16);
            }
            if(more)Key(911,257,168,40,"MORE AIRCRAFT","aircraft",()=>Choose(-3),lit,16);
        }
        static void AircraftPicker()
        {
            const int per=22;
            int offset=listPage*per+4,total=Wing.Types.Length;
            int count=Clamp(total-offset,0,per),end=Max(239,92+((count+1)/2)*51);
            sheet.sizeDelta=new Vector2(W,end+73);
            sheet.localScale=Vector3.one;
            Node(0,0,W,3,null,text,lit);
            Label(19,13,1059,34,side==0?"MORE AIRCRAFT    /    PORT":"MORE AIRCRAFT    /    STARBOARD",hot,22);
            Label(20,47,1059,32,"Select an aircraft to add one to the selected bay.",faint,16);
            for(int i=0;i<count;i++)
            {
                int kind=offset+i;
                var def=Wing.Type(kind);
                var entry=new BerthSpec{kind=kind};
                string why=!Wing.Fits(def)?"Unavailable":faction&&!Wing.Permitted(def,faction)?"Restricted":
                    !Room(side,entry)?"No space":null;
                string name=def?def.unitName:Wing.Types[kind];
                Key(i%2==0?21:558,88+i/2*51,521,45,why==null?"+   "+name:name+"    /    "+why,
                    "add-"+kind,why==null?(Action)(()=>{Append(entry);list=-2;}):null,alt,17);
            }
            PickerFooter(end,total-4,count,per);
        }
        static void Remove()
        {
            wing[side]=wing[side].Where((_,i)=>i!=cursor).ToArray();
            Select(side,cursor);
        }
        static void Fill(BerthSpec entry)
        {
            while(Room(side,entry))Append(entry);
        }
        static void CopyRole(BerthSpec entry)
        {
            foreach(var peer in wing.port.Concat(wing.starboard))
                if(peer!=entry&&peer.kind==entry.kind){peer.kit=entry.kit;peer.custom=entry.custom?.Clone();}
        }
        static void Profile(int index)
        {
            Focus.kit=index;Focus.custom=null;list=-2;
        }
        static void Choose(int point)
        {
            list=point;listPage=0;
        }
        static void StepRole(int direction)
        {
            var d=Definition;int n=Wing.ProfileCount(d);
            int i=Focus.kit==Presets.Custom?(direction<0?0:-1):Focus.kit;
            for(int count=0;count<n;count++)
            {
                i=(i+n+direction)%n;
                if(new Sortie(d,faction,i).error==null){Profile(i);return;}
            }
        }
        static void Customize(PresetSpec kit)
        {
            Focus.kit=Presets.Custom;Focus.custom=kit;list=-2;
        }
        static void StationChange(PresetSpec source,int p,string value)
        {
            var spec=source.Clone();
            var d=Definition;
            spec.mounts[p]=value;
            int mate=Presets.Mate(d,p);
            bool mirror=d==Plugin.Type&&p>=CarrierKits.FirstBank?linkBanks:link;
            if(mirror&&mate>=0)
            {
                var mounts=Presets.Options(d,faction,spec,mate);
                if(mounts.Any(m=>m.key==value))spec.mounts[mate]=value;
            }
            Customize(spec);
        }
        static void Fuel(PresetSpec source,int step)
        {
            var spec=source.Clone();spec.fuel=Clamp(spec.fuel+step,Presets.MinFuel,Presets.MaxFuel);
            Customize(spec);
        }
        static string LoadoutRows(BerthSpec entry,AircraftDefinition def,int y,int end)
        {
            var sortie=new Sortie(def,faction,entry.kit,entry.custom);
            var spec=sortie.spec??Presets.From(def,faction,0);
            Key(21,y,42,36,"<","role-prev",()=>StepRole(-1));
            Key(66,y,310,36,Wing.Name(def,entry.kit),"role",()=>Choose(-1),alt,18);
            Key(379,y,42,36,">","role-next",()=>StepRole(1));
            Key(452,y,42,36,"-","fuel-prev",spec.fuel>Presets.MinFuel?(Action)(()=>Fuel(spec,-5)):null);
            Node(497,y,166,36,"FUEL   "+spec.fuel+"%",text,alt);
            Key(666,y,42,36,"+","fuel-next",spec.fuel<Presets.MaxFuel?(Action)(()=>Fuel(spec,5)):null);
            bool pairs=false;
            for(int i=0;i<spec.mounts.Length;i++)if(Presets.Mate(def,i)>=0){pairs=true;break;}
            if(pairs)Key(721,y,compact?358:202,36,link?"LINK PYLON EDITS    ON":"LINK PYLON EDITS    OFF","symmetry",()=>link=!link,link?lit:dim,16);
            else Label(721,y,compact?358:202,36,spec.mounts.Length==0?"No weapon stations":"Select a station",faint,16,true);
            if(!compact)Key(928,y,151,36,"KIT PRESETS","kit-presets",()=>OpenLibrary(Scope.Kit));
            bool carrier=def==Plugin.Type&&spec.mounts.Length==CarrierKits.Stations;
            if(carrier)
            {
                // Leave the two pylon pairs linked by default, but allow a
                // different VLS mix on each side without changing that switch.
                var sets=def.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets;
                int total=0,loaded=0;
                for(int i=CarrierKits.FirstBank;i<sets.Length;i++)
                {
                    int cells=sets[i].hardpoints.Count;
                    total+=cells;
                    if(sortie.error==null&&sortie.loadout.mounts[i].WeaponMount)loaded+=cells;
                }
                Label(558,y+47,229,34,sortie.error==null?"VLS   "+loaded+" / "+total+" CELLS":"VLS    CHECK FIT",
                    sortie.error==null?hot:gold,17);
                Key(790,y+47,289,34,linkBanks?"LINK BANKS    ON":"LINK BANKS    OFF","bank-symmetry",
                    ()=>linkBanks=!linkBanks,linkBanks?lit:dim,16);
            }
            for(int i=0;i<spec.mounts.Length;i++)
            {
                // The carrier has a centre radar followed by two groups of
                // four. Draw each port selector beside its starboard mate.
                int p=i,cell=i;
                if(carrier&&i>0)
                {
                    int j=i-1;
                    cell=2+4*(j/4)+2*(j%2)+(j%4)/2;
                }
                int x=(cell%2==0?21:558),top=y+47+cell/2*38;
                var opts=Presets.Options(def,faction,spec,i);
                int ix=Array.FindIndex(opts,a=>a.key==spec.mounts[p]);
                bool change=opts.Length>1||ix<0;
                void Step(int delta)
                {
                    var opt=opts[ix<0?0:(ix+delta+opts.Length)%opts.Length];
                    StationChange(spec,p,opt.key);
                }
                string id="point-"+p;
                Label(x,top,153,34,Presets.Station(def,i),faint,16);
                Key(x+155,top,34,34,"<",id+"-prev",change?(Action)(()=>Step(-1)):null);
                Key(x+192,top,292,34,ix<0?"Unavailable":opts[ix].label,id,()=>Choose(p),ix<0?Panel.reject:alt,16);
                Key(x+487,top,34,34,">",id+"-next",change?(Action)(()=>Step(1)):null);
            }
            string summary=sortie.error??((entry.empty?"If loaded      ":"")+"Fuel   "+sortie.dispatchFuel.ToString("N0")+" kg        Stores   "+sortie.mass.ToString("N0")+
                " kg        Stores cost   "+UnitConverter.ValueReading(sortie.cost));
            Label(21,end-13,1058,30,summary,sortie.error==null?text:gold,17);
            return sortie.error;
        }
        static void Picker()
        {
            var d=Definition;
            int point=list;
            bool role=point<0;
            var entry=Focus;
            var spec=new Sortie(d,faction,entry.kit,entry.custom).spec??Presets.From(d,faction,0);
            var options=role?null:Presets.Options(d,faction,spec,point);
            int total=role?Wing.ProfileCount(d):options.Length;
            const int per=22;
            int offset=listPage*per;
            int count=Min(total-offset,per);
            int end=Max(239,92+((count+1)/2)*51);
            sheet.sizeDelta=new Vector2(1100,end+73);
            sheet.localScale=Vector3.one;
            Node(0,0,W,3,null,text,lit);
            Label(19,13,901,34,d.unitName+"    /    "+(role?"ROLE":Presets.Station(d,point)),hot,22);
            Label(20,47,1059,32,role?"Choose a preset. You can then change individual stations.":"Select a mount for this station. Unavailable combinations are omitted.",faint,16);
            for(int i=0;i<count;i++)
            {
                int n=i+offset,x=(i%2==0?21:558),y=88+(i/2)*51;
                var kit=role?new Sortie(d,faction,n):null;
                bool current=role?n==entry.kit:options[n].key==spec.mounts[point];
                string title=role?Wing.Name(d,n):options[n].label;
                float mass=role?kit.mass:options[n].mass,price=role?kit.cost:options[n].cost;
                string detail=kit?.error??(mass.ToString("N0")+" kg    "+UnitConverter.ValueReading(price));
                Action pick=()=>{if(role)Profile(n);else StationChange(spec,point,options[n].key);};
                var key=Node(x,y,521,45,title,kit?.error==null?text:faint,current?lit:alt,17,
                    "choice-"+n,kit?.error==null?pick:null,TMPro.TextAlignmentOptions.MidlineLeft);
                key.caption.offsetMin=new Vector2(13,0);key.caption.offsetMax=new Vector2(-190,0);
                Label(x+333,y,177,45,detail,kit?.error==null?text:gold,15,true);
            }
            PickerFooter(end,total,count,per);
        }
        static void PickerFooter(int end,int total,int count,int per)
        {
            int offset=listPage*per;
            Rule(end);
            if(total>per)
            {
                Key(21,end+14,152,42,"PREVIOUS","page-prev",offset>0?(Action)(()=>listPage--):null);
                Key(177,end+14,152,42,"NEXT","page-next",offset+count<total?(Action)(()=>listPage++):null);
                Label(350,end+14,282,42,(offset+1)+" - "+(offset+count)+"  /  "+total,faint);
            }
            Key(908,end+14,171,42,"BACK","back",()=>list=-2);
        }
    }
}
