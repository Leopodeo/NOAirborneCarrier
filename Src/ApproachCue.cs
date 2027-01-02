using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using static UnityEngine.Mathf;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    // Draw the same steering error in the windscreen and the small deviation
    // instrument. The latter remains visible once the lift passes overhead.
    public sealed class PickupDirector:MaskableGraphic
    {
        internal Vector2 command,target;
        internal float roll,progress,door,drop,closure;
        internal bool showTarget,fly,caution;
        internal static readonly Color green=new Color(.58f,1,.70f,1);
        internal static readonly Color yellow=new Color(1,.795f,.31f,1);
        static readonly Color faint=new Color(.65f,.91f,.82f,.42f);
        static readonly Color shadow=new Color(.014f,.04f,.05f,.88f);
        static readonly Color face=new Color(.013f,.064f,.067f,.66f);
        VertexHelper vh;
        Vector2 origin;
        void Line(Vector2 start,Vector2 end,Color c,float width=1.5f)
        {
            Vector2 v=end-start;
            if(v.sqrMagnitude<.01f)return;
            var n=new Vector2(-v.y,v.x).normalized*width*.5f;
            int k=vh.currentVertCount;
            vh.AddVert(start+origin-n,c,Vector2.zero);
            vh.AddVert(start+origin+n,c,Vector2.zero);
            vh.AddVert(end+origin+n,c,Vector2.zero);
            vh.AddVert(end+origin-n,c,Vector2.zero);
            vh.AddTriangle(k,k+1,k+2);vh.AddTriangle(k,k+2,k+3);
        }
        void Line(float a,float b,float x,float y,Color c,float w=1.5f)
            =>Line(new Vector2(a,b),new Vector2(x,y),c,w);
        void Circle(Vector2 center,float size,Color c,float width,int count)
        {
            Vector2 prev=new Vector2(0,size);
            for(int i=1;i<=count;i++)
            {
                float a=i*2*PI/count;
                var next=new Vector2(Sin(a),Cos(a))*size;
                Line(prev+center,next+center,c,width);prev=next;
            }
        }
        protected override void OnPopulateMesh(VertexHelper output)
        {
            output.Clear();vh=output;
            var hot=caution?yellow:green;
            origin=Vector2.zero;
            if(fly&&showTarget)
            {
                origin=target;
                Circle(Vector2.zero,12,shadow,3.8f,4);
                Circle(Vector2.zero,12,hot,1.9f,4);
                for(int s=-1;s<2;s+=2)
                {
                    Line(13*s,0,26*s,0,shadow,3.8f);Line(13*s,0,26*s,0,hot,1.9f);
                    Line(0,13*s,0,19*s,shadow,3.8f);Line(0,13*s,0,19*s,hot,1.9f);
                }
            }
            origin=Vector2.zero;
            Line(-111,0,111,0,face,234);
            Line(-111,103,111,103,shadow,28);
            Line(-111,-102,111,-102,shadow,30);
            Line(-111,89,111,89,faint,1);
            Line(-111,-87,111,-87,faint,1);
            Line(-111,117,-111,89,hot,3);
            if(fly)
            {
                var center=new Vector2(0,5);
                Circle(center,47,faint,1.2f,40);
                Circle(center,13,green,1.4f,20);
                for(int i=-4;i<=4;i++)
                {
                    if(i==0)continue;
                    float h=i%2==0?4:2;
                    Line(i*12,5-h,i*12,5+h,green,1.4f);
                    Line(-h,5+i*12,h,5+i*12,green,1.4f);
                }
                Line(-7,5,7,5,green);Line(0,0,0,10,green);
                var p=center+command*50;
                var x=new Vector2(Cos(roll),Sin(roll));
                var y=new Vector2(-x.y,x.x);
                Circle(p,7,shadow,4.2f,4);Circle(p,7,hot,2.2f,4);
                for(int s=-1;s<=1;s+=2)
                {
                    Line(p+x*8*s,p+x*19*s,shadow,4);
                    Line(p+x*8*s,p+x*19*s,hot,2);
                    Line(p+x*18*s,p+x*18*s+y*5,hot,1.9f);
                }
                Line(88,-36,88,45,faint,1.5f);
                Line(84,5,94,5,green,2);
                for(int i=0;i<5;i++)Line(88,i*20-35,91,i*20-35,faint);
                float needle=5+40*Clamp(closure,-1,1);
                Line(78,needle+5,85,needle,hot,2);Line(78,needle-5,85,needle,hot,2);
            }
            else
            {
                // Side section through the carrier, with actual door and rail travel.
                float h=20-46*drop;
                for(int s=-1;s<=1;s+=2)
                {
                    Line(0,44,52*s,44,faint,2);Line(52*s,44,68*s,32,faint,2);
                    Line(68*s,32,68*s,1,faint,2);Line(68*s,1,44*s,1,faint,2);
                    Line(44*s,1,44*s*(1-Cos(door*1.52f)),1-44*Sin(door*1.52f),green,2);
                    Line(8*s,42,8*s,h+4,green,1.4f);
                    Line(15*s,43,15*s,39,green,2);
                }
                Line(-25,h,24,h,hot,4);Line(24,h,31,h-2,hot,2);
                Line(-24,h,-29,h+9,hot,3);Line(-4,h,8,h+4,hot,2);
                Line(8,h+4,16,h,hot,2);Line(-8,h,3,h-6,hot,2);
                Line(-90,-46,90,-46,faint,2);
                if(progress>0)Line(-90,-46,-90+180*Clamp01(progress),-46,hot,4);
            }
            vh=null;
        }
    }

    internal sealed class ApproachCue
    {
        readonly GameObject root;
        readonly RectTransform panel;
        readonly PickupDirector scale;
        readonly TextMeshProUGUI title,range,action,hint;
        readonly TMP_FontAsset font;
        readonly string gearKey,ejectKey;
        static string Mod(Rewired.ModifierKey key)
        {
            switch(key)
            {
                case Rewired.ModifierKey.None:return "";
                case Rewired.ModifierKey.Control:return "CTRL+";
                default:return key.ToString().ToUpperInvariant()+"+";
            }
        }
        static string Binding(string action)
        {
            var p=GameManager.playerInput;
            if(p!=null)
            {
                int id=Rewired.ReInput.mapping.GetActionId(action);
                foreach(var map in p.controllers.maps.GetAllMaps())
                {
                    if(!map.enabled||map.controllerType!=Rewired.ControllerType.Keyboard)continue;
                    foreach(var bind in map.ElementMaps)
                        if(bind.enabled&&bind.actionId==id&&bind.keyCode!=KeyCode.None)
                            return "["+Mod(bind.modifierKey1)+Mod(bind.modifierKey2)+Mod(bind.modifierKey3)+bind.keyCode.ToString().ToUpperInvariant()+"]  ";
                }
            }
            return "";
        }
        internal bool Visible=>Exists&&root.activeSelf;
        internal bool Exists=>root;
        internal ApproachCue()
        {
            gearKey=Binding("Gear");ejectKey=Binding("Eject");
            root=new GameObject("AC-91 / Recovery director",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler)){layer=5};
            var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceOverlay;canvas.sortingOrder=2500;
            var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution=new Vector2(1600,900);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            font=Native.Get<TMP_Text>(GameplayUI.i,"airbaseName").font;
            var go=new GameObject("Docking axis",typeof(RectTransform),typeof(PickupDirector)){layer=5};
            panel=(RectTransform)go.transform;
            panel.SetParent(root.transform,false);
            panel.anchorMin=panel.anchorMax=new Vector2(.818f,.526f);
            panel.sizeDelta=new Vector2(224,236);panel.anchoredPosition=Vector2.zero;
            scale=go.GetComponent<PickupDirector>();scale.raycastTarget=false;scale.maskable=false;
            title=Label("Lift",103,15.7f);
            range=Label("Rendezvous",71,15.2f);
            action=Label("Instruction",-67,15.8f);
            hint=Label("Control",-102,14.4f);
        }
        TextMeshProUGUI Label(string id,float y,float size)
        {
            var o=new GameObject(id,typeof(RectTransform),typeof(TextMeshProUGUI)){layer=5};
            var rect=(RectTransform)o.transform;rect.SetParent(panel,false);
            rect.anchoredPosition=new Vector2(0,y);rect.sizeDelta=new Vector2(209,24);
            var t=o.GetComponent<TextMeshProUGUI>();t.font=font;t.raycastTarget=false;
            t.textWrappingMode=TextWrappingModes.NoWrap;t.enableAutoSizing=true;t.fontSizeMax=size;t.fontSizeMin=10.4f;
            t.overflowMode=TextOverflowModes.Ellipsis;t.richText=false;
            t.alignment=TextAlignmentOptions.Midline;t.color=PickupDirector.green;
            return t;
        }
        internal void Hide(){if(root&&root.activeSelf)root.SetActive(false);}
        internal void Dispose(){if(root)U.Destroy(root);}
        static string Offset(float n,string positive,string negative)=>Abs(n)<2?"":(n>=0?positive:negative)+" "+RoundToInt(Abs(n))+"m";
        static string Signed(float n)=>n.ToString("+0.0;-0.0;0.0");
        // The carrier crew see corrective commands. The same conditions are
        // constraints to a guest pilot, who has no control over the carrier.
        internal static string GuestStatus(string reason)
        {
            switch(reason)
            {
                case "Climb above 260 m AGL":return "CARRIER TOO LOW";
                case "Retract landing gear":return "CARRIER GEAR DOWN";
                case "Increase airspeed":return "CARRIER TOO SLOW";
                case "Reduce airspeed":return "CARRIER TOO FAST";
                case "Steady the aircraft":return "CARRIER UNSTABLE";
                case "Reduce vertical speed":return "CARRIER V/S HIGH";
                case "Wait for the other approach speed":return "OTHER APPROACH FIRST";
                case "Cycle in progress":return "LIFT BUSY";
                case "Airspace below occupied":case "Obstruction below":return "EXIT OBSTRUCTED";
                case "Requires local flight authority":return "NO FLIGHT AUTHORITY";
                default:return reason?.ToUpperInvariant();
            }
        }
        // Signed speed relative to the pickup, along the carrier's forward
        // axis. Positive low means below the current glide path. The HUD
        // and coupled approach use this same braking and line-up schedule.
        internal static float Closure(Bay bay,float aft,float across,float low)
        {
            bool cricket=bay.type.jsonKey=="COIN";
            float speed=Clamp(.105f*aft,-12,cricket?20:48);
            if(!cricket)speed=Min(speed,Sqrt(1.05f*Max(0,aft-10)+12));
            float offsetLimit=aft*.105f-Max(0,Abs(across)-35)*.12f-Max(0,low-19)*.064f;
            return Min(speed,Max(-9,offsetLimit));
        }
        internal void Show(Bay b,Aircraft a,bool locked,string caution,float hold)
        {
            if(!root.activeSelf)root.SetActive(true);
            scale.fly=!locked||b.stage==Stage.Approach;
            scale.caution=!string.IsNullOrEmpty(caution);
            scale.showTarget=false;
            title.text="AC-91   /   "+(b.side==0?"PORT":"STBD")+"    "+(b.slot<0?"":(b.slot+1).ToString("00"));
            if(scale.fly)
            {
                var tr=b.ship.transform;
                var e=tr.InverseTransformDirection(a.transform.position-b.Point);
                var v=tr.InverseTransformDirection(a.rb.linearVelocity-b.PointVelocity);
                float aft=-e.z;
                float down=Approach.Glide(aft,b.depth);
                float dx=-e.x,dy=-down-e.y;
                float close=Closure(b,aft,dx,dy);
                float span=Max(14,aft*.22f);
                float angle=SignedBank(tr,a.transform);
                scale.roll=angle*Deg2Rad;
                scale.command=Vector2.ClampMagnitude(new Vector2(dx/span,dy/span),1.04f);
                scale.closure=(v.z-close)/12;
                scale.caution|=v.z>close+6||Abs(angle)>21||!locked;
                range.text=RoundToInt(e.magnitude)+" m    "+Signed(v.z)+" m/s";
                var aim=b.Point-tr.up*down;
                if(aft>100)aim-=tr.forward*Min(120,aft*.32f);
                var cam=CameraStateManager.i.mainCamera;
                if(cam)
                {
                    var screen=cam.WorldToScreenPoint(aim);
                    if(screen.z>12&&screen.x>25&&screen.x<Screen.width-25&&screen.y>25&&screen.y<Screen.height-25)
                    {
                        scale.showTarget=RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,screen,null,out scale.target)
                            &&(Abs(scale.target.x)>138||Abs(scale.target.y)>145);
                    }
                }
                string blocked=locked?b.message:b.CanReceive(a);
                if(caution!=null)action.text=GuestStatus(caution);
                else if(blocked!=null){action.text=GuestStatus(blocked);scale.caution=true;}
                else if(a.gearDeployed||a.gearState!=LandingGear.GearState.LockedRetracted){action.text="GEAR UP";scale.caution=true;}
                else if(aft< -11)action.text="FALL BACK";
                else if(v.z>close+6)action.text="SLOW   "+RoundToInt(v.z-close)+" m/s";
                else if(Abs(angle)>21)action.text="MATCH BANK";
                else if(Abs(dx)>4||Abs(dy)>4)action.text=(Offset(dx,"RIGHT","LEFT")+"   "+Offset(dy,"UP","DOWN")).Trim();
                else if(v.z<close-4)action.text="CLOSE   "+RoundToInt(close-v.z)+" m/s";
                else action.text=b.depth<.99f?"HOLD LOW":"ON GLIDE";
                hint.text=blocked!=null&&!locked?"HOLD CLEAR":locked&&b.Coupled?"AUTO   "+Plugin.Assist.Value+"  WAVE OFF":"HAND FLY   "+Plugin.Assist.Value+"  ASSIST";
            }
            else
            {
                scale.door=b.open;scale.drop=b.depth;
                scale.progress=0;
                hint.text=Plugin.Assist.Value+"  WAVE OFF";
                switch(b.stage)
                {
                    case Stage.Capture:
                        range.text="CONTACT";action.text="WINCH ENGAGED";break;
                    case Stage.Hoist:
                        range.text=b.depth>.001f?"LIFT   "+(b.depth*Bay.Length).ToString("F1")+" m":"INSIDE";
                        action.text=b.depth>.001f?"LATCH LOCKED":"SEALING DOORS";
                        scale.progress=1-b.depth;
                        break;
                    case Stage.Service:
                        range.text="SERVICE   "+CeilToInt(Max(0,b.ServiceTime-b.duration))+" s";
                        action.text="FUEL  /  REARM";
                        scale.progress=Clamp01(b.duration/b.ServiceTime);break;
                    case Stage.Inside:
                        range.text=hold>0?"STOWING":b.fuelTransferred>0||b.ordnance>0?
                            $"+{b.fuelTransferred:F0} kg    +{b.ordnance:F0} kg STORES":"SERVICE COMPLETE";
                        if(hold<=0&&!string.IsNullOrEmpty(b.message)&&!b.message.StartsWith("Service complete")&&Repeat(b.duration,4)<2)
                        {range.text=GuestStatus(b.message);scale.caution=true;}
                        action.text=hold>0?"HOLD EJECT":caution!=null?GuestStatus(caution):gearKey+"GEAR   REDEPLOY";
                        hint.text=hold>0?"RELEASE TO CANCEL":ejectKey+"HOLD EJECT   STOW";
                        scale.progress=hold>0?hold:1;break;
                    case Stage.Depart:
                        if(b.Retracting)
                        {
                            range.text="RETURN TO BAY";
                            action.text=GuestStatus(b.message)??"DEPARTURE SUSPENDED";
                            hint.text=b.depth>.001f?"LIFT RETRACTING":"SEALING DOORS";
                            scale.progress=1-b.depth;scale.caution=true;
                            break;
                        }
                        if(b.Evacuating)
                        {
                            range.text="EMERGENCY RELEASE";
                            action.text=b.open<1?"OPENING DOORS":"LOWERING";
                            hint.text="PREPARE TO FLY";scale.progress=b.depth;scale.caution=true;
                            break;
                        }
                        range.text=b.open<1?"OPENING DOORS":"LOWERING";
                        action.text=b.message=="Airspace below occupied"?"HOLD":"PREPARE TO FLY";
                        hint.text="GEAR UP";scale.progress=b.depth;break;
                    default:range.text="";action.text="";hint.text="";break;
                }
            }
            title.color=action.color=scale.caution?PickupDirector.yellow:PickupDirector.green;
            scale.SetVerticesDirty();
        }
        internal void Delivery(SupplyLift lift,Aircraft a)
        {
            if(!root.activeSelf)root.SetActive(true);
            var e=lift.Error(a,out var v);
            title.text="AC-91    /    TOP LIFT";
            range.text=RoundToInt(e.magnitude)+" m     "+Signed(v.z)+" m/s";
            action.text=lift.Readout(a,e,v,out string note);
            hint.text=note;
            scale.fly=true;scale.showTarget=false;
            scale.caution=lift.DonorId!=a.NetId||!lift.Available||Abs(v.z)>5&&Abs(e.z)<25;
            scale.roll=0;scale.closure=(v.z-Clamp(-e.z*.16f,-6,32))/12;
            scale.command=Vector2.ClampMagnitude(new Vector2(-e.x,-e.y)/Max(13,Abs(e.z)*.2f),1.04f);
            var camera=CameraStateManager.i.mainCamera;
            if(camera)
            {
                var screen=camera.WorldToScreenPoint(lift.Aim(a));
                if(screen.z>12&&screen.x>25&&screen.x<Screen.width-25&&screen.y>25&&screen.y<Screen.height-25)
                    scale.showTarget=RectTransformUtility.ScreenPointToLocalPointInRectangle(panel,screen,null,out scale.target)
                        &&(Abs(scale.target.x)>138||Abs(scale.target.y)>145);
            }
            title.color=action.color=scale.caution?PickupDirector.yellow:PickupDirector.green;
            scale.SetVerticesDirty();
        }
        static float SignedBank(Transform ship,Transform guest)=>Vector3.SignedAngle(guest.up,ship.up,guest.forward);
    }
}
