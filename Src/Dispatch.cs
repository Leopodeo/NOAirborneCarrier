using System;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal static partial class Operations
    {
        static WingPlan recipe;
        static PresetSpec carrierSpec;
        sealed class FlightChoice
        {
            internal Bay bay;
            internal int revision,seat;
            internal uint inventory;
            internal PresetSpec stores;
            internal bool Valid(Bay b)=>b==bay&&revision==b.revision&&inventory==b.inventory&&b.Loaded(seat);
            internal void Select(Bay b,int i)
            {
                bay=b;revision=b.revision;inventory=b.inventory;seat=i;
                stores=b.Usable(i)?b.manifest[i].custom:null;
                profiles[b.side]=b.Usable(i)?b.manifest[i].kit:0;
            }
        }
        static readonly FlightChoice[] selection={new FlightChoice(),new FlightChoice()};
        static void Forget()
        {
            for(int i=0;i<2;i++){selection[i].bay=null;selection[i].stores=null;profiles[i]=0;}
        }
        static FlightChoice Choice(Bay bay)
        {
            var c=selection[bay.side];
            if(!c.Valid(bay))c.Select(bay,bay.Selected);
            return c;
        }
        internal static int DispatchSlot(Bay bay)=>bay.Busy?bay.slot:Choice(bay).seat;
        internal static PresetSpec DispatchStores(Bay bay)=>Choice(bay).stores;
        internal static bool SelectDispatch(Bay bay,int slot,bool reset=false)
        {
            if(bay==null||bay.Busy||!bay.Loaded(slot)||!bay.Gate(slot,out _))return false;
            var choice=Choice(bay);
            if(reset||choice.seat!=slot)choice.Select(bay,slot);
            bay.ship.armedUntil=0;next=0;
            return true;
        }
        internal static int StepDispatch(Bay bay,int step)
        {
            if(!bay.Busy)PickSeat(bay,step);
            return DispatchSlot(bay);
        }

        // A single-launch edit is the same local selection used by the operations
        // panel and the physical release switch. Nothing is paid or spawned here.
        internal static void SetDispatch(Bay bay,int kit,PresetSpec stores)
        {
            var choice=Choice(bay);
            profiles[bay.side]=kit;
            choice.stores=stores?.Clone();
            bay.ship.armedUntil=0;next=0;
        }
        internal static AircraftDefinition DispatchType(Bay bay)
        {
            int i=DispatchSlot(bay);
            return bay.Usable(i)?Wing.Type(bay.manifest[i].kind):bay.type;
        }
        static int StepKit(int n,int current,int delta)
            =>delta==0?current:Wrap((current==Presets.Custom?(delta>0?-1:0):current)+delta,n);
        internal static int Dial(Bay bay,int delta)
        {
            var c=Choice(bay);
            if(delta==0)return profiles[bay.side];
            var d=DispatchType(bay);
            c.stores=null;
            bay.ship.armedUntil=0;
            return profiles[bay.side]=StepKit(Wing.ProfileCount(d),profiles[bay.side],delta);
        }
        internal static string Dispatch(Bay bay)
        {
            var c=Choice(bay);
            return bay.Reserve(null,profiles[bay.side],c.stores,c.seat);
        }
        static void PickSeat(Bay bay,int delta)
        {
            var choice=Choice(bay);
            for(int i=1;i<bay.capacity;i++)
            {
                int n=Wrap(choice.seat+i*delta,bay.capacity);
                if(!bay.Loaded(n)||!bay.Gate(n,out _))continue;
                choice.Select(bay,n);bay.ship.armedUntil=0;break;
            }
        }
        static void EditLaunch(Bay bay,Player p)
        {
            var choice=Choice(bay);int at=choice.seat;
            ManifestPanel.Loadout(ui.canvas.transform,DispatchType(bay),p.HQ,profiles[bay.side],choice.stores,(id,spec)=>{
                if(!bay.ship||bay.Busy||!choice.Valid(bay)||choice.seat!=at){Message("Lift changed. Select a new flight.");return;}
                SetDispatch(bay,id,spec);
            });
        }
        static void Deployment(Player p,Bay bay,bool stop)
        {
            if(!bay.ship||!bay.carrier||!bay.ship.CanDirect(p)){Message("Carrier command required");return;}
            string why=stop?bay.StopDeployment(p):bay.DeployAll(p);
            if(why!=null){Message(why);return;}
            if(bay.ship.lane==bay.side)bay.ship.armedUntil=0;
            toast=null;
        }
        static void FlightLine(Player p,Bay bay,bool fly,string key)
        {
            var choice=Choice(bay);int at=choice.seat;
            var d=DispatchType(bay);
            string why=bay.Ready(at);
            if(bay.Usable(at))
            {
                int available=0;
                for(int j=0;j<bay.capacity;j++)if(bay.Loaded(j)&&bay.Gate(j,out _))available++;
                if(available>1||bay.manifest.Length>1&&bay.manifest.Any(s=>s.kind!=bay.manifest[at].kind))
                    ui.Step("Aircraft",d.unitName+"   #"+(at+1).ToString("00"),available>1?k=>PickSeat(bay,k):(Action<int>)null,key+"-seat");
            }
            bool captain=bay.ship.CanDirect(p)&&bay.stock>0;
            if(why!=null&&!captain){ui.Line(why,Panel.amber);return;}
            int profile=profiles[bay.side];var custom=choice.stores;
            string title=fly?"Launch AI":"Fly";
            Sortie fit=null;
            if(why==null)
            {
                fit=new Sortie(d,p.HQ,profile,custom);
                ui.Step("Edit stores",Wing.Name(d,profile)+"   "+RoundToInt(100*fit.fuel)+"%",step=>Dial(bay,step),key+"-kit",
                    Panel.green,()=>EditLaunch(bay,p));
                why=fly?fit.error:fit.Denied(p,p.HQ);
                if(why==null&&bay.ship.AvailableFuel<15000+fit.dispatchFuel)why="Carrier fuel reserve";
                string aircraft=captain?d.code:d.unitName;
                title=fly?"Launch AI   /   "+aircraft:"Fly "+aircraft+"   /   Stores "+UnitConverter.ValueReading(fit.Quote(p));
            }
            Action single=why==null?()=>Reserve(bay,fly?null:p,profile,custom,at):(Action)null;
            if(!captain)ui.Button(title,single,key+"-launch",Panel.accept);
            else
            {
                // The selected rail and any one-off edits apply to the single
                // launch only. Preview the same first saved fit the host books.
                int first=bay.Next();
                string all=bay.Ready(first);
                if(all==null)
                {
                    var entry=bay.manifest[first];
                    var saved=at==first&&fit!=null&&entry.kit==profile&&Presets.Same(entry.custom,custom)?fit:
                        new Sortie(Wing.Type(entry.kind),p.HQ,entry.kit,entry.custom);
                    all=saved.error;
                    if(all==null&&bay.ship.AvailableFuel<15000+saved.dispatchFuel)all="Carrier fuel reserve";
                }
                ui.Two(title,single,"Deploy All   /   "+bay.stock+" AI",all==null?()=>Deployment(p,bay,false):(Action)null,
                    key,Panel.accept,Panel.button,key+"-launch",key+"-deploy-all");
                if(all!=null&&all!=why)ui.Line("Deploy All   /   "+all,Panel.amber);
            }
            if(why!=null)ui.Line(why,Panel.amber);
        }
        static void EditWing(Player p)
        {
            var equipment=new Sortie(Plugin.Type,p.HQ,preset,carrierSpec).spec;
            ManifestPanel.OpenPlan(ui.canvas.transform,recipe??Manifest.Standard(left,right),p.HQ,equipment,
                (s,fit)=>{
                    recipe=Manifest.Decode(s);
                    if(fit!=null){preset=Presets.Custom;carrierSpec=fit;}
                    next=0;
                },null);
        }
        static void Departure(Player p)
        {
            void OwnStores()=>ManifestPanel.Loadout(ui.canvas.transform,Plugin.Type,p.HQ,preset,carrierSpec,
                (id,value)=>{preset=id;carrierSpec=value;next=0;});
            ui.Step("AC-91 stores",Wing.Name(Plugin.Type,preset),k=>{
                preset=StepKit(Wing.ProfileCount(Plugin.Type),preset,k);carrierSpec=null;
            },"stores",Panel.green,OwnStores);
            if(recipe==null)
            {
                ui.Step("Port",WingLabel(left),k=>left=Wrap(left+k,Wing.Types.Length),"left");
                ui.Step("Starboard",WingLabel(right),k=>right=Wrap(right+k,Wing.Types.Length),"right");
            }
            else
            {
                string Summary(BerthSpec[] row)=>row.Length==0?"Empty bay":
                    string.Join("    ",row.GroupBy(a=>a.kind).Select(g=>g.Count(a=>!a.empty)+"x "+Wing.Type(g.Key).code));
                ui.Pair("Port",Summary(recipe.port));ui.Pair("Starboard",Summary(recipe.starboard));
            }
            ui.Two("Edit AC-91 stores",OwnStores,"Plan air wing",()=>EditWing(p),"plan");
            if(recipe==null)
            {
                if(Plugin.ReserveCradle.Value)ui.Line("AI patrol keeps one starboard berth clear.",Panel.muted,15);
            }
            else ui.Button("Return to standard wing",()=>recipe=null,"default-wing");
        }
    }
}
