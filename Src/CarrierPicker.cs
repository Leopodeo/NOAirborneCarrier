using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.MissionEditorScripts.Buttons;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    // Use the stock spawn-map selector, aircraft inventory and weapon editor.
    // The local preview needs an airfield camera stand and a static surface.
    // It never registers a new Airbase, writes to HQ lists or calls the field
    // spawn RPC. Actual reservations go through the two physical lifts.
    internal static class CarrierPicker
    {
        static Palisade selected;
        static string oldName,mapName;
        static bool oldButton,oldPanel;
        static Session current;
        internal static bool Open=>current!=null&&current.menu;
        internal static void Install(Harmony h)
        {
            void Bind(Type type,string method,string prefix=null,string postfix=null)
                =>h.Patch(AccessTools.Method(type,method),
                    prefix:prefix==null?null:new HarmonyMethod(typeof(CarrierPicker),prefix),
                    postfix:postfix==null?null:new HarmonyMethod(typeof(CarrierPicker),postfix));
            var menu=typeof(AircraftSelectionMenu);
            Bind(typeof(GameplayUI),"SelectAircraft",nameof(Select));
            Bind(menu,"SpawnPreview",nameof(BeforePreview),nameof(AfterPreview));
            Bind(menu,"Update",null,nameof(Update));
            Bind(menu,"FlyAircraftAsync",nameof(Fly));
            Bind(menu,"GoToNextAirbase",nameof(Next));
            Bind(menu,"GoToPreviousAirbase",nameof(Previous));
            Bind(menu,"OnDestroy",nameof(Close));
            Bind(typeof(AircraftInventoryMenu),"Refresh",nameof(Inventory));
            Bind(typeof(AircraftSelectionButton),"UpdateOwned",null,nameof(OnboardCount));
            Bind(typeof(LoadoutSelector),"SaveDefaults",nameof(AllowSave));
        }
        static bool Friendly(Palisade ship,Player p)=>ship&&ship.Active&&p&&p.HQ&&ship.plane.NetworkHQ==p.HQ&&
            !p.Aircraft&&!p.AircraftSpawnPending&&DeckLink.CanRequest&&(!DeckLink.Client||ship.linked);
        internal static bool HasStock(Palisade ship,Player p)
        {
            if(!Friendly(ship,p))return false;
            foreach(var b in ship.bays)
                if(b!=null&&!b.Busy&&!b.Damaged&&b.stock>0)return true;
            return false;
        }
        static Palisade AtCursor(Player p)
        {
            var icons=DynamicMap.i.selectedIcons;
            if(icons.Count!=1||!(icons[0] is UnitMapIcon u)||!u||!u.unit||
                !u.unit.TryGetComponent<Palisade>(out var ship)||!Friendly(ship,p))return null;
            return ship;
        }
        internal static void SelectMap(Player p)
        {
            var ship=AtCursor(p);
            if(mapName==null&&!ship)return;
            if(ship&&selected==ship&&mapName==Native.Get<TMP_Text>(GameplayUI.i,"airbaseName").text)return;
            ReleaseMap();
            if(!ship)return;
            var ui=GameplayUI.i;
            var label=Native.Get<TMP_Text>(ui,"airbaseName");
            var button=Native.Get<Button>(ui,"selectAircraftButton");
            var panel=Native.Get<GameObject>(ui,"selectAirbasePanel");
            oldName=label.text;oldButton=button.gameObject.activeSelf;oldPanel=panel.activeSelf;
            selected=ship;
            mapName="AC-91 Palisade  #"+ship.plane.NetId;
            label.text=mapName;button.gameObject.SetActive(true);panel.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)panel.transform);
        }
        internal static void ReleaseMap()
        {
            selected=null;
            if(mapName==null)return;
            string name=mapName;mapName=null;
            var ui=GameplayUI.i;
            if(!ui)return;
            var label=Native.Get<TMP_Text>(ui,"airbaseName");
            if(!label||label.text!=name)return;
            label.text=oldName;
            Native.Get<Button>(ui,"selectAircraftButton").gameObject.SetActive(oldButton);
            var panel=Native.Get<GameObject>(ui,"selectAirbasePanel");
            if(panel.activeSelf)panel.SetActive(oldPanel);
        }
        static bool Select()
        {
            if(mapName==null)return true;
            if(MapLaunch.MapInput()&&DynamicMap.mapMaximized&&Operations.Local(out var p)&&
                selected&&AtCursor(p)==selected)Operations.Action(()=>Show(selected,p));
            return false;
        }
        internal static void Show(Palisade ship,Player p)
        {
            if(Open||!Friendly(ship,p)||DeckLink.MapBooking||Operations.pending!=null||
                !MapLaunch.MapInput()||!DynamicMap.mapMaximized)return;
            var session=new Session(ship,p);
            if(session.seats.Count==0){GameplayUI.i.GameMessage("AC-91   No accessible aircraft");return;}
            var stand=Operations.Fields(p.HQ).FirstOrDefault(CanPreview);
            var prefab=Native.Get<GameObject>(GameplayUI.i,"aircraftSelectionMenu");
            if(!stand||!prefab)
            {
                // Custom missions can omit every preview stage. Reuse the
                // per-bay editor in that case, with a separate Fly confirmation.
                Operations.selected=ship;
                if(!Operations.Visible)Operations.Toggle();
                return;
            }
            ReleaseMap();
            session.menu=U.Instantiate(prefab,GameplayUI.i.gameplayCanvas.transform).GetComponent<AircraftSelectionMenu>();
            current=session;
            try
            {
                session.inventory=Native.Get<AircraftInventoryMenu>(session.menu,"aircraftInventoryMenu");
                session.selector=Native.Get<LoadoutSelector>(session.menu,"loadoutSelector");
                session.menu.Initialize(p,stand);
                if(!session.preview)
                {
                    session.menu.ReturnToMap();
                    GameplayUI.i.GameMessage("AC-91   Preview unavailable. Use Operations for this flight.");
                    return;
                }
                session.Configure();
            }
            catch
            {
                if(session.menu&&Native.Get<Airbase>(session.menu,"airbase"))session.menu.ReturnToMap();
                else if(session.menu)U.Destroy(session.menu.gameObject);
                throw;
            }
        }
        static bool CanPreview(Airbase b)
        {
            var t=b.aircraftSelectionTransform;
            return t&&b.GetAvailableAircraft().Count>0&&Physics.Linecast(t.position+Vector3.up*5,t.position-Vector3.up*100,
                (int)PhysicsLayers.StaticsMask|(int)PhysicsLayers.ShipsMask);
        }
        static bool Active(AircraftSelectionMenu m)=>current!=null&&ReferenceEquals(m,current.menu);
        static void Close(AircraftSelectionMenu __instance)
        {
            if(Active(__instance))current=null;
        }
        static bool AllowSave(LoadoutSelector __instance)=>current==null||current.selector!=__instance;
        static bool Inventory(AircraftInventoryMenu __instance)
        {
            if(current==null||current.inventory!=__instance)return true;
            current.FilterInventory();
            return false;
        }
        static void OnboardCount(AircraftSelectionButton __instance,AircraftInventoryMenu ___inventoryMenu,
            Text ___ownedValue,Text ___supplyValue,ShowHoverText ___buttonHoverText)
        {
            if(current==null||!___inventoryMenu||___inventoryMenu!=current.inventory)return;
            var d=__instance.definition;
            int n=current.seats.Count(s=>s.type==d&&s.Valid);
            ___ownedValue.enabled=false;
            ___supplyValue.enabled=true;
            ___supplyValue.text=n.ToString();
            ___buttonHoverText.SetText(d.code+"    /    Rank "+d.aircraftParameters.rankRequired+
                "\n"+n+" accessible aboard AC-91\nAircraft issued from deck. Allocation covers stores.");
        }
        static bool Previous(AircraftSelectionMenu __instance)=>ChangeLane(__instance,-1);
        static bool Next(AircraftSelectionMenu __instance)=>ChangeLane(__instance,1);
        static bool ChangeLane(AircraftSelectionMenu menu,int delta)
        {
            if(!Active(menu))return true;
            current.Cycle(delta);
            return false;
        }
        static void BeforePreview(AircraftSelectionMenu __instance,ref List<AircraftDefinition> ___aircraftSelection,ref int ___selectionIndex)
        {
            if(!Active(__instance)||current.initialized)return;
            current.initialized=true;
            ___aircraftSelection=current.seats.Select(s=>s.type).Distinct().ToList();
            ___selectionIndex=0;
        }
        static void AfterPreview(AircraftSelectionMenu __instance,Aircraft ___previewAircraft)
        {
            if(!Active(__instance)||!___previewAircraft)return;
            current.Seed(___previewAircraft);
        }
        static void Update(AircraftSelectionMenu __instance)
        {
            if(Active(__instance)&&current.configured)current.Status();
        }
        static bool Fly(AircraftSelectionMenu __instance)
        {
            if(!Active(__instance))return true;
            if(current.configured)Operations.Action(current.Dispatch);
            return false;
        }

        sealed class Seat
        {
            internal readonly Bay bay;
            internal readonly AircraftDefinition type;
            internal readonly int index,revision;
            internal Seat(Bay b,int i){bay=b;index=i;revision=b.revision;type=Wing.Type(b.manifest[i].kind);}
            internal bool Valid=>bay.ship&&bay.carrier&&bay.revision==revision&&bay.Loaded(index)&&
                Wing.Type(bay.manifest[index].kind)==type&&!bay.Damaged&&!bay.Busy&&bay.Gate(index,out _);
            internal string Label=>bay.label.ToUpperInvariant()+"  "+(index+1).ToString("00");
        }
        sealed class Session
        {
            readonly Palisade ship;
            readonly Player pilot;
            internal readonly List<Seat> seats=new List<Seat>();
            internal AircraftSelectionMenu menu;
            internal AircraftInventoryMenu inventory;
            internal LoadoutSelector selector;
            internal Aircraft preview;
            internal bool initialized,configured;
            Seat seat;
            Button fly;
            TMP_Text label,flyText;
            float refresh;
            internal Session(Palisade ship,Player p)
            {
                this.ship=ship;pilot=p;
                foreach(var bay in ship.bays)
                {
                    if(bay==null||bay.Busy||bay.Damaged)continue;
                    for(int i=0;i<bay.capacity;i++)
                    {
                        if(!bay.Loaded(i)||!bay.Gate(i,out _))continue;
                        var s=new Seat(bay,i);
                        if(s.type&&Wing.Permitted(s.type,p.HQ))seats.Add(s);
                    }
                }
            }
            internal void FilterInventory()
            {
                // Keep native model icons, selection and controller arrows. No
                // purchases or faction requisition queue on a carrier sortie.
                var buttons=Native.Get<List<AircraftSelectionButton>>(inventory,"listAircraftButtons");
                for(int i=buttons.Count-1;i>=0;i--)
                {
                    var b=buttons[i];
                    if(!b)continue;
                    if(!seats.Any(s=>s.type==b.definition))
                    {
                        b.gameObject.SetActive(false);buttons.RemoveAt(i);continue;
                    }
                    b.Setup(false,true);b.SetActive(menu.GetSelectedType()==b.definition);
                }
                foreach(string id in new[]{"buyButton","sellButton","requestButton"})
                    Native.Get<Button>(inventory,id).gameObject.SetActive(false);
            }
            internal void Configure()
            {
                fly=Native.Get<Button>(menu,"flyButton");
                flyText=fly.GetComponentInChildren<TMP_Text>(true);
                if(flyText)
                {
                    flyText.fontSizeMax=Mathf.Max(12,flyText.fontSize);
                    flyText.fontSizeMin=10;
                    flyText.enableAutoSizing=true;
                    flyText.textWrappingMode=TextWrappingModes.NoWrap;
                    flyText.text="REQUISITION";
                }
                label=Native.Get<TMP_Text>(menu,"airbaseName");
                if(!inventory.buttonsContainer.gameObject.activeSelf)inventory.ToggleAircraftButtons();
                configured=true;Status();
            }
            internal void Seed(Aircraft plane)
            {
                preview=plane;
                if(seat==null||seat.type!=plane.definition)seat=seats.FirstOrDefault(x=>x.type==plane.definition);
                if(seat==null||!seat.Valid)return;
                var entry=seat.bay.manifest[seat.index];
                var kit=new Sortie(seat.type,pilot.HQ,entry.kit,entry.custom);
                var fuel=Native.Get<Slider>(selector,"fuelLevel");
                fuel.minValue=Mathf.Max(fuel.minValue,Presets.MinFuel*.01f);
                // The deck protocol issues the default livery.
                var livery=Native.Get<TMP_Dropdown>(selector,"liveryDropdown");
                if(livery)livery.interactable=false;
                if(PresetSelectors.Set(selector,fuel,kit))
                {
                    fuel.SetValueWithoutNotify(kit.fuel);
                    selector.UpdateWeapons(true);selector.ChangeFuelLevel();
                }
                refresh=0;
            }
            internal void Cycle(int delta)
            {
                int n=seats.IndexOf(seat);
                for(int j=1;j<seats.Count;j++)
                {
                    var s=seats[(n+delta*j+seats.Count)%seats.Count];
                    if(!s.Valid)continue;
                    seat=s;
                    if(menu.GetSelectedType()==seat.type)Seed(preview);
                    else inventory.SetSelectedType(seat.type);
                    return;
                }
            }
            string Check(out PresetSpec spec)
            {
                spec=null;
                if(!Friendly(ship,pilot)||!preview||seat==null||!seat.Valid||seat.type!=menu.GetSelectedType())return "Berth unavailable";
                if(Operations.pending!=null||DeckLink.MapBooking)return "Request pending";
                var why=seat.bay.Ready(seat.index);
                if(why!=null)return why;
                var loadout=selector.GenerateLoadoutFromDropdowns();
                why=Presets.Vet(seat.type,pilot.HQ,loadout);
                if(why!=null)return why;
                spec=Presets.FromLoadout(seat.type,loadout,Native.Get<Slider>(selector,"fuelLevel").value);
                var kit=new Sortie(seat.type,pilot.HQ,Presets.Custom,spec);
                why=kit.Denied(pilot,pilot.HQ);
                return why??(ship.AvailableFuel<15000+kit.dispatchFuel?"Carrier fuel reserve":null);
            }
            string blocked;
            internal void Status()
            {
                if(!Friendly(ship,pilot)){menu.ReturnToMap();configured=false;return;}
                if(Time.unscaledTime>=refresh)
                {
                    // Give the pilot time to outfit the selected berth while
                    // allowing automatic sorties from the other lift.
                    if(seat!=null&&seat.Valid&&seat.bay.carrier.IsServer)
                        seat.bay.yieldUntil=Mathf.Max(seat.bay.yieldUntil,Time.time+1);
                    blocked=Check(out _);refresh=Time.unscaledTime+.15f;
                    label.text="AC-91  /  "+(blocked??seat.Label);
                }
                fly.interactable=blocked==null&&!DeckLink.MapBooking;
                Native.Get<GameObject>(menu,"insufficientFunds").SetActive(false);
                Native.Get<GameObject>(menu,"warheadsAtAirbasePanel").SetActive(false);
            }
            internal void Dispatch()
            {
                var reason=Check(out var fit);
                if(reason!=null){GameplayUI.i.GameMessage(reason);refresh=0;return;}
                Operations.Reserve(seat.bay,pilot,Presets.Custom,fit,seat.index);
                if(Operations.pending!=null)configured=false;
            }
        }
    }
}
