using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    // One planning buffer belongs to one local airbase preview. It never becomes
    // a pilot preference, an inventory item or a remote spawn request.
    internal static class RunwayManifest
    {
        static AircraftSelectionMenu menu;
        static Player pilot;
        static Airbase field;
        static FactionHQ faction;
        static Aircraft preview;
        static RectTransform anchor,frame;
        static TMP_Text label;
        static object session;
        static int loaded;
        static bool swallowPause,armed;
        internal static Button Entry {get;private set;}
        internal static WingPlan Plan {get;private set;}

        internal static void Install(Harmony h)
        {
            void Hook(string method,string before=null,string after=null)
                =>h.Patch(AccessTools.Method(typeof(AircraftSelectionMenu),method),
                    prefix:before==null?null:new HarmonyMethod(typeof(RunwayManifest),before),
                    postfix:after==null?null:new HarmonyMethod(typeof(RunwayManifest),after));
            Hook("SpawnPreview",after:nameof(Preview));
            Hook("DestroyPreviewAircraft",nameof(Leave));
            Hook("OnDestroy",nameof(Leave));
            Hook("Update",nameof(Update));
            Hook("FlyAircraftAsync",nameof(Fly),nameof(FlyStarted));
        }

        static bool Local(Airbase b,Player p)=>GameManager.gameState==GameState.SinglePlayer&&
            b&&b.IsServer&&!b.disabled&&b.CurrentHQ&&p&&p.IsServer&&p.IsLocalPlayer&&p.HQ==b.CurrentHQ&&
            Operations.Local(out var local)&&local==p;

        static bool Current()=>menu&&menu.isActiveAndEnabled&&Entry&&Local(field,pilot)&&
            faction==field.CurrentHQ&&!pilot.Aircraft&&Plugin.IsOurs(preview)&&!preview.networked&&
            menu.GetSelectedType()==Plugin.Type&&Native.Get<Aircraft>(menu,"previewAircraft")==preview&&
            Native.Get<Airbase>(menu,"airbase")==field;

        static void Preview(AircraftSelectionMenu __instance,Player ___localPlayer,Airbase ___airbase,
            Aircraft ___previewAircraft,LoadoutSelector ___loadoutSelector,Button ___flyButton)
        {
            if(!Plugin.IsOurs(___previewAircraft)||!Local(___airbase,___localPlayer))return;
            Close();
            var livery=Native.Get<TMP_Dropdown>(___loadoutSelector,"liveryDropdown");
            if(!livery||!___flyButton)return;
            menu=__instance;field=___airbase;pilot=___localPlayer;faction=pilot.HQ;preview=___previewAircraft;
            anchor=(RectTransform)livery.transform;

            // Align with the existing livery column. Keep the space above Back
            // available for the native weapon picture and its hover readouts.
            var go=new GameObject("AC-91 / Hangar",typeof(RectTransform)){layer=anchor.gameObject.layer};
            frame=(RectTransform)go.transform;
            frame.SetParent(menu.transform,false);
            go.AddComponent<LayoutElement>().ignoreLayout=true;
            var fill=go.AddComponent<Image>();fill.color=new Color(.085f,.21f,.19f,.96f);
            if(___flyButton.image){fill.sprite=___flyButton.image.sprite;fill.type=___flyButton.image.type;}
            var button=Entry=go.AddComponent<Button>();
            button.targetGraphic=fill;button.navigation=new Navigation{mode=Navigation.Mode.None};
            button.onClick.AddListener(()=>Open(button));
            var text=new GameObject("Caption",typeof(RectTransform)){layer=go.layer};
            var r=(RectTransform)text.transform;r.SetParent(frame,false);
            r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;
            r.offsetMin=new Vector2(5,1);r.offsetMax=new Vector2(-5,-1);
            label=text.AddComponent<TextMeshProUGUI>();
            var sample=___flyButton.GetComponentInChildren<TMP_Text>(true);
            label.font=sample?sample.font:livery.captionText.font;
            label.fontSizeMax=sample?sample.fontSize:18;label.fontSizeMin=11;
            label.enableAutoSizing=true;label.alignment=TextAlignmentOptions.Center;
            label.textWrappingMode=TextWrappingModes.NoWrap;label.raycastTarget=false;
            label.overflowMode=TextOverflowModes.Ellipsis;
            Refresh();Position();
        }

        static void Position()
        {
            var parent=frame.parent;
            var box=anchor.rect;
            var a=parent.InverseTransformPoint(anchor.TransformPoint(box.min));
            var b=parent.InverseTransformPoint(anchor.TransformPoint(box.max));
            var size=b-a;
            if(!Mathf.Approximately(frame.sizeDelta.x,size.x))Caption(size.x);
            frame.sizeDelta=new Vector2(size.x,size.y);
            frame.localPosition=(a+b)*.5f+Vector3.up*(2.2f*size.y);
        }
        static void Refresh()
        {
            var wing=Plan??DefaultPlan();
            loaded=wing.port.Count(x=>!x.empty)+wing.starboard.Count(x=>!x.empty);
            Caption(frame.sizeDelta.x);
        }
        static void Caption(float width)
        {
            label.text=width<152?"HANGAR  "+loaded:"HANGAR   "+loaded+" ABOARD";
        }
        static WingPlan DefaultPlan()
        {
            BerthSpec[] DefaultLane(int kind)
            {
                if(Wing.Permitted(Wing.Type(kind),faction))return Berths.Full(kind);
                for(int i=0;i<Wing.Types.Length;i++)
                    if(Wing.Permitted(Wing.Type(i),faction))return Berths.Full(i);
                return Array.Empty<BerthSpec>();
            }
            return new WingPlan{port=DefaultLane(Plugin.Port.Value),starboard=DefaultLane(Plugin.Starboard.Value)};
        }
        static bool Valid(WingPlan w)=>w!=null&&Berths.Valid(w.port,faction)&&Berths.Valid(w.starboard,faction);

        static void Open(Button sender)
        {
            if(sender!=Entry||!Current()||session!=null||pilot.AircraftSpawnPending||
                Operations.Visible||ManifestPanel.Visible)return;
            if(EventSystem.current)EventSystem.current.SetSelectedGameObject(null);
            var token=session=new object();
            try
            {
                var selector=Native.Get<LoadoutSelector>(menu,"loadoutSelector");
                var equipment=PresetSelectors.Read(selector.GenerateLoadoutFromDropdowns(),Native.Get<Slider>(selector,"fuelLevel").value);
                ManifestPanel.OpenPlan(frame,Plan??DefaultPlan(),faction,equipment,
                    (value,fit)=>Finish(token,value,fit),()=>Finish(token,null));
            }
            catch(Exception e)
            {
                session=null;ManifestPanel.Close();Plugin.Fault(e);
            }
        }
        static void Finish(object token,string value,PresetSpec equipment=null)
        {
            if(session!=token)return;
            session=null;swallowPause=true;
            if(!Current())return;
            if(value!=null)
            {
                var changed=Manifest.Decode(value);
                if(Valid(changed))
                {
                    if(equipment==null||ApplyKit(equipment)){Plan=changed;Refresh();}
                    else Operations.Message("AC-91 stores unavailable at this airfield. Hangar unchanged.");
                }
            }
            if(EventSystem.current)EventSystem.current.SetSelectedGameObject(Entry.gameObject);
        }
        static bool ApplyKit(PresetSpec equipment)
        {
            var selector=Native.Get<LoadoutSelector>(menu,"loadoutSelector");
            var fuel=Native.Get<Slider>(selector,"fuelLevel");
            var kit=new Sortie(Plugin.Type,faction,Presets.Custom,equipment);
            if(!PresetSelectors.Set(selector,fuel,kit))return false;
            fuel.SetValueWithoutNotify(kit.fuel);
            selector.UpdateWeapons(true);
            selector.ChangeFuelLevel();
            return true;
        }
        static bool Update(AircraftSelectionMenu __instance)
        {
            if(!ReferenceEquals(__instance,menu))return true;
            if(!Current()||!anchor||field.UnitDestroyed()){Close();return true;}
            if(session!=null&&!ManifestPanel.Visible)session=null;
            Position();
            Entry.interactable=!Operations.Visible&&!pilot.AircraftSpawnPending;
            if(session==null&&!swallowPause)return true;
            if(ManifestPanel.Naming)return false;
            // Console.Tick handles Escape and picker Back. The native menu
            // checks a held pause binding every frame, including on release.
            bool escape=Input.GetKeyDown(KeyCode.Escape);
            bool pause=GameManager.playerInput.GetButton("Pause");
            if(!escape&&!pause){swallowPause=false;return true;}
            if(!swallowPause&&session!=null&&!escape)
            {
                var back=ManifestPanel.Get("back");
                if(back)back.onClick.Invoke();else ManifestPanel.Cancel();
            }
            swallowPause=true;
            return false;
        }
        static bool Fly(AircraftSelectionMenu __instance)
        {
            if(!ReferenceEquals(__instance,menu))return true;
            if(session!=null)return false;
            if(Plan==null)return true;
            if(!Current()||!Valid(Plan))
            {
                Operations.Message("Review the hangar before takeoff");
                return false;
            }
            armed=true;
            return true;
        }
        static void FlyStarted(AircraftSelectionMenu __instance)
        {
            if(ReferenceEquals(__instance,menu)&&armed&&(!pilot||!pilot.AircraftSpawnPending))armed=false;
        }

        internal static void Attach(Airbase b,Player p,Palisade ship)
        {
            if(!armed||b!=field||p!=pilot||!Local(b,p)||faction!=p.HQ||!ship||ship.plane.Player!=p)return;
            armed=false;
            var launch=Plan;
            if(!Valid(launch))return;
            if(ship.bound)Fit(ship,launch);
            else ship.StartCoroutine(AfterBind(ship,p,launch));
        }

        static IEnumerator AfterBind(Palisade ship,Player p,WingPlan launch)
        {
            while(ship&&!ship.bound&&p&&p.Aircraft==ship.plane&&GameManager.gameState==GameState.SinglePlayer)
                yield return null;
            if(ship&&ship.bound&&p&&ship.plane.Player==p&&ship.plane.IsServer&&GameManager.gameState==GameState.SinglePlayer)
                Fit(ship,launch);
        }
        static void Fit(Palisade ship,WingPlan launch)
        {
            // A native inventory transaction has already succeeded. An error
            // in the optional fit must never turn it into a second purchase.
            try{if(Manifest.Apply(ship,launch))return;}
            catch(Exception e){Plugin.Fault(e);}
            Operations.Message("Unable to load requested hangar. Check aircraft aboard.");
        }
        static void Leave(AircraftSelectionMenu __instance)
        {
            if(ReferenceEquals(__instance,menu))Close();
        }
        internal static void Close()
        {
            if(session!=null){session=null;ManifestPanel.Close();}
            if(Entry){Entry.gameObject.SetActive(false);U.Destroy(Entry.gameObject);}
            menu=null;pilot=null;field=null;faction=null;preview=null;anchor=frame=null;
            label=null;Entry=null;Plan=null;loaded=0;armed=swallowPause=false;
        }
    }
}
