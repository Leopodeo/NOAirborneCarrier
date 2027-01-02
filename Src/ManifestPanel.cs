using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using static UnityEngine.Mathf;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    // One edit buffer and one surface, shared by the editor and optional
    // planning tools. A normal launch or recovery never opens this panel.
    internal static partial class ManifestPanel
    {
        static readonly Color bg=new Color(.054f,.082f,.094f,.993f), secondary=new Color(.098f,.14f,.153f);
        static readonly Color text=new Color(.923f,.957f,.94f),faint=new Color(.655f,.74f,.758f);
        static readonly Color dim=new Color(.167f,.223f,.233f),lit=new Color(.18f,.43f,.27f),hot=Panel.green;
        static readonly Color alt=new Color(.115f,.165f,.183f), gold=Panel.amber;
        static readonly Color emptyCell=new Color(.065f,.097f,.106f);
        static GameObject surface;
        static Transform owner;
        static RectTransform sheet;
        static TMP_FontAsset font;
        static readonly Dictionary<string,Button> controls=new Dictionary<string,Button>();
        static readonly List<Cell> pool=new List<Cell>();
        static int used,cursor,side;
        static bool link,linkBanks,compact;
        static WingPlan wing;
        static AircraftDefinition airframe;
        static FactionHQ faction;
        static BerthSpec standalone;
        static Action<string,PresetSpec> save;
        static PresetSpec carrierFit;
        static bool changedFit;
        static string notice;
        static Action<int,PresetSpec> saveRole;
        static Action cancel;
        static int list=-2;
        static int listPage;
        const int W=1100;
        internal static bool Visible=>surface&&surface.activeInHierarchy;
        internal static Button Get(string id)=>controls.TryGetValue(id,out var b)&&b&&b.isActiveAndEnabled&&b.interactable?b:null;
        static BerthSpec Focus=>compact?standalone:cursor<0||cursor>=wing[side].Length?null:wing[side][cursor];
        static AircraftDefinition Definition=>compact?airframe:Focus==null?null:Wing.Type(Focus.kind);
        internal static void Open(Transform parent,string encoded,Action<string> commit,Action abort)
            =>OpenPlan(parent,Manifest.Decode(encoded)??Manifest.Standard(Plugin.Port.Value,Plugin.Starboard.Value),null,commit,abort);
        internal static void OpenPlan(Transform parent,WingPlan plan,FactionHQ team,Action<string> commit,Action abort)
            =>OpenPlan(parent,plan,team,null,(s,_)=>commit?.Invoke(s),abort);
        internal static void OpenPlan(Transform parent,WingPlan plan,FactionHQ team,PresetSpec equipment,
            Action<string,PresetSpec> commit,Action abort)
        {
            Close();
            compact=false;wing=plan.Copy();side=0;cursor=wing.port.Length==0?-1:0;
            carrierFit=equipment?.Clone();
            save=commit;cancel=abort;
            Show(parent,team);
        }
        internal static void Loadout(Transform parent,AircraftDefinition type,FactionHQ team,int profile,PresetSpec spec,Action<int,PresetSpec> commit)
        {
            Close();
            compact=true;airframe=type;saveRole=commit;
            standalone=new BerthSpec{kit=profile,custom=spec?.Clone()};
            Show(parent,team);
        }
        internal static void Close()
        {
            CloseLibrary();
            if(surface){surface.SetActive(false);U.Destroy(surface);}
            surface=null;owner=null;sheet=null;wing=null;standalone=null;airframe=null;faction=null;
            font=null;save=null;cancel=null;saveRole=null;list=-2;listPage=0;
            carrierFit=null;changedFit=false;notice=null;
            controls.Clear();pool.Clear();
        }
        internal static void Cancel()
        {
            var cb=cancel;
            Close();cb?.Invoke();
        }
        static void Accept()
        {
            if(compact)
            {
                var cb=saveRole;var spec=standalone;
                Close();cb?.Invoke(spec.kit,spec.custom?.Clone());return;
            }
            var json=Manifest.Encode(wing);
            if(json==null||Manifest.Decode(json)==null)return;
            var commit=save;var fit=changedFit?carrierFit.Clone():null;
            Close();commit?.Invoke(json,fit);
        }
        static RectTransform Rect(Transform parent,string name)
        {
            var t=new GameObject(name,typeof(RectTransform)){layer=5}.GetComponent<RectTransform>();
            if(parent)t.SetParent(parent,false);
            t.anchorMin=t.anchorMax=t.pivot=new Vector2(0,1);
            return t;
        }
        static void Stretch(RectTransform t)
        {
            t.anchorMin=Vector2.zero;t.anchorMax=Vector2.one;
            t.offsetMin=t.offsetMax=Vector2.zero;
        }
        static void Show(Transform parent,FactionHQ team)
        {
            owner=parent;faction=team;link=true;linkBanks=false;
            var sample=parent?parent.GetComponentInChildren<TMP_Text>(true):null;
            font=sample&&sample.font?sample.font:TMP_Settings.defaultFontAsset;
            if(GameplayUI.i&&GameManager.gameState!=GameState.Editor)
                font=Native.Get<TMP_Text>(GameplayUI.i,"airbaseName").font;
            var root=Rect(null,"AC-91 / "+(compact?"Loadout":"Air wing"));surface=root.gameObject;
            var canvas=surface.AddComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=31550;
            var scaler=surface.AddComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1600,900);
            scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            surface.AddComponent<GraphicRaycaster>();
            var shade=Rect(root,"Modal");Stretch(shade);
            shade.gameObject.AddComponent<Image>().color=new Color(.006f,.013f,.02f,.63f);
            sheet=Rect(root,"Fitting table");
            sheet.anchorMin=sheet.anchorMax=sheet.pivot=new Vector2(.5f,.5f);
            sheet.anchoredPosition=Vector2.zero;
            sheet.gameObject.AddComponent<Image>().color=bg;
            Draw();
        }
        sealed class Cell
        {
            internal RectTransform frame,caption;
            internal Image fill;
            internal BerthGlyph icon;
            internal TextMeshProUGUI label;
            internal Button key;
            internal Action press;
            internal void Run()
            {
                if(press==null||!Visible||!key.interactable)return;
                try
                {
                    var current=surface;
                    notice=null;
                    press();
                    if(GameManager.gameState!=GameState.Editor)Mechanics.MapClick();
                    if(surface&&surface==current)Draw();
                }
                catch(Exception e){Plugin.Fault(e);Cancel();}
            }
        }
        static Cell Node(float x,float y,float width,float height,string title,Color fg,Color fill,int size=17,
            string id=null,Action click=null,TextAlignmentOptions align=TextAlignmentOptions.Center)
        {
            if(used==pool.Count)
            {
                var p=new Cell();
                p.frame=Rect(sheet,"Readout");
                p.fill=p.frame.gameObject.AddComponent<Image>();
                p.key=p.frame.gameObject.AddComponent<Button>();
                p.key.targetGraphic=p.fill;p.key.navigation=new Navigation{mode=Navigation.Mode.None};
                var swatch=p.key.colors;
                swatch.highlightedColor=new Color(1.35f,1.35f,1.3f);
                swatch.pressedColor=new Color(.76f,.9f,.8f);
                swatch.colorMultiplier=1;swatch.fadeDuration=.045f;
                p.key.colors=swatch;
                p.key.onClick.AddListener(p.Run);
                p.caption=Rect(p.frame,"Title");Stretch(p.caption);
                p.label=p.caption.gameObject.AddComponent<TextMeshProUGUI>();
                p.label.font=font;p.label.enableAutoSizing=true;p.label.fontSizeMin=10;
                p.label.textWrappingMode=TextWrappingModes.NoWrap;
                p.label.overflowMode=TextOverflowModes.Ellipsis;
                p.label.richText=false;p.label.raycastTarget=false;
                pool.Add(p);
            }
            var c=pool[used++];
            c.frame.gameObject.SetActive(true);
            c.frame.name=id??"Readout";
            c.frame.anchoredPosition=new Vector2(x,-y);c.frame.sizeDelta=new Vector2(width,height);
            c.fill.raycastTarget=click!=null;
            c.key.enabled=click!=null;c.key.interactable=click!=null;
            c.fill.canvasRenderer.SetColor(Color.white);
            c.press=click;c.fill.color=fill;
            c.caption.offsetMin=new Vector2(4,0);c.caption.offsetMax=new Vector2(-4,0);
            c.label.text=title;c.label.color=fg;c.label.fontSizeMax=size;c.label.alignment=align;
            c.label.enabled=!string.IsNullOrEmpty(title);
            if(c.icon)c.icon.gameObject.SetActive(false);
            if(id!=null)controls[id]=c.key;
            return c;
        }
        static void Icon(Cell c,int kind,float size)
        {
            if(!c.icon)
            {
                var t=Rect(c.frame,"Airframe");
                c.icon=t.gameObject.AddComponent<BerthGlyph>();
                c.icon.raycastTarget=false;
                t.anchorMin=t.anchorMax=t.pivot=new Vector2(.5f,.5f);
            }
            c.icon.gameObject.SetActive(true);
            c.icon.Display(kind,c.label.color);
            var r=c.icon.rectTransform;
            if(Berths.Lanes(kind)==4)
            {
                r.anchoredPosition=new Vector2(13-c.frame.sizeDelta.x*.5f,0);
                r.sizeDelta=new Vector2(19,15);
                c.caption.offsetMin=new Vector2(24,0);
                c.label.fontSizeMax=13;
                return;
            }
            r.anchoredPosition=new Vector2(0,10);
            r.sizeDelta=new Vector2(kind==3?size*1.52f:size,size);
            c.label.alignment=TextAlignmentOptions.Bottom;
            c.caption.offsetMin=new Vector2(4,4);
        }
        static void Label(int x,int y,int w,int h,string t,Color col,int size=17,bool right=false)
            =>Node(x,y,w,h,t,col,Color.clear,size,null,null,right?TextAlignmentOptions.MidlineRight:TextAlignmentOptions.MidlineLeft);
        static void Key(int x,int y,int w,int h,string t,string id,Action a,Color? tone=null,int size=16)
            =>Node(x,y,w,h,t,a!=null?text:faint,a!=null?tone??dim:secondary,size,id,a);
        static void Rule(int y)=>Node(20,y,W-40,1,null,faint,dim);
        static void Draw()
        {
            used=0;controls.Clear();
            if(library!=null){LibraryPage();Finish();return;}
            if(list==-3){AircraftPicker();Finish();return;}
            if(list>=-1){Picker();Finish();return;}
            int y=compact?62:327;
            int rows=Definition?CeilToInt((Definition.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets.Length)*.5f):0;
            int end=Max(y+195,y+112+rows*38);
            int h=end+98;
            sheet.sizeDelta=new Vector2(W,h);
            sheet.localScale=Vector3.one*Min(1,858f/h);
            Node(0,0,W,3,null,text,lit);
            Label(18,9,compact?831:277,40,compact?"LOADOUT    /    "+airframe.unitName:"AC-91    /    AIR WING",hot,24);
            if(compact)Key(856,10,223,37,"MY PRESETS","kit-presets",()=>OpenLibrary(Scope.Kit));
            if(!compact)
            {
                int count=wing.port.Count(x=>!x.empty)+wing.starboard.Count(x=>!x.empty);
                float kg=wing.port.Concat(wing.starboard).Where(x=>!x.empty).Sum(x=>Berths.Dry(x.kind));
                Label(293,10,231,37,count+" aboard     "+(kg*.001f).ToString("F1")+" t dry",text,17);
                if(carrierFit!=null)
                {
                    Label(526,10,169,37,carrierFit.fuel+"% fuel   "+carrierFit.mounts.Count(k=>k!="")+" stations",changedFit?hot:faint,15,true);
                    Key(700,10,184,37,"AC-91 PRESETS","carrier-presets",()=>OpenLibrary(Scope.Carrier));
                }
                Key(889,10,190,37,"WING PRESETS","wing-presets",()=>OpenLibrary(Scope.Wing));
                Lane(0,21);Lane(1,558);
                AddRow();
                Rule(312);
            }
            var entry=Focus;
            var def=Definition;
            string caution=null;
            if(entry!=null&&def)
            {
                if(!compact)
                {
                    Label(20,y,376,34,(side==0?"PORT  ":"STBD  ")+(cursor+1).ToString("00")+"    "+def.unitName,hot,20);
                    Key(398,y,189,33,entry.empty?"LOAD AIRCRAFT":"KEEP EMPTY","spare",()=>entry.empty=!entry.empty,entry.empty?lit:dim);
                    Key(594,y,117,33,"REMOVE","remove",Remove,Panel.reject,15);
                    Key(718,y,274,33,"COPY STORES TO ALL "+def.code,"propagate",()=>CopyRole(entry),dim,15);
                    Key(999,y,80,33,"FILL","fill",Room(side,entry)?()=>Fill(entry):(Action)null);
                    y+=41;
                }
                caution=LoadoutRows(entry,def,y,end);
            }
            else
            {
                Label(23,y+23,1010,38,"Choose an aircraft to add to the "+(side==0?"port":"starboard")+" bay.",text,21);
                Label(23,y+68,1025,36,"Select a berth to set its stores or keep it empty for a recovery.",faint,18);
            }
            Rule(end+22);
            if(changedFit)caution=new Sortie(Plugin.Type,faction,Presets.Custom,carrierFit).error??caution;
            bool ready=compact?caution==null:Berths.Valid(wing.port,faction)&&Berths.Valid(wing.starboard,faction);
            if(changedFit&&caution!=null)ready=false;
            Label(20,end+38,700,34,!ready?caution??"Check the selected loadout and mission restrictions.":notice??AccessHint(),!ready?gold:notice!=null?hot:faint,15);
            Key(752,end+37,149,40,"CANCEL","cancel",Cancel);
            Key(909,end+37,170,40,"APPLY","apply",ready?Accept:(Action)null,lit,18);
            Finish();
        }
        static void Finish()
        {
            for(int i=used;i<pool.Count;i++){pool[i].press=null;pool[i].frame.gameObject.SetActive(false);}
        }
    }
}
