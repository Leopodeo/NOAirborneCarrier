using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using NuclearOption.Networking;
using static UnityEngine.Mathf;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    // A compact pool of ordinary Unity UI buttons. Keeping the same buttons
    // between telemetry samples preserves focus and mouse-down state.
    internal sealed class Panel
    {
        internal readonly GameObject canvas;
        readonly RectTransform body;
        readonly TMP_FontAsset face;
        readonly List<Cell> cells=new List<Cell>();
        int used;
        internal float y;
        const float W=478,Left=15,Width=W-Left*2,Gap=4;
        internal static readonly Color green=new Color(.61f,.99f,.64f);
        internal static readonly Color muted=new Color(.68f,.78f,.79f);
        internal static readonly Color amber=new Color(1,.82f,.42f);
        internal static readonly Color ink=new Color(.059f,.091f,.1f,.946f);
        internal static readonly Color stroke=new Color(.4f,.55f,.5f,.47f);
        internal static readonly Color button=new Color(.19f,.247f,.255f,.98f);
        internal static readonly Color accept=new Color(.178f,.43f,.217f);
        internal static readonly Color reject=new Color(.41f,.169f,.164f);
        internal static readonly Color dark=new Color(.02f,.03f,.03f,.56f);

        sealed class Cell
        {
            internal RectTransform frame,label;
            internal Image fill;
            internal TextMeshProUGUI caption;
            internal Button key;
            internal Action tap;
            internal string id;
            internal void Activate(){if(tap!=null)Operations.Action(tap);}
        }
        static RectTransform Box(Transform host,string name)
        {
            var o=new GameObject(name,typeof(RectTransform)){layer=5};
            var rect=(RectTransform)o.transform;
            if(host)rect.SetParent(host,false);
            rect.anchorMin=rect.anchorMax=rect.pivot=new Vector2(0,1);
            return rect;
        }
        internal Panel()
        {
            var root=Box(null,"AC-91 / Operations");canvas=root.gameObject;
            var surface=canvas.AddComponent<Canvas>();surface.renderMode=RenderMode.ScreenSpaceOverlay;surface.sortingOrder=31512;
            var scaler=canvas.AddComponent<CanvasScaler>();
            scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1600,900);
            scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            canvas.AddComponent<GraphicRaycaster>();
            body=Box(root,"Flight operations");
            body.anchorMin=body.anchorMax=body.pivot=new Vector2(0,.5f);
            body.anchoredPosition=new Vector2(21,0);
            body.gameObject.AddComponent<Image>().color=ink;
            face=Native.Get<TMP_Text>(GameplayUI.i,"airbaseName").font;
            Plugin.InfoLine("Carrier console / "+face.name);
        }
        internal void Begin(){used=0;y=13;}
        internal void End()
        {
            for(int i=used;i<cells.Count;i++){cells[i].tap=null;cells[i].frame.gameObject.SetActive(false);}
            body.sizeDelta=new Vector2(W,y+12);
            float scale=Min(1,856f/(y+12));
            if(DynamicMap.mapMaximized)
            {
                var res=(RectTransform)canvas.transform;
                float margin=(res.rect.width-res.rect.height*.83f)*.5f-87;
                scale=Min(scale,Clamp(margin/W,.70f,.94f));
            }
            else scale=Min(scale,.86f);
            body.localScale=Vector3.one*scale;
        }
        internal void Dispose(){if(canvas)U.Destroy(canvas);}
        internal Button Get(string id)
        {
            foreach(var c in cells)if(c.id==id&&c.key.isActiveAndEnabled&&c.key.interactable)return c.key;
            return null;
        }
        Cell Allocate()
        {
            if(used==cells.Count)
            {
                var cell=new Cell();
                cell.frame=Box(body,"Row");
                var f=cell.frame.gameObject;
                cell.fill=f.AddComponent<Image>();
                cell.key=f.AddComponent<Button>();
                cell.key.targetGraphic=cell.fill;
                cell.key.navigation=new Navigation{mode=Navigation.Mode.None};
                var colors=cell.key.colors;
                colors.highlightedColor=new Color(1.33f,1.39f,1.35f,1);
                colors.pressedColor=new Color(.78f,.86f,.79f,1);colors.fadeDuration=.065f;
                cell.key.colors=colors;
                cell.key.onClick.AddListener(cell.Activate);
                cell.label=Box(cell.frame,"Label");
                cell.label.offsetMin=new Vector2(6,0);cell.label.anchorMin=Vector2.zero;cell.label.anchorMax=Vector2.one;
                cell.label.offsetMin=new Vector2(6,0);cell.label.offsetMax=new Vector2(-6,0);
                var txt=cell.caption=cell.label.gameObject.AddComponent<TextMeshProUGUI>();
                txt.font=face;txt.enableAutoSizing=true;txt.fontSizeMin=10;
                txt.textWrappingMode=TextWrappingModes.NoWrap;
                txt.overflowMode=TextOverflowModes.Ellipsis;
                txt.raycastTarget=false;txt.richText=false;
                cells.Add(cell);
            }
            var c=cells[used++];c.frame.gameObject.SetActive(true);return c;
        }
        internal void Put(float x,float width,float height,string text,Color color,Color tint,int size=17,
            Action action=null,string id=null,TextAlignmentOptions align=TextAlignmentOptions.Center)
        {
            var c=Allocate();
            c.frame.anchoredPosition=new Vector2(Left+x,-y);
            c.frame.sizeDelta=new Vector2(width,height);
            c.tap=action;c.id=id;
            c.key.enabled=action!=null;c.key.interactable=action!=null;
            c.fill.raycastTarget=action!=null;
            c.fill.color=tint;
            c.caption.color=color;c.caption.alignment=align;c.caption.fontSizeMax=size;
            c.caption.text=text??"";
            if(id!=null)c.frame.name=id;
        }
        internal void Line(string text,Color? tone=null,int size=17,float height=25)
        {
            Put(0,Width,height,text,tone??Color.white,Color.clear,size,null,null,TextAlignmentOptions.MidlineLeft);
            y+=height;
        }
        internal void Divider()
        {
            y+=6;Put(0,Width,1,"",Color.clear,stroke);y+=7;
        }
        internal void Pair(string label,string reading,Color? tone=null)
        {
            Put(0,165,25,label,muted,Color.clear,16,null,null,TextAlignmentOptions.MidlineLeft);
            Put(165,Width-165,25,reading,tone??Color.white,Color.clear,17,null,null,TextAlignmentOptions.MidlineRight);
            y+=25;
        }
        internal void Title(string text,Action close)
        {
            Put(0,Width-74,31,text,green,Color.clear,21,null,null,TextAlignmentOptions.MidlineLeft);
            Key(Width-66,66,31,"CLOSE",close,"close",button,14);y+=37;Divider();
        }
        internal void Key(float x,float w,float h,string label,Action tap,string id,Color? color=null,int size=17)
            =>Put(x,w,h,label,tap!=null?Color.white:muted,tap!=null?color??button:dark,size,tap,id);
        internal void Button(string text,Action tap,string id,Color? color=null)
        {
            Key(0,Width,36,text,tap,id,color);y+=40;
        }
        internal void Two(string a,Action first,string b,Action second,string id,Color? left=null,Color? right=null,
            string firstId=null,string secondId=null)
        {
            float half=(Width-Gap)*.5f;
            Key(0,half,35,a,first,firstId??id+"-a",left);
            Key(half+Gap,half,35,b,second,secondId??id+"-b",right);y+=39;
        }
        internal void Step(string label,string reading,Action<int> shift,string id,Color? tone=null,Action edit=null)
        {
            Put(0,111,34,label,muted,Color.clear,15,null,null,TextAlignmentOptions.MidlineLeft);
            Key(111,36,34,"<",shift==null?null:()=>shift(-1),id+"-prev");
            Put(150,Width-189,34,reading,tone??Color.white,edit!=null?button:dark,17,edit,edit!=null?id+"-edit":null);
            Key(Width-36,36,34,">",shift==null?null:()=>shift(1),id+"-next");
            y+=38;
        }
        internal void Status(Bay bay)
        {
            var color=bay.Damaged?amber:bay.Busy?Color.white:green;
            int pick=Operations.DispatchSlot(bay);
            string code=bay.Usable(pick)?Wing.Type(bay.manifest[pick].kind).code:bay.Label;
            Put(0,235,32,bay.label.ToUpperInvariant()+"    "+code+"   "+bay.stock+"/"+bay.capacity,color,Color.clear,18,null,null,TextAlignmentOptions.MidlineLeft);
            string state=bay.Damaged?"OFFLINE":bay.Deploying?"DEPLOY ALL   /   "+bay.state:
                bay.stage==Stage.Standby&&bay.duration>0?"OPEN   /   "+CeilToInt(bay.duration)+" s":bay.state;
            Put(236,Width-236,32,state,color,Color.clear,17,null,null,TextAlignmentOptions.MidlineRight);
            y+=32;
            float step=Width/Max(bay.capacity,1);
            for(int i=0;i<bay.capacity;i++)
                Put(i*step,step-2,4,"",Color.clear,pick==i?bay.Busy?amber:green:bay.Loaded(i)?accept:button);
            y+=10;
        }
    }
}
