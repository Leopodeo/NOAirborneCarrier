using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using NuclearOption.Networking;
using HarmonyLib;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal static partial class Operations
    {
        internal static Panel ui;
        internal static bool Visible=>ui!=null&&ui.canvas&&ui.canvas.activeSelf;
        internal static Palisade selected;
        internal static Bay pending;
        static int left,right,field,preset;
        internal static readonly int[] profiles=new int[2];
        static float next,until,missingSince;
        static bool create;
        static string toast;
        const CursorFlags Flag=(CursorFlags)(1<<17);
        internal static bool Suppress(Pilot __instance)
            =>!(__instance&&__instance.aircraft&&(SupplyLift.Secured(__instance.aircraft)||
                (Visible||Hands.Active)&&GameManager.IsLocalAircraft(__instance.aircraft)));
        internal static void Message(string text)
        {
            toast=text;until=Time.unscaledTime+5;next=0;
            if(!Visible&&GameplayUI.i&&!string.IsNullOrEmpty(text))GameplayUI.i.GameMessage(text);
        }
        internal static void Action(Action callback)
        {
            try{callback();next=0;Mechanics.MapClick();}
            catch(Exception e){Message("Unable to complete operation");Plugin.Fault(e);}
        }
        internal static void Hide()
        {
            if(Visible&&ManifestPanel.Visible&&GameManager.gameState!=GameState.Editor)ManifestPanel.Cancel();
            if(ui!=null&&ui.canvas)ui.canvas.SetActive(false);
            if(CursorManager.GetFlag(Flag))CursorManager.SetFlag(Flag,false);
        }
        internal static void Reset()
        {
            Hide();ui?.Dispose();ui=null;pending=null;selected=null;toast=null;field=0;preset=0;
            Forget();recipe=null;carrierSpec=null;
        }
        internal static void Toggle()
        {
            if(Visible){Hide();return;}
            if(!Local(out var p))return;
            if(ui==null||!ui.canvas)
            {
                ui=new Panel();
                left=Clamp(Plugin.Port.Value,0,3);right=Clamp(Plugin.Starboard.Value,0,3);
            }
            ui.canvas.SetActive(true);
            var active=p.Aircraft?p.Aircraft.GetComponent<Palisade>():null;
            if(active)selected=active;
            if(!selected||!selected.Active||selected.plane.NetworkHQ!=p.HQ)
                selected=Palisade.Friendly(p.HQ).FirstOrDefault();
            create=!selected&&!p.Aircraft;
            CursorManager.SetFlag(Flag,true);next=0;
            Render(p);
        }
        internal static bool CancelSeat(Player p)
        {
            var b=pending;
            if(!p||p.Aircraft||b==null||!b.ship||!b.carrier||b.pilot!=p||
               b.stage<Stage.Traverse||b.stage>Stage.Hold)return false;
            if(DeckLink.Client)
            {
                string denial=DeckLink.Ask(new DeckRequest(Order.Cancel,b.carrier.NetId,b.side));
                if(denial!=null){Message(denial);return false;}
            }
            else b.Cancel("Launch cancelled");
            return true;
        }
        internal static void Tick()
        {
            if(!Mission)
            {
                if(ui!=null||pending!=null)Reset();
                return;
            }
            if(!Local(out var p)){if(Visible)Hide();return;}
            if(CarrierPicker.Open)return;
            if(pending!=null)
            {
                if(p.Aircraft)
                {
                    Arrival.Launched(pending,p.Aircraft);
                    pending=null;FlightView();Hide();
                }
                else if(!pending.ship||!pending.ship.Active||pending.pilot!=p)
                {
                    if(DeckLink.Client&&pending.ship&&pending.ship.Active)
                    {
                        // Mirage may deliver the unoccupied lift before the
                        // native spawn and player assignment have completed.
                        if(missingSince<=0)missingSince=Time.unscaledTime;
                        if(Time.unscaledTime-missingSince<2.8f)return;
                    }
                    string reason=pending.message;pending=null;
                    GameplayUI.i.ShowSelectAirbase();
                    DynamicMap.i.Maximize();
                    Message(reason??"Launch cancelled");
                }
            }
            if(CursorManager.GetFlag(CursorFlags.Chat|CursorFlags.Loading|CursorFlags.GameMenu|CursorFlags.Dialogue))
            {
                if(Visible)Hide();
                return;
            }
            if(p.Aircraft&&!Plugin.IsOurs(p.Aircraft)){if(Visible)Hide();return;}
            if(ManifestPanel.Visible)
            {
                if(Input.GetKeyDown(KeyCode.Escape)||!ManifestPanel.Naming&&Input.GetKeyDown(Plugin.Toggle.Value))
                {
                    var back=ManifestPanel.Get("back");
                    if(back)back.onClick.Invoke();else ManifestPanel.Cancel();
                    next=0;
                }
                return;
            }
            if(!Visible&&!DynamicMap.mapMaximized&&Time.timeScale>0&&Input.GetKeyDown(Plugin.Assist.Value))
            {
                if(pending!=null&&CancelSeat(p))return;
                if(p.Aircraft&&p.Aircraft.TryGetComponent<Palisade>(out var ship)&&ship.guided)
                {
                    ship.guided=false;
                    if(ship.Powered)ship.Indicate(Fx.Tick);
                    Message("AC-91     Manual flight");return;
                }
            }
            if(Input.GetKeyDown(Plugin.Toggle.Value)){Toggle();return;}
            if(!Visible||Time.unscaledTime<next)return;
            Render(p);
        }
        static void Render(Player p)
        {
            next=Time.unscaledTime+.16f;
            ui.Begin();
            ui.Title("AIRBORNE OPERATIONS",Hide);
            if(!DeckLink.Joined){ui.Line(DeckLink.ConnectionStatus,Panel.amber);ui.End();return;}
            var player=p.Aircraft;
            if(!player)
            {
                ui.Pair("Pilot allocation",UnitConverter.ValueReading(p.Allocation));
                ui.Two("Active carriers",()=>create=false,"Air start",()=>create=true,"tabs",
                    create?Panel.button:Panel.accept,create?Panel.accept:Panel.button);
                ui.Divider();
            }
            if(!player&&create)StartPage(p);
            else CarrierPage(p);
            if(toast!=null&&Time.unscaledTime<until){ui.Divider();ui.Line(toast,Panel.amber,16,30);}
            ui.End();
        }
        internal static int Wrap(int i,int length)=>length==0?0:((i%length)+length)%length;
        static string WingLabel(int i)
        {
            var d=Wing.Type(i);return d?Wing.Count(d)+" x "+d.unitName:"Unavailable";
        }
        static void StartPage(Player p)
        {
            var bases=Fields(p.HQ).ToArray();
            if(bases.Length==0){ui.Line("No operational home airfield.",Panel.amber);return;}
            field=Wrap(field,bases.Length);
            var b=bases[field];
            ui.Line("AC-91  PALISADE",Panel.green,20,34);
            ui.Step("Home field",b.SavedAirbase.DisplayName,k=>field=Wrap(field+k,bases.Length),"field");
            Departure(p);
            var kit=new Sortie(Plugin.Type,p.HQ,preset,carrierSpec);
            bool restricted=recipe!=null?!Berths.Valid(recipe.port,p.HQ)||!Berths.Valid(recipe.starboard,p.HQ):
                !Wing.Permitted(Wing.Type(left),p.HQ)||!Wing.Permitted(Wing.Type(right),p.HQ);
            string denial=restricted?"Check wing and mission restrictions":null;
            string own=denial??Available(p,b,false,kit),ai=denial??Available(p,b,true,kit);
            ui.Pair("Air start","2,600 m AGL   /   522 km/h");
            ui.Pair("Fuel",RoundToInt(kit.fuel*100)+"%");
            ui.Divider();
            ui.Button("Pilot AC-91   /   "+UnitConverter.ValueReading(kit.Quote(p)),own==null?()=>Start(p,b,false):null,"pilot",Panel.accept);
            ui.Button("Call AI patrol   /   "+UnitConverter.ValueReading(Plugin.Type.value+kit.cost),ai==null?()=>Start(p,b,true):null,"ai",Panel.accept);
            if(own!=null||ai!=null)ui.Line(own??ai,Panel.amber);
            ui.Divider();
            ui.Line("Call a patrol to launch from a moving carrier.",Panel.muted,15);
            ui.Line("For runway starts use the airbase aircraft list.",Panel.muted,15);
        }
        static void Start(Player p,Airbase b,bool ai)
        {
            if(DeckLink.Client)
            {
                Message(DeckLink.Ask(new DeckRequest(ai?Order.Patrol:Order.Fly,b.NetId,left,right,preset,custom:carrierSpec,manifest:recipe))??"Request sent");
                return;
            }
            var reason=Deploy(p,b,ai,left,right,preset,out var result,recipe,carrierSpec);
            if(reason!=null){Message(reason);return;}
            Started(result,ai);
        }
        internal static void Started(Palisade result,bool ai)
        {
            selected=result;create=false;Forget();toast=null;
            if(!ai){FlightView();Hide();return;}
            Message(Visible?"Patrol airborne. Choose a launch bay.":"AC-91 airborne. Select a flight on the map.");
        }
        static void CarrierPage(Player p)
        {
            var units=Palisade.Friendly(p.HQ).OrderBy(a=>a.plane.NetId).ToArray();
            var own=p.Aircraft?p.Aircraft.GetComponent<Palisade>():null;
            if(own)selected=own;
            if(units.Length==0)
            {
                ui.Line("No allied carriers airborne.",Panel.amber);
                if(!p.Aircraft)ui.Button("Plan an air start",()=>create=true,"plan");
                return;
            }
            int position=Array.IndexOf(units,selected);
            if(position<0){position=0;selected=units[0];}
            var ship=selected;var a=ship.plane;
            ui.Step("Carrier","AC-91   #"+a.NetId+(a.Player?"   PILOT":"   AI"),own||units.Length<2?null:k=>{
                selected=units[Wrap(position+k,units.Length)];Forget();
            },"select",Panel.green);
            ui.Pair("Altitude / AGL",RoundToInt(ship.Altitude)+" m    /    "+RoundToInt(a.radarAlt)+" m");
            ui.Pair("Track / speed",(RoundToInt(ship.Heading)%360).ToString("000")+"°    /    "+RoundToInt(a.speed*3.6f)+" km/h");
            if(!a.Player&&ship.patrolMode!=PatrolMode.None)
                ui.Pair("AI patrol",ship.PatrolLabel,ship.Evading?Panel.amber:Panel.green);
            if(ship.CanDirect(p)&&(!p.Aircraft||own))
                Guidance(ship,own);
            if(p.Aircraft&&!own)ui.Pair("Range",((p.Aircraft.transform.position-a.transform.position).magnitude*.001f).ToString("F1")+" km");
            if(own)
            {
                if(ship.supply?.Status is string delivery)ui.Pair("Top lift",delivery,Panel.green);
                ui.Pair("Service stores",RoundToInt(ship.magazine)+" kg   /   "+RoundToInt(a.GetFuelQuantity()*.001f)+" t fuel");
                if(!DeckLink.Client)
                {
                    ui.Step("AI orders",ship.WingModeLabel,k=>Message(ship.CycleWingMode(k)),"wing-task");
                    ui.Two("Strike selected",()=>Message(ship.StrikeSelected()),ship.AutoWing?"Auto wing ON":"Auto wing OFF",()=>Message(ship.ToggleAutoWing()),"airwing");
                }
                else ui.Step("AI orders",ship.cover?"Close air cover":"Faction tasking",k=>Command(ship,Order.Cover,ship.cover?-1:1,()=>ship.cover=!ship.cover),"wing-task");
            }
            foreach(var bay in ship.bays)if(bay!=null)DeckPage(p,bay,own);
            if(ship.CanDirect(p)&&ship.bays.Any(b=>b!=null&&!b.Busy&&b.stock>0))
                ui.Line("Deploy All uses each aircraft's saved stores.",Panel.muted,15);
        }
        static void Command(Palisade ship,Order order,int direction,Action local,int side=0)
        {
            if(DeckLink.Client&&(!ship.plane.Player||order==Order.Cover||order==Order.Cancel||order==Order.WaveOff||order==Order.Recall))
            {
                string reason=DeckLink.Ask(new DeckRequest(order,ship.plane.NetId,side,direction>0?1:0));
                if(reason!=null)Message(reason);
            }
            else
            {
                local();
                if(order==Order.Orbit||order==Order.Heading||order==Order.Speed||order==Order.Course||order==Order.Altitude)
                    ship.PatrolOrder();
            }
        }
        static void Guidance(Palisade ship,bool fly)
        {
            ui.Divider();
            ui.Pair("Flight director",ship.guided?(ship.turning?"Orbit":"Hold heading"):"Manual",ship.guided?Panel.green:Panel.muted);
            if(ship.plane.radarAlt<=60){ui.Line("Available above 60 m AGL",Panel.muted);return;}
            ui.Two("Hold heading",()=>Command(ship,Order.Heading,0,()=>ship.Guide(false)),"Orbit",()=>Command(ship,Order.Orbit,0,()=>ship.Guide(true)),"steer");
            if(!ship.guided)return;
            ui.Step("Altitude",RoundToInt(ship.targetAltitude)+" m",k=>Command(ship,Order.Altitude,k,()=>ship.targetAltitude=Clamp(Round(ship.targetAltitude*.01f)*100+k*100,650,8000)),"alt");
            if(ship.bays.Any(b=>b!=null&&b.stage>=Stage.Approach))
                ui.Pair("Recovery speed",RoundToInt(ship.ManagedSpeed*3.6f)+" km/h",Panel.amber);
            else ui.Step("Airspeed",RoundToInt(ship.targetSpeed*3.6f)+" km/h",k=>Command(ship,Order.Speed,k,()=>ship.targetSpeed=Clamp(ship.targetSpeed+k*5,100,178)),"speed");
            if(!ship.turning)ui.Step("Heading",RoundToInt(ship.course).ToString("000")+"°",k=>Command(ship,Order.Course,k,()=>{ship.directTo=false;ship.course=Repeat(ship.course+k*5,360);}),"course");
            if(fly)ui.Button("Resume manual flight",()=>ship.guided=false,"manual");
        }
        static void DeckPage(Player p,Bay bay,bool fly)
        {
            string key=bay.side==0?"port":"starboard";
            ui.Divider();
            ui.Status(bay);
            if(bay.Busy)
            {
                ui.Pair("Door / lift",RoundToInt(100*bay.open)+"%   /   "+RoundToInt(100*bay.depth)+"%");
                if(bay.message!=null)ui.Line(bay.message,Panel.amber);
                if(bay.Deploying&&bay.ship.CanDirect(p))
                    ui.Button("Cancel Deploy All    /    "+bay.stock+" remaining",()=>Deployment(p,bay,true),key+"-stop",Panel.reject);
                else if((bay.pilot==p||bay.ship.CanDirect(p))&&bay.stage<=Stage.Hold)
                    ui.Button("Cancel launch",()=>Command(bay.ship,Order.Cancel,0,()=>bay.Cancel("Launch cancelled"),bay.side),key+"-cancel",Panel.reject);
                if(bay.guest)
                {
                    var error=bay.Error;
                    ui.Pair("Rendezvous",error.magnitude.ToString("F0")+" m    /    "+bay.Closing.magnitude.ToString("F1")+" m/s");
                    if(error.magnitude<300)ui.Pair("Offset m    X Y Z",$"{error.x:F1}   {error.y:F1}   {error.z:F1}");
                    if(bay.stage==Stage.Service)ui.Pair("Latch",CeilToInt(Max(0,bay.ServiceTime-bay.duration))+" s remaining",Panel.green);
                    if(p.Aircraft==bay.guest||bay.ship.CanDirect(p))ui.Button("Wave off",()=>Command(bay.ship,Order.WaveOff,0,()=>bay.WaveOff("Wave off"),bay.side),key+"-wave",Panel.reject);
                }
                return;
            }
            if(p.Aircraft&&!fly)return;
            if(bay.stage==Stage.Standby&&bay.message!=null)ui.Line(bay.message,Panel.amber);
            if(fly&&bay.Recallable)
            {
                var plane=bay.Recallable;
                string hold=bay.CanReceive(plane);
                string recall="Recover AI   /   "+plane.definition.code+"   #"+plane.NetId;
                if(hold!=null)recall+="    "+hold;
                ui.Button(recall,hold==null?()=>Command(bay.ship,Order.Recall,0,()=>
                    Message(bay.Recover(plane,true)??"Recovery started"),bay.side):(Action)null,key+"-recall");
            }
            FlightLine(p,bay,fly,key);
        }
        internal static void LiftCamera(CameraStateManager __0)
        {
            var bay=pending;
            if(bay==null||!bay.ship||!bay.ship.Active||bay.carrier!=__0.followingUnit||!bay.pilot||!bay.Busy||DynamicMap.mapMaximized)return;
            var tr=bay.ship.transform;
            float move=SmoothStep(0,1,bay.open);
            float drop=SmoothStep(0,1,bay.depth);
            float sign=bay.side==0?-1:1;
            var offset=Vector3.Lerp(new Vector3(74*sign,-52,105),new Vector3(7.5f*sign,-35,32),move);
            offset+=new Vector3(7*sign,4,-6)*drop;
            var at=bay.center+offset;
            var aim=bay.center-new Vector3(0,Lerp(3,19,drop),0);
            __0.transform.SetPositionAndRotation(tr.TransformPoint(at),tr.rotation*Quaternion.LookRotation(aim-at,Vector3.up));
        }
        internal static void Reserve(Bay bay,Player p,int kit=-1,PresetSpec custom=null,int requested=255)
        {
            var why=bay.Reserve(p,kit,custom,requested);
            if(why!=null){Message(why);return;}
            toast=null;
            if(!p)return;
            if(DeckLink.Client){Message("Request sent");return;}
            ViewLift(bay);
        }
        internal static void ViewLift(Bay bay)
        {
            missingSince=0;pending=bay;
            FlightView();
            CameraStateManager.i.SetFollowingUnit(bay.carrier);
            Hide();
            Message(bay.label+" lift     "+Plugin.Assist.Value+" to cancel launch");
        }
    }
}
