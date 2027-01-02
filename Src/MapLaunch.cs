using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;
using NuclearOption.Networking;
using NuclearOption.UIStyleSystem;
using static UnityEngine.Mathf;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    // A map drag can start on a launch label. Never turn panning into a purchase,
    // even if the pointer returns to the original button before mouse-up.
    public sealed class LaunchLabel:Button,IBeginDragHandler,IDragHandler
    {
        bool moved;
        internal int revision;
        int pressed;
        public override void OnPointerDown(PointerEventData e){moved=false;pressed=revision;base.OnPointerDown(e);}
        public void OnBeginDrag(PointerEventData e){moved=true;}
        public void OnDrag(PointerEventData e){}
        public override void OnPointerClick(PointerEventData e)
        {
            if(!moved&&e.clickCount<=1&&pressed==revision&&!e.dragging&&(e.pressPosition-e.position).sqrMagnitude<100)base.OnPointerClick(e);
        }
    }

    internal static partial class DeckLink
    {
        internal static bool MapBooking
        {
            get
            {
                if(!Client)return false;
                if(waiting.unit!=0)return true;
                foreach(var r in pending.Values)
                    if(r.order==Order.Seat||r.order==Order.Patrol||r.order==Order.Fly)return true;
                return false;
            }
        }
    }

    // Direct launches stay on the existing map. The optional draft is scoped to the selected field.
    internal static partial class MapLaunch
    {
        internal const float Width=202,PatrolWidth=216,Height=28;
        internal static Marker patrol;
        static readonly List<Marker> markers=new List<Marker>();
        static readonly List<Rect> used=new List<Rect>();
        static readonly List<Rect> contacts=new List<Rect>();
        static Vector2 origin;
        static float scanAt,zoom;
        static RectTransform surface;
        static TMP_FontAsset font;
        static DynamicMap map;
        static FactionHQ faction;
        static Color friendly;
        const CursorFlags Blocked=CursorFlags.Chat|CursorFlags.SelectionMenu|CursorFlags.Loading|CursorFlags.GameMenu|CursorFlags.Dialogue;
        static RectTransform RectOf(Transform parent,string name)
        {
            var o=new GameObject(name,typeof(RectTransform)){layer=parent.gameObject.layer};
            var rect=(RectTransform)o.transform;
            rect.SetParent(parent,false);
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(.5f,.5f);
            return rect;
        }
        static Image Graphic(RectTransform r,Color color)
        {
            var i=r.gameObject.AddComponent<Image>();i.color=color;i.raycastTarget=false;return i;
        }
        static TextMeshProUGUI Label(Transform holder,string name,float x,float width,TextAlignmentOptions alignment)
        {
            var r=RectOf(holder,name);
            r.anchoredPosition=Vector2.right*x;r.sizeDelta=new Vector2(width,Height);
            var t=r.gameObject.AddComponent<TextMeshProUGUI>();t.font=font;t.raycastTarget=false;
            t.richText=false;t.textWrappingMode=TextWrappingModes.NoWrap;
            t.enableAutoSizing=true;t.fontSizeMin=10;t.fontSizeMax=15;
            t.overflowMode=TextOverflowModes.Ellipsis;t.alignment=alignment;
            return t;
        }
        static LaunchLabel ButtonOn(RectTransform rect)
        {
            var bg=Graphic(rect,Color.white);bg.raycastTarget=true;
            var button=rect.gameObject.AddComponent<LaunchLabel>();button.targetGraphic=bg;
            button.navigation=new Navigation{mode=Navigation.Mode.None};
            var c=button.colors;
            c.normalColor=new Color(.025f,.075f,.105f,.94f);
            c.highlightedColor=new Color(.10f,.29f,.42f,1);
            c.pressedColor=new Color(.15f,.4f,.57f,1);
            c.selectedColor=c.normalColor;c.disabledColor=new Color(.065f,.08f,.09f,.95f);
            c.fadeDuration=.065f;button.colors=c;
            return button;
        }
        internal sealed class Row
        {
            internal readonly RectTransform rect;
            internal readonly LaunchLabel button;
            internal readonly TextMeshProUGUI name,price;
            internal Bay bay;
            internal float amount;
            AircraftDefinition type;
            Airbase field;
            int port,starboard,offeredSeat=-1,offeredRevision=-1;
            MapFit order;
            bool paired;
            readonly Image image,strip;
            internal Row(RectTransform parent,int side)
            {
                float width=side<0?PatrolWidth:Width;
                rect=RectOf(parent,side<0?"Request patrol":side==0?"Port":"Starboard");
                rect.sizeDelta=new Vector2(width,Height);
                button=ButtonOn(rect);
                var r=RectOf(rect,"Faction");r.sizeDelta=new Vector2(3,Height);
                r.anchoredPosition=Vector2.left*(width-3)*.5f;strip=Graphic(r,friendly);
                r=RectOf(rect,"Aircraft");r.sizeDelta=Vector2.one*19;r.anchoredPosition=Vector2.left*(width*.5f-17);
                image=Graphic(r,friendly);image.preserveAspect=true;
                float dollars=side<0?64:88;
                float label=width-40-dollars;
                name=Label(rect,"Flight",30+(label-width)*.5f,label,TextAlignmentOptions.MidlineLeft);
                price=Label(rect,"Cost",(width-dollars)*.5f-6,dollars,TextAlignmentOptions.MidlineRight);
                button.onClick.AddListener(Select);
            }
            internal void Offer(Marker marker,float cost,int left,int right)
            {
                if(port!=left||starboard!=right||field!=marker.field)button.revision++;
                field=marker.field;order=marker.fit;port=left;starboard=right;
                Show(null,cost,0);
            }
            internal void Show(Bay b,float cost,int index)
            {
                var wanted=b==null?Plugin.Type:b.type;
                int at=b?.Selected??-1,change=b?.revision??-1;
                var other=b==null?null:b.ship.bays[1-b.side];
                bool distinguish=other!=null&&other.type==wanted&&
                    (other.DefaultKit!=b.DefaultKit||!Presets.Same(other.DefaultCustom,b.DefaultCustom));
                if(bay!=b||amount!=cost||type!=wanted||at!=offeredSeat||change!=offeredRevision||paired!=distinguish)
                {
                    bay=b;type=wanted;amount=cost;button.revision++;offeredSeat=at;offeredRevision=change;
                    image.sprite=type.mapIcon;
                    paired=distinguish;
                    name.text=(b==null?"CALL AI ":"FLY ")+type.code+(paired?(b.side==0?"  P":"  S"):"");
                    price.text=b==null?UnitConverter.ValueReading(cost):cost>0?"STORES "+UnitConverter.ValueReading(cost):"REQUISITION";
                }
                strip.color=image.color=friendly;
                name.color=Color.white;price.color=Panel.green;
                rect.anchoredPosition=Vector2.down*(Height+2)*index;
                rect.gameObject.SetActive(true);
            }
            internal void Hide(){type=null;bay=null;field=null;rect.gameObject.SetActive(false);}
            void Call(Player p)
            {
                if(!field||patrol?.fit!=order||Selected()!=field||Airborne(p)||
                   !order.Quote(p,out var kit,out int l,out int r,out var denied)||denied!=null||
                   l!=port||r!=starboard||!Approximately(amount,Plugin.Type.value+kit.cost))return;
                string failure;
                if(DeckLink.Client)
                    failure=DeckLink.Ask(new DeckRequest(Order.Patrol,field.NetId,l,r,order.profile,
                        custom:order.custom,manifest:order.plan));
                else
                {
                    failure=Operations.Deploy(p,field,true,l,r,order.profile,out var ship,
                        custom:order.custom,manifest:order.plan);
                    if(failure==null)Operations.Started(ship,true);
                }
                if(failure==null)Hide();
                else GameplayUI.i.GameMessage(failure);
            }
            void Select()
            {
                if(!MapInput()||!button.isActiveAndEnabled||!button.IsInteractable()||!Available(out var p))return;
                if(field){Operations.Action(()=>Call(p));return;}
                if(bay==null||!bay.ship||!bay.ship.Active||bay.carrier.NetworkHQ!=p.HQ||
                   bay.Ready()!=null||bay.type!=type||bay.Selected!=offeredSeat||bay.revision!=offeredRevision)return;
                // Re-check the displayed price and whether we still own an airframe.
                var kit=new Sortie(bay.type,p.HQ,bay.DefaultKit,bay.DefaultCustom);
                if(kit.Denied(p,p.HQ)!=null||bay.ship.AvailableFuel<15000+kit.dispatchFuel||!Approximately(amount,kit.Quote(p)))return;
                Operations.Action(()=>Operations.Reserve(bay,p,requested:offeredSeat));
            }
        }
        internal sealed class Marker
        {
            internal readonly Palisade ship;
            internal readonly Airbase field;
            internal readonly MapFit fit;
            internal readonly LaunchLabel select;
            readonly float width;
            internal readonly RectTransform root;
            internal readonly Row[] rows;
            readonly RectTransform line,body,caption;
            internal readonly TextMeshProUGUI detail;
            readonly Image lead;
            float next;
            int count;
            internal Marker(Palisade owner,Airbase site=null)
            {
                ship=owner;field=site;width=site?MapFit.Total:Width;
                root=RectOf(surface,site?"AC-91 patrol":"AC-91 "+owner.plane.NetId);
                line=RectOf(root,"Leader");lead=Graphic(line,friendly);
                body=RectOf(root,"Departures");
                rows=site?new[]{new Row(body,-1)}:new[]{new Row(body,0),new Row(body,1)};
                if(site)fit=new MapFit(this,body);
                else
                {
                    var rect=RectOf(body,"Select aircraft");
                    rect.sizeDelta=new Vector2(width,Height);
                    select=ButtonOn(rect);
                    var title=Label(rect,"Carrier",0,width-8,TextAlignmentOptions.Midline);
                    title.text="AC-91   SELECT AIRCRAFT";title.color=Panel.green;
                    select.onClick.AddListener(()=>
                    {
                        if(select&&select.isActiveAndEnabled&&MapInput()&&Available(out var pilot)&&Live(ship,pilot))
                            Operations.Action(()=>CarrierPicker.Show(ship,pilot));
                    });
                }
                // Informational only. The map underneath still receives drags.
                caption=RectOf(body,"Flight conditions");caption.sizeDelta=new Vector2(width,20);
                Graphic(caption,new Color(.025f,.075f,.105f,.94f));
                detail=Label(caption,"Notice",0,width-10,TextAlignmentOptions.Midline);
                detail.fontSizeMax=13;
            }
            internal void Invalidate(){next=0;rows[0].button.revision++;}
            void Explain(string text,bool warning)
            {
                detail.text=text;
                detail.color=warning?Panel.amber:Panel.green;
                caption.anchoredPosition=Vector2.up*(Height*.5f-count*(Height+2)-10);
                caption.gameObject.SetActive(true);
            }
            void Extras(Player p,float cost)
            {
                string type=null;float lowest=float.MaxValue;
                bool loaded=false;
                for(int i=0;i<2;i++)
                {
                    var kit=fit.Guest(i,p.HQ);
                    if(kit==null)continue;
                    loaded=true;
                    var reason=kit.Denied(p,p.HQ);
                    if(reason!=null&&reason!="Insufficient allocation")continue;
                    float quote=kit.Quote(p);
                    if(quote<lowest){lowest=quote;type=kit.type.code;}
                }
                if(!loaded){Explain("NO AIRCRAFT ABOARD",false);return;}
                if(type==null){Explain("HIGHER RANK TO FLY",true);return;}
                bool low=p.Allocation+.0001f<cost+lowest;
                Explain(type+(low?" +":" STORES  +")+UnitConverter.ValueReading(lowest)+(low?"  LOW FUNDS":""),low);
            }
            void Refresh(Player p)
            {
                count=0;caption.gameObject.SetActive(false);
                if(field)
                {
                    if(fit.Quote(p,out var patrolKit,out int l,out int r,out var blocked))
                    {
                        float cost=Plugin.Type.value+patrolKit.cost;
                        rows[0].Offer(this,cost,l,r);
                        count=fit.Show(patrolKit,blocked==null);
                        if(blocked!=null)Explain(blocked=="Insufficient allocation"?"LOW FUNDS FOR PATROL":"EDIT HANGAR  /  WING RESTRICTED",true);
                        else Extras(p,cost);
                    }
                    else rows[0].Hide();
                    return;
                }
                var a=ship.bays[0];var b=ship.bays[1];
                string port=a.Ready(),starboard=b.Ready(),denial=null;
                bool left=port==null,right=starboard==null;
                // Pick the fuller rack when both fly the same standard loadout.
                if(left&&right&&a.type==b.type&&a.DefaultKit==b.DefaultKit&&Presets.Same(a.DefaultCustom,b.DefaultCustom)){left=a.stock>=b.stock;right=!left;}
                for(int i=0;i<2;i++)
                {
                    var r=rows[i];var bay=ship.bays[i];
                    if(i==0?left:right)
                    {
                        var kit=new Sortie(bay.type,p.HQ,bay.DefaultKit,bay.DefaultCustom);
                        denial=kit.Denied(p,p.HQ);
                        if(denial==null&&ship.AvailableFuel<15000+kit.dispatchFuel)denial="Fuel reserve";
                        if(denial==null){r.Show(bay,kit.Quote(p),count++);continue;}
                    }
                    r.Hide();
                }
                // Keep the native picker reachable even when a preset exceeds
                // the pilot's allowance. They may fit less costly stores.
                bool picker=ship.plane.radarAlt>40&&CarrierPicker.HasStock(ship,p);
                select.gameObject.SetActive(picker);
                bool empty=count==0;
                if(picker)((RectTransform)select.transform).anchoredPosition=Vector2.down*(Height+2)*count++;
                if(empty&&ship.plane.radarAlt>40)
                {
                    string reason=denial??(a.Busy||b.Busy?"Lift in use":port??starboard??"Unavailable");
                    if(reason=="Insufficient allocation")reason="Low funds";
                    else if(reason=="No aircraft aboard")reason="Empty";
                    else if(reason=="Higher rank required")reason="Rank required";
                    Explain("AC-91  "+reason.ToUpperInvariant(),true);
                }
            }
            internal void Draw(Player p,Rect visible,Rect area)
            {
                if(Time.unscaledTime>=next)
                {
                    Refresh(p);next=Time.unscaledTime+.25f;
                }
                if(count==0&&!caption.gameObject.activeSelf){root.gameObject.SetActive(false);return;}
                var at=Position(field?field.center:ship.transform);
                // The icon may sit at the last pixel of the map. Only the
                // buttons need the inner margin. Keep them legible at 720p.
                if(!visible.Contains(at)){root.gameObject.SetActive(false);return;}
                float scale=Clamp(.84f/Max(.001f,surface.lossyScale.x),1f,1.35f);
                float height=count*(Height+2)-2+(caption.gameObject.activeSelf?22:0);
                scale=Min(scale,Min(area.width/width,area.height/height));
                if(scale<=0||!Place(at,area,width*scale,height*scale,field,out var box)){root.gameObject.SetActive(false);return;}
                root.gameObject.SetActive(true);
                root.anchoredPosition=at;
                body.localScale=Vector3.one*scale;
                body.anchoredPosition=box.center-at+Vector2.up*(height-Height)*scale*.5f;
                var end=new Vector2(Clamp(at.x,box.xMin,box.xMax),Clamp(at.y,box.yMin,box.yMax))-at;
                var start=end.normalized*(field?25:13);
                line.anchoredPosition=(start+end)*.5f;
                line.localRotation=Quaternion.Euler(0,0,Atan2(end.y,end.x)*Rad2Deg);
                line.sizeDelta=new Vector2((end-start).magnitude,1.5f);
                lead.color=friendly;
                used.Add(box);
            }
        }
        // Keep the map's own transform, zoom, UI scaling and clipping. The
        // leader and text cannot consume clicks. Only the launch rows can.
        static Vector2 Position(Transform tr)
        {
            var v=tr.position.ToGlobalPosition().AsVector3()*map.mapDisplayFactor;
            return surface.InverseTransformPoint(map.mapImage.transform.TransformPoint(new Vector3(v.x,v.z,0)));
        }
        // Reserve space for selectable icons using their displayed map positions.
        // Store relative to map origin so panning doesn't need a full rescan.
        static void ScanContacts()
        {
            var image=map.mapImage.transform;
            origin=surface.InverseTransformPoint(image.position);
            if(zoom==image.localScale.x&&Time.unscaledTime<scanAt)return;
            scanAt=Time.unscaledTime+.12f;zoom=image.localScale.x;
            contacts.Clear();
            float factor=.5f/Max(.001f,surface.lossyScale.x);
            foreach(var icon in map.mapIcons)
            {
                if(!icon||!icon.iconImage||!icon.iconImage.raycastTarget||!icon.iconImage.isActiveAndEnabled)continue;
                var r=icon.iconImage.rectTransform;
                var pos=(Vector2)surface.InverseTransformPoint(r.position)-origin;
                float size=Clamp(factor*r.rect.size.magnitude*r.lossyScale.x,6,26);
                contacts.Add(new Rect(pos-Vector2.one*size,Vector2.one*(2*size)));
            }
        }
        static bool Place(Vector2 at,Rect area,float width,float height,bool selectedField,out Rect box)
        {
            ScanContacts();
            // Try the flanks and nearby rows first. A crowded field on a
            // small map can have room only along one of the four edges.
            for(int i=0;i<54;i++)
            {
                int step=i<2?0:(i-2)/6+1;
                int slot=(i-2)%6;
                float x,y;
                if(i>=38)
                {
                    float t=(i-38)%4*.25f;
                    int edge=(i-38)/4;
                    x=Lerp(area.xMin,area.xMax-width,edge==0?t:edge==1?1:edge==2?1-t:0);
                    y=Lerp(area.yMin,area.yMax-height,edge==0?0:edge==1?t:edge==2?1:1-t);
                }
                else if(i>=2&&slot<2)
                {
                    x=Clamp(at.x-width*.5f,area.xMin,area.xMax-width);
                    float offset=37+(step-1)*(height+7);
                    y=slot==0?at.y+offset:at.y-offset-height;
                    if(y<area.yMin||y+height>area.yMax)continue;
                }
                else
                {
                    // The selected field's native speed and heading appear on its right.
                    x=((i&1)==0)!=selectedField?at.x+37:at.x-37-width;
                    if(x<area.xMin||x+width>area.xMax)continue;
                    y=Clamp(at.y-height*.5f+(slot<4?1:-1)*step*(height+7),area.yMin,area.yMax-height);
                }
                box=new Rect(x,y,width,height);
                var padded=new Rect(x-3,y-3,width+6,height+6);
                bool hit=false;
                foreach(var other in used)if(other.Overlaps(padded)){hit=true;break;}
                if(hit)continue;
                padded.position-=origin;
                foreach(var other in contacts)if(other.Overlaps(padded)){hit=true;break;}
                if(!hit)return true;
            }
            box=default;return false;
        }
        static Airbase Selected()
        {
            var control=Native.Get<Button>(GameplayUI.i,"selectAircraftButton");
            if(!control||!control.isActiveAndEnabled||!control.IsInteractable())return null;
            var field=Native.Get<Airbase>(GameplayUI.i,"homeAirbase");
            if(!Operations.LandField(field)||!field.center)return null;
            // RefreshAirbases rebuilds the icon objects when a base is added
            // or captured. The selected list can still hold the old managed
            // icon until deselection. Its airbase reference stays valid.
            if(!Operations.Local(out var pilot)||pilot.HQ!=field.CurrentHQ)return null;
            foreach(var icon in DynamicMap.i.selectedIcons)
                if(icon is AirbaseMapIcon home&&home.airbase==field)return field;
            return null;
        }
        static bool Airborne(Player p)
        {
            foreach(var ship in Palisade.Fleet)
                if(ship&&ship.Active&&ship.plane.NetworkHQ==p.HQ&&ship.plane.radarAlt>40)return true;
            return false;
        }
        static bool Available(out Player p)
        {
            p=null;
            return DynamicMap.mapMaximized&&DynamicMap.i&&DynamicMap.i.mapBackground&&DynamicMap.i.mapBackground.isActiveAndEnabled&&
                MapOptions.i&&MapOptions.i.showAirbaseIcon&&!GameplayUI.UIHidden&&!GameplayUI.GameIsPaused&&
                !Operations.Visible&&Operations.pending==null&&!CursorManager.GetFlag(Blocked)&&DeckLink.CanRequest&&!DeckLink.MapBooking&&
                Operations.Local(out p)&&p.HQ==DynamicMap.i.HQ&&!p.Aircraft&&!p.AircraftSpawnPending;
        }
        static bool Live(Palisade ship,Player p)
            =>ship&&ship.Active&&ship.plane.NetworkHQ==p.HQ&&ship.bays[0]!=null&&ship.bays[1]!=null&&
                (!DeckLink.Client||ship.linked);
        internal static void Reset()
        {
            CarrierPicker.ReleaseMap();
            EndEdit();
            if(surface){surface.gameObject.SetActive(false);U.Destroy(surface.gameObject);}
            surface=null;font=null;map=null;faction=null;patrol=null;markers.Clear();used.Clear();contacts.Clear();scanAt=0;
        }
        internal static void Tick()
        {
            if(editing!=null&&!ManifestPanel.Visible)EndEdit();
            if(!Available(out var p))
            {
                if(map||patrol!=null||markers.Count>0)Reset();
                return;
            }
            var home=Airborne(p)?null:Selected();
            if(!home&&Palisade.Fleet.Count==0){if(map)Reset();return;}
            if(map!=DynamicMap.i||p.HQ!=faction||!surface)
            {
                Reset();
                map=DynamicMap.i;faction=p.HQ;
                surface=RectOf(map.mapBackground.rectTransform,"AC-91 / Map launches");
                surface.anchorMin=Vector2.zero;surface.anchorMax=Vector2.one;
                surface.offsetMin=surface.offsetMax=Vector2.zero;
                font=Native.Get<TMP_Text>(GameplayUI.i,"airbaseName").font;
            }
            for(int i=markers.Count-1;i>=0;i--)
                if(!Live(markers[i].ship,p))
                {
                    var old=markers[i].root;
                    if(old){old.gameObject.SetActive(false);U.Destroy(old.gameObject);}
                    markers.RemoveAt(i);
                }
            CarrierPicker.SelectMap(p);
            used.Clear();
            friendly=ThemeManager.Active.ColorTheme.MapIconFriendly;
            foreach(var ship in Palisade.Fleet)
            {
                if(!Live(ship,p))continue;
                if(ship.bays[0].pilot==p||ship.bays[1].pilot==p){Reset();return;}
                if(Find(ship)==null)markers.Add(new Marker(ship));
                var where=Position(ship.transform);
                used.Add(new Rect(where-Vector2.one*18,Vector2.one*36));
            }
            if(patrol!=null&&(!home||home!=patrol.field))
            {
                EndEdit();
                if(patrol.root){patrol.root.gameObject.SetActive(false);U.Destroy(patrol.root.gameObject);}
                patrol=null;
            }
            if(home&&patrol==null)patrol=new Marker(null,home);
            if(markers.Count==0&&patrol==null)return;
            foreach(var b in p.HQ.GetAirbases())
                if(b&&b.center)used.Add(new Rect(Position(b.center)-Vector2.one*26,Vector2.one*52));
            // Clip the native overlay to the actual viewport as well as the
            // map mask. A large UI setting can push the mask off screen.
            var visible=surface.rect;
            var bounds=Screen.safeArea;
            if(bounds.width>0&&bounds.height>0)
            {
                visible.min=Vector2.Max(visible.min,surface.InverseTransformPoint(bounds.min));
                visible.max=Vector2.Min(visible.max,surface.InverseTransformPoint(bounds.max));
            }
            var area=visible;
            area.xMin+=11;area.xMax-=11;area.yMin+=11;area.yMax-=11;
            patrol?.Draw(p,visible,area);
            foreach(var marker in markers)marker.Draw(p,visible,area);
        }
        internal static Marker Find(Palisade ship)
        {
            foreach(var marker in markers)if(marker.ship==ship)return marker;
            return null;
        }
    }
}
