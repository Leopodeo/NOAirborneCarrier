using System;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;
using Entry=AirborneCarrier.PresetLibrary.Entry;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        FlightFit flightFit;
        internal bool FitTyping=>flightFit!=null&&flightFit.Typing&&flightFit.Current;
        internal string FitInput(string key)=>flightFit!=null&&flightFit.Current?flightFit.Input(key):"SELECT AN AIRCRAFT";
        internal void FitPage(Mfd m)
        {
            var b=bays[lane];
            if(b==null||b.Busy||b.Damaged||!b.Loaded(Operations.DispatchSlot(b)))
            {
                flightFit=null;
                for(int side=0;side<2;side++)
                {
                    int n=side;
                    m.Key(20+240*n,94,232,53,n==0?"PORT":"STARBOARD",()=>{
                        lane=n;armedUntil=0;return "BAY SELECTED";
                    },n==lane?Display.green:Display.paper);
                }
                m.Text(256,176,b==null||b.Damaged?"BAY OFFLINE":b.Busy?"LIFT IN USE":"NO AIRCRAFT AVAILABLE",Display.amber);
                m.Text(256,211,"SELECT AN IDLE BAY",Display.paper);
                return;
            }
            if(flightFit==null||!flightFit.Current)flightFit=new FlightFit(b);
            flightFit.Draw(m);
        }

        // Snapshot the carrier's actual selected berth, not just its type. In-flight
        // recovery, a menu edit or cycling the lift knob invalidates stale touches.
        internal sealed partial class FlightFit
        {
            enum Screen { Edit,Roles,Point,Fuel,Library,Name,Delete,Replace,Copy }
            readonly Bay bay;
            readonly Palisade ship;
            readonly AircraftDefinition type;
            readonly FactionHQ team;
            readonly int seat;
            int revision,profile;
            uint inventory;
            PresetSpec source;
            Sortie kit;
            PresetSpec Spec=>kit.spec;
            PresetOption[][] choices;
            Sortie[] roles;
            Screen screen;
            int point,list,row;
            bool pair=true;
            string input="";
            PresetLibrary library;
            Entry[] saved;
            Entry pending;
            internal bool Typing=>screen==Screen.Name||screen==Screen.Fuel;
            internal bool Current=>ship&&bay.carrier&&ship.LiveCrew&&ship.bays[ship.lane]==bay&&bay.carrier.NetworkHQ==team&&
                !bay.Busy&&!bay.Damaged&&bay.revision==revision&&bay.inventory==inventory&&bay.Loaded(seat)&&
                Operations.DispatchSlot(bay)==seat&&Operations.Dial(bay,0)==profile&&ReferenceEquals(source,Operations.DispatchStores(bay));
            internal FlightFit(Bay b)
            {
                bay=b;ship=b.ship;team=b.carrier.NetworkHQ;seat=Operations.DispatchSlot(b);type=Operations.DispatchType(b);
                Refresh();
            }
            void Refresh()
            {
                revision=bay.revision;inventory=bay.inventory;
                profile=Operations.Dial(bay,0);source=Operations.DispatchStores(bay);
                kit=new Sortie(type,team,profile,source);
                if(Spec?.mounts==null)kit=new Sortie(type,team,0);
                choices=new PresetOption[Spec.mounts.Length][];
                for(int i=0;i<choices.Length;i++)choices[i]=Presets.Options(type,team,Spec,i);
                screen=Screen.Edit;input="";
            }
            bool Authorized=>Current&&ship.Powered&&Operations.Local(out var captain)&&ship.CanDirect(captain)&&
                captain.Aircraft==bay.carrier&&DeckLink.CanRequest&&Wing.Permitted(type,team);
            string Change(int role,PresetSpec spec)
            {
                if(!Authorized)return "RECHECK BERTH AND AUTHORITY";
                var next=new Sortie(type,team,role,spec);
                if(next.error!=null)return next.error;
                Operations.SetDispatch(bay,role,spec);
                Refresh();
                return ship.AvailableFuel<15000+kit.dispatchFuel?"LOW CARRIER FUEL":"NEXT SINGLE LAUNCH UPDATED";
            }
            internal string Fuel(int value)
            {
                if(value<Presets.MinFuel||value>Presets.MaxFuel)return "FUEL 25 TO 100 PERCENT";
                var draft=Spec.Clone();draft.fuel=value;
                return Change(Presets.Custom,draft);
            }
            internal string Station(int index,string key)
            {
                if(!Current||index<0||index>=choices.Length||!choices[index].Any(o=>o.key==key))return "CHECK STATION";
                var draft=Spec.Clone();draft.mounts[index]=key;
                int mate=Presets.Mate(type,index);
                if(pair&&mate>=0&&Presets.Options(type,team,draft,mate).Any(o=>o.key==key))draft.mounts[mate]=key;
                return Change(Presets.Custom,draft);
            }
            bool Eligible(Bay b)=>b!=null&&!b.Busy&&!b.Deploying&&!b.Damaged;
            bool Matches(Bay b,int i)=>b.Loaded(i)&&Wing.Type(b.manifest[i].kind)==type;
            int Copies()
            {
                int count=0;
                foreach(var b in ship.bays)if(Eligible(b))
                    for(int i=0;i<b.capacity;i++)if(Matches(b,i))count++;
                return count;
            }
            // Persist to the actual dispatch manifests without touching occupancy,
            // berth geometry, a launched aircraft, an active queue or editor data.
            internal string Assign(bool all)
            {
                if(!Authorized||!bay.carrier.IsServer||DeckLink.Client)return "HOST COMMAND REQUIRED";
                string error=new Sortie(type,team,profile,source).error;
                if(error!=null)return error;
                int count=0;
                foreach(var b in ship.bays)
                {
                    if(!Eligible(b)||!all&&b!=bay)continue;
                    BerthSpec[] next=null;
                    for(int i=0;i<b.capacity;i++)
                    {
                        if(!Matches(b,i)||!all&&i!=seat)continue;
                        if(next==null)next=(BerthSpec[])b.manifest.Clone();
                        var e=next[i]=b.manifest[i].Copy();e.kit=profile;e.custom=source?.Clone();
                        count++;
                    }
                    if(next!=null){b.manifest=next;b.revision++;}
                }
                Operations.SelectDispatch(bay,seat);
                Refresh();
                return all?"UPDATED "+count+" "+type.code+" AIRCRAFT":"BERTH "+(seat+1)+" UPDATED";
            }

            string OpenLibrary()
            {
                library=new PresetLibrary();
                string error=library.Open();
                if(error!=null)return error;
                saved=library.For(type.jsonKey).ToArray();
                return Show(Screen.Library);
            }
            string Write(Entry before,string name)
            {
                if(!Authorized)return "RECHECK BERTH AND AUTHORITY";
                if(name!=null&&kit.error!=null)return kit.error;
                var after=name==null?null:new Entry{name=name,equipment=Spec.Clone()};
                string error=library.Change(before,after);
                if(error!=null)return error;
                saved=library.For(type.jsonKey).ToArray();
                Show(Screen.Library);
                return name==null?"PRESET DELETED":"PRESET SAVED";
            }
            string Name()
            {
                string name=input.Trim();
                if(name.Length==0)return "ENTER A NAME";
                pending=saved.FirstOrDefault(e=>string.Equals(e.name,name,StringComparison.OrdinalIgnoreCase));
                return pending==null?Write(null,name):Show(Screen.Replace);
            }
            internal string Input(string key)
            {
                if(!Authorized)return "RECHECK BERTH AND AUTHORITY";
                if(key=="SEL"&&!Typing)return Choose(1);
                if((key=="+"||key=="-")&&(screen==Screen.Edit||screen==Screen.Fuel))
                    return Fuel(Clamp(Spec.fuel+(key=="+"?5:-5),Presets.MinFuel,Presets.MaxFuel));
                if(screen==Screen.Edit&&key.Length==1&&char.IsDigit(key[0]))Show(Screen.Fuel);
                if(!Typing)return "SELECT FUEL OR SAVE NEW";
                if(key=="ENT")
                {
                    if(screen==Screen.Name)return Name();
                    return int.TryParse(input,out int pct)?Fuel(pct):"ENTER FUEL PERCENT";
                }
                if(key=="CLR")input=input.Length>0?input.Substring(0,input.Length-1):"";
                else if(key.Length==1&&(screen==Screen.Name||char.IsDigit(key[0])))
                {
                    if(input.Length>=(screen==Screen.Name?PresetLibrary.NameLimit:3))return "FIELD FULL";
                    input+=key;
                }
                return screen==Screen.Name?"ENT TO SAVE":"ENT TO SET FUEL";
            }
            string Show(Screen next)
            {
                input="";list=0;screen=next;
                if(next==Screen.Roles)roles=new Sortie[Wing.ProfileCount(type)];
                return next==Screen.Fuel?"FUEL 25 TO 100 PERCENT":next==Screen.Name?"ENTER PRESET NAME":
                    next==Screen.Copy?"CONFIRM HANGAR UPDATE":next==Screen.Edit?"SINGLE LAUNCH":"SELECT OPTION";
            }
        }
    }
}
