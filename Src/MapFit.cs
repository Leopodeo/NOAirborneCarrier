using System;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace AirborneCarrier
{
    internal static partial class MapLaunch
    {
        // The native map reads raw keys and pointer buttons even when a canvas
        // covers it. Freeze input, not map data or rendering, for the editor.
        static MapFit editing;
        static int released=-1;
        internal static void Install(Harmony h)
        {
            CarrierPicker.Install(h);
            h.Patch(AccessTools.Method(typeof(Player),nameof(Player.RecoverAirframeInUse)),
                prefix:new HarmonyMethod(typeof(Sortie),nameof(Sortie.ReturnLoan)));
            void Guard(Type type,string method,string prefix)=>h.Patch(AccessTools.Method(type,method),
                prefix:new HarmonyMethod(typeof(MapLaunch),prefix));
            Guard(typeof(DynamicMap),"MapControls",nameof(MapInput));
            Guard(typeof(ExtraUiInput),"Update",nameof(MapInput));
            Guard(typeof(GameplayUI),nameof(GameplayUI.Update),nameof(AllowShortcuts));
            Guard(typeof(GameplayUI),nameof(GameplayUI.PauseGame),nameof(Pause));
        }
        // NO also polls hotkeys such as slow motion outside the map controls.
        // Leave the EventSystem and the text field active while typing a name.
        static bool AllowShortcuts()=>!ManifestPanel.Naming;
        internal static bool MapInput()=>editing==null&&released!=Time.frameCount&&!ManifestPanel.Visible&&!CarrierPicker.Open;
        static bool Pause()
        {
            if(MapInput())return true;
            // Operations.Tick handles Escape and the operations key already.
            if(ManifestPanel.Naming||Input.GetKeyDown(KeyCode.Escape)||Input.GetKeyDown(Plugin.Toggle.Value))return false;
            if(!GameManager.playerInput.GetButtonDown("Pause"))return true;
            if((editing!=null||Operations.Visible)&&ManifestPanel.Visible)
            {
                var back=ManifestPanel.Get("back");
                if(back)back.onClick.Invoke();else ManifestPanel.Cancel();
            }
            return false;
        }
        static void EndEdit()
        {
            if(editing==null)return;
            editing=null;released=Time.frameCount;
            ManifestPanel.Close();
        }

        // A draft lives only on one selected airfield's offer. It has no side
        // effects on the carrier defaults, advanced console or other requests.
        internal sealed class MapFit
        {
            internal const float EditWidth=54,Total=PatrolWidth+2+EditWidth;
            readonly Marker marker;
            internal readonly LaunchLabel edit,carrier,hangar;
            readonly TMP_Text editName,kitName,wingName;
            internal int profile;
            internal PresetSpec custom;
            internal WingPlan plan;
            bool expanded;
            readonly BerthSpec[] first=new BerthSpec[2];
            internal MapFit(Marker owner,RectTransform body)
            {
                marker=owner;
                LaunchLabel Key(string name,float x,float y,float width,Action<Player> task,out TMP_Text title)
                {
                    var r=RectOf(body,name);
                    r.anchoredPosition=new Vector2(x,y);r.sizeDelta=new Vector2(width,Height);
                    var key=ButtonOn(r);
                    var c=key.colors;c.normalColor=c.selectedColor=new Color(.067f,.153f,.196f,.97f);key.colors=c;
                    title=Label(r,"Action",0,width-6,TextAlignmentOptions.Midline);
                    title.color=Panel.green;
                    key.onClick.AddListener(()=>
                    {
                        if(key&&key.isActiveAndEnabled&&MapInput()&&!ManifestPanel.Visible&&Current(out var p))
                            Operations.Action(()=>
                            {
                                try{task(p);}
                                catch{EndEdit();throw;}
                            });
                    });
                    return key;
                }
                const float half=(Total-2)*.5f,x=(half+2)*.5f;
                edit=Key("Edit patrol",(PatrolWidth+2)*.5f,0,EditWidth,
                    p=>{expanded=!expanded;marker.Invalidate();},out editName);
                carrier=Key("Carrier loadout",-x,-Height-2,half,Loadout,out kitName);
                hangar=Key("Air wing",x,-Height-2,half,Hangar,out wingName);
            }
            bool Current(out Player p)=>Available(out p)&&p.HQ==faction&&patrol==marker&&map==DynamicMap.i&&
                marker.field&&Selected()==marker.field&&marker.field.CurrentHQ==p.HQ&&!Airborne(p);
            bool Commit(Player pilot)
            {
                if(editing!=this)return false;
                EndEdit();
                if(!Current(out var p)||p!=pilot)return false;
                marker.Invalidate();
                return true;
            }
            void Loadout(Player p)
            {
                editing=this;
                ManifestPanel.Loadout(marker.root,Plugin.Type,p.HQ,profile,custom,(index,spec)=>
                {
                    if(!Commit(p))return;
                    profile=index;custom=spec;
                });
            }
            void Hangar(Player p)
            {
                var seed=plan;
                if(seed==null)
                {
                    seed=Manifest.Standard(Left,Right);
                    // The stock AI patrol leaves one recovery berth open by
                    // default. An explicit manifest owns its own vacancies.
                    if(Plugin.ReserveCradle.Value&&seed.starboard.Length>0)seed.starboard[0].empty=true;
                }
                editing=this;
                var equipment=new Sortie(Plugin.Type,p.HQ,profile,custom).spec;
                ManifestPanel.OpenPlan(marker.root,seed,p.HQ,equipment,(json,fit)=>
                {
                    if(!Commit(p))return;
                    var changed=Manifest.Decode(json);
                    if(changed==null)return;
                    plan=changed;
                    if(fit!=null){profile=Presets.Custom;custom=fit;}
                    // Quote the reachable aircraft, including its assigned stores.
                    for(int i=0;i<2;i++)first[i]=Berths.FirstLaunch(plan[i]);
                },EndEdit);
            }
            static int Left=>Mathf.Clamp(Plugin.Port.Value,0,Wing.Types.Length-1);
            static int Right=>Mathf.Clamp(Plugin.Starboard.Value,0,Wing.Types.Length-1);
            internal bool Quote(Player p,out Sortie kit,out int left,out int right,out string reason)
            {
                left=Left;right=Right;
                kit=new Sortie(Plugin.Type,p.HQ,profile,custom);
                reason=Operations.Available(p,marker.field,true,kit);
                if((reason!=null&&reason!="Insufficient allocation")||!Operations.Fields(p.HQ).Contains(marker.field))return false;
                if(plan==null&&(!Wing.Permitted(Wing.Type(left),p.HQ)||!Wing.Permitted(Wing.Type(right),p.HQ)))
                    reason="Wing restricted";
                return true;
            }
            internal int Show(Sortie kit,bool affordable)
            {
                var row=marker.rows[0];
                row.rect.anchoredPosition=Vector2.left*(EditWidth+2)*.5f;
                row.button.interactable=affordable;
                if(!affordable)row.price.color=Panel.amber;
                editName.text=expanded?"DONE":"EDIT";
                carrier.gameObject.SetActive(expanded);hangar.gameObject.SetActive(expanded);
                if(!expanded)return 1;
                int count=plan!=null?plan.port.Count(x=>!x.empty)+plan.starboard.Count(x=>!x.empty):
                    Wing.Count(Wing.Type(Left))+Wing.Count(Wing.Type(Right))-(Plugin.ReserveCradle.Value?1:0);
                kitName.text="AC-91 KIT "+kit.spec.fuel+"% FUEL";
                wingName.text="HANGAR  "+count+" ABOARD";
                return 2;
            }
            internal Sortie Guest(int side,FactionHQ team)
            {
                if(plan==null)
                {
                    if(side==1&&Left==Right)return null;
                    return new Sortie(Wing.Type(side==0?Left:Right),team,0);
                }
                var b=first[side];
                return b==null?null:new Sortie(Wing.Type(b.kind),team,b.kit,b.custom);
            }
        }
    }
}
