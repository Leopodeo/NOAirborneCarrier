using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using HarmonyLib;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal static class Hands
    {
        internal static Palisade ship;
        internal static bool Active=>ship&&ship.Active&&ship.internalView;
        const CursorFlags Flag=(CursorFlags)(1<<18);
        static GameObject canvas;
        static TextMeshProUGUI label;
        static float feedback;
        static int releaseFrame=-1;
        static Aircraft releasing;
        static Palisade stickSeat;
        static Quaternion stickView;
        static float stickX,stickPan,stickTilt;
        static bool Tracking=>PlayerSettings.useTrackIR&&PlayerSettings.headTrackerType!=HeadTrackerType.None;
        static string notification;
        static Palisade.Push touched;
        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(CameraCockpitState),"UpdateState"),prefix:new HarmonyMethod(typeof(Hands),nameof(AllowView)),
                postfix:new HarmonyMethod(typeof(Hands),nameof(PreserveStickLook)));
            h.Patch(AccessTools.Method(typeof(CameraCockpitState),"LeaveState"),prefix:new HarmonyMethod(typeof(Hands),nameof(ForgetLook)));
            h.Patch(AccessTools.Method(typeof(PilotPlayerState),"PlayerAxisControls"),prefix:new HarmonyMethod(typeof(Hands),nameof(AllowStick)));
        }
        static bool AllowStick(PilotPlayerState __instance)
        {
            if(!PlayerSettings.virtualJoystickEnabled||!Active&&!Operations.Visible)return true;
            if(!GameManager.GetLocalAircraft(out var a)||!a||!Plugin.IsOurs(a)||a.pilots[0].playerState!=__instance)return true;
            // Clicking a display should not deflect the virtual joystick.
            var inputs=a.GetInputs();
            inputs.pitch=inputs.roll=inputs.yaw=0;
            return false;
        }
        internal static void Close()
        {
            if(ship)ship.armedUntil=0;
            var cam=CameraStateManager.i;
            if(cam&&cam.currentState==cam.cockpitState&&ship&&cam.followingUnit==ship.plane)
            {
                // Relocking the system cursor can inject one large delta. Keep
                // the released frame still and discard that delta on the next.
                releasing=ship.plane;releaseFrame=Time.frameCount;
                Native.Set(cam.cockpitState,"viewInputGraceFrame",releaseFrame+2);
                // Interrupt any pending look / zoom smoothing where the pilot
                // actually stopped. Leave padlock and tracking targets alone.
                if(!Tracking&&!Native.Get<bool>(cam.cockpitState,"padLock"))
                {
                    var view=cam.transform.localEulerAngles;
                    Native.Set(cam.cockpitState,"panView",DeltaAngle(0,view.y));
                    Native.Set(cam.cockpitState,"tiltView",DeltaAngle(0,view.x));
                    if(PlayerSettings.virtualJoystickEnabled&&ship.LiveCrew&&ship.Active&&ship.internalView)
                    {
                        stickSeat=ship;stickView=cam.transform.localRotation;stickX=cam.transform.localPosition.x;
                        stickPan=DeltaAngle(0,view.y);stickTilt=DeltaAngle(0,view.x);
                    }
                }
                Native.Set(cam.cockpitState,"FOVAdjustment",cam.mainCamera.fieldOfView-cam.desiredFOV);
            }
            ship=null;touched=null;
            if(CursorManager.GetFlag(Flag))CursorManager.SetFlag(Flag,false);
            if(canvas)UnityEngine.Object.Destroy(canvas);
            canvas=null;label=null;
        }
        internal static void Open(Palisade p)
        {
            Operations.Hide();
            ForgetLook();ship=p;touched=null;notification=null;feedback=0;
            CursorManager.SetFlag(Flag,true);
            canvas=new GameObject("AC-91 / Instrument cursor",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler)){layer=5};
            var c=canvas.GetComponent<Canvas>();c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=31510;
            var scale=canvas.GetComponent<CanvasScaler>();scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=new Vector2(1600,900);scale.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            var block=new GameObject("Legend",typeof(RectTransform),typeof(Image)){layer=5};
            var t=(RectTransform)block.transform;t.SetParent(canvas.transform,false);
            t.anchorMin=t.anchorMax=t.pivot=new Vector2(.5f,0);t.anchoredPosition=new Vector2(0,20);
            t.sizeDelta=new Vector2(605,32);var panel=block.GetComponent<Image>();panel.color=Panel.ink;panel.raycastTarget=false;
            var text=new GameObject("Instrument",typeof(RectTransform),typeof(TextMeshProUGUI)){layer=5};
            var rect=(RectTransform)text.transform;rect.SetParent(t,false);
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            label=text.GetComponent<TextMeshProUGUI>();label.font=Native.Get<TMP_Text>(GameplayUI.i,"airbaseName").font;
            label.fontSize=16;label.raycastTarget=false;label.alignment=TextAlignmentOptions.Center;label.color=Panel.green;
        }
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static bool Held()=>Application.isFocused&&(Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt));
        internal static void Tick()
        {
            if(!Held()||Operations.Visible||ManifestPanel.Visible||!Operations.Mission||DynamicMap.mapMaximized||
                CursorManager.GetFlag(CursorFlags.GameMenu|CursorFlags.Chat|CursorFlags.Loading|CursorFlags.Dialogue|CursorFlags.CameraControlUI)||
                !GameManager.GetLocalAircraft(out var a)||!Plugin.IsOurs(a)||CameraStateManager.cameraMode!=CameraMode.cockpit||
                !CameraStateManager.i||CameraStateManager.i.followingUnit!=a||!a.TryGetComponent<Palisade>(out var p)||
                !p.internalView||!p.Active||!p.LiveCrew)
            {
                if(canvas||ship||CursorManager.GetFlag(Flag))Close();
                return;
            }
            if(ship!=p){if(ship||canvas)Close();Open(p);}
            if(!Active||!label)return;
            PointAt(Input.mousePosition,Input.mouseScrollDelta.y,Input.GetMouseButtonDown(0));
        }
        internal static void PointAt(Vector2 position,float wheel,bool pressed)
        {
            if(!Active||!label||!CameraStateManager.i||!CameraStateManager.i.cockpitCamRender)return;
            Ray ray=CameraStateManager.i.cockpitCamRender.ScreenPointToRay(position);
            var hit=ship.Pick(ray);
            if(hit!=null&&(hit.id=="port"||hit.id=="starboard")&&Abs(wheel)>.05f)
            {
                touched=hit;notification=ship.LoadoutKnob(hit,wheel>0?1:-1);
                feedback=Time.unscaledTime+2.6f;
            }
            else if(hit!=null&&pressed)
            {
                touched=hit;notification=ship.Press(hit);feedback=Time.unscaledTime+1.6f;
                if(!label)return;
            }
            // No cockpit overlay or change to the pilot's HUD just for holding Alt.
            bool show=hit!=null||Time.unscaledTime<feedback;
            var legend=label.transform.parent.gameObject;
            if(legend.activeSelf!=show)legend.SetActive(show);
            if(!show)return;
            string hint=Time.unscaledTime<feedback&&(hit==null||hit==touched)?notification:
                hit?.id=="bay"?ship.BayHint():hit?.id=="port"||hit?.id=="starboard"?ship.LoadoutKnob(hit,0):hit?.label??ship.IdleHint();
            label.text=hint;
        }
        // The camera is already attached to the seat. Hold its actual
        // relative pose, pan, tilt and zoom. Do not accumulate mouse deltas
        // under a forced view. State changes and pilot loss still go through.
        static void ForgetLook(){stickSeat=null;releasing=null;}
        static bool AllowView(CameraStateManager __0,out bool __state)
        {
            __state=false;
            bool grace=releasing&&Time.frameCount<=releaseFrame+1&&__0.followingUnit==releasing;
            if(grace||Active&&__0.followingUnit==ship.plane&&ship.LiveCrew)
            {
                var a=grace?releasing:ship.plane;
                var body=a.CockpitRB();
                if(body)__0.cameraVelocity=body.linearVelocity;
                return false;
            }
            releasing=null;
            if(stickSeat)
            {
                if(__0.followingUnit!=stickSeat.plane||!stickSeat.Active||!stickSeat.internalView||!stickSeat.LiveCrew||
                   !GameManager.IsLocalAircraft(stickSeat.plane)||!PlayerSettings.virtualJoystickEnabled||Tracking||
                   GameManager.playerInput.GetButton("Free Look")||GameManager.playerInput.GetButtonDown("Center"))
                    stickSeat=null;
                else __state=true;
            }
            return true;
        }
        // In virtual-stick mode the game drives the camera back to the nose
        // whenever Free Look is up. Keep the pilot's last aim until an actual
        // look or center input. Normal zoom, inertia, shake and stick still run.
        static void PreserveStickLook(CameraStateManager __0,bool __state,ref float ___panView,ref float ___tiltView)
        {
            if(!__state||!stickSeat||__0.currentState!=__0.cockpitState)return;
            ___panView=stickPan;___tiltView=stickTilt;
            __0.transform.localRotation=stickView;
            var at=__0.transform.localPosition;
            at.x=stickX;__0.transform.localPosition=at;
        }
    }

    public sealed partial class Palisade
    {
        internal sealed class Push
        {
            internal string id,label;
            internal int setting=-1;
            internal Vector3 position;
            internal float w,h;
            internal Func<string> action;
        }
        internal int lane,page;
        internal float armedUntil;
        internal bool northUp,ident=true;
        internal float brightness=1;
        internal readonly List<Push> buttons=new List<Push>();
        static readonly Quaternion face=Quaternion.Euler(.157f*Rad2Deg,0,0);
        static readonly Vector3 origin=new Vector3(0,5.043f,67.048f);
        internal Vector3 Hat(Push b)=>transform.TransformPoint(origin+face*b.position);
        internal Push Pick(Ray ray)
        {
            var inv=Quaternion.Inverse(face);
            var local=inv*(transform.InverseTransformPoint(ray.origin)-origin);
            var dir=inv*transform.InverseTransformDirection(ray.direction);
            if(dir.z<=.01f)return null;
            Push pick=null;float best=2;
            foreach(var button in buttons)
            {
                if(button.setting>=0&&!SettingVisible(button.setting))continue;
                var point=local+dir*((button.position.z-local.z)/dir.z)-button.position;
                float dx=Abs(point.x)/button.w,dy=Abs(point.y)/button.h;
                float error=dx*dx+dy*dy;
                if(dx<=1&&dy<=1&&error<best){best=error;pick=button;}
            }
            return pick;
        }
        internal string Press(Push button)
        {
            if(button==null||!Active||!LiveCrew||!GameManager.IsLocalAircraft(plane))return "NO CONTROL";
            nextPage=0;Pulse(button.id);Click(button.id);
            string result=button.action();
            SwitchResponse(button.id,result);
            return result;
        }
        internal string LoadoutKnob(Push hit,int delta)
        {
            int side=hit.id=="port"?0:1;
            var b=bays[side];
            if(b==null)return "NO HANGAR";
            if(b.Busy)return hit.label;
            if(b.stock==0)return hit.label+"   EMPTY";
            int next=Operations.Dial(b,delta);
            if(delta!=0)
            {
                lane=side;armedUntil=0;Click(hit.id);
                nextPage=0;
            }
            var d=Operations.DispatchType(b);
            string kit=d.code+"  "+Wing.Name(d,next).ToUpperInvariant();
            return (side==0?"PORT  ":"STBD  ")+kit+(delta==0?"    CLICK SELECT / CAMERA    SCROLL LOADOUT":"    RELEASE SAFE");
        }
        internal bool SettingVisible(int index)
        {
            if(page!=1||!guided||blank)return false;
            if(index==0)return !turning;
            if(index==2)foreach(var b in bays)if(b!=null&&b.stage>=Stage.Approach)return false;
            return true;
        }
        string AdjustSetting(int index,int direction)
        {
            if(!SettingVisible(index))return "DIRECTOR UNAVAILABLE";
            if(index==0)
            {
                course=Repeat(course+direction*5,360);return "TRACK "+(RoundToInt(course)%360).ToString("000")+"°";
            }
            if(index==1)
            {
                targetAltitude=Clamp(Round(targetAltitude*.01f)*100+direction*100,650,8000);
                return "ALTITUDE "+RoundToInt(Height(targetAltitude))+(Metric?" M":" FT");
            }
            targetSpeed=Clamp(targetSpeed+direction*5,100,178);
            return "AIRSPEED "+RoundToInt(SpeedUnits(targetSpeed))+(Metric?" KM/H":" KT");
        }
        string Release()
        {
            if(Time.time>=armedUntil)return "SELECT A BAY AND ARM RELEASE";
            armedUntil=0;
            var bay=bays[lane];
            if(bay==null)return "NO HANGAR";
            string failure=Operations.Dispatch(bay);
            return failure??(DeckLink.Client?"REQUEST SENT":bay.label.ToUpperInvariant()+" LAUNCH INITIATED");
        }
        // The lower BAY switch controls escorts only. Re-evaluate the live
        // stage on every press and again on the host for remote commands.
        internal bool CanAbortEscort(Bay b,Order order)
        {
            if(b==null||b.ship!=this||!Active||!LiveCrew)return false;
            if(b.Deploying)return order==Order.StopDeployment;
            if(order==Order.Cancel)
                return b.stage>=Stage.Traverse&&b.stage<=Stage.Hold&&b.automatic&&!b.pilot&&b.plan!=null;
            return order==Order.WaveOff&&b.stage==Stage.Approach&&b.park&&b.guest&&
                !b.guest.Player&&!b.guest.disabled&&b.guest.NetworkHQ==plane.NetworkHQ;
        }
        internal string IdleHint()
        {
            var b=bays[lane];
            if(b==null)return "POINT TO AN INSTRUMENT";
            var side=lane==0?"PORT  /  ":"STBD  /  ";
            if(armedUntil>Time.time)return side+"ARMED     PRESS RED RELEASE";
            if(b.Deploying||CanAbortEscort(b,Order.Cancel)||CanAbortEscort(b,Order.WaveOff)||!b.Busy&&b.Recallable)
                return "LOWER BAY    "+BayHint();
            if(b.Busy)return BayHint();
            if(plane.radarAlt<60)return "HDG AND ORB AVAILABLE ABOVE 60 M";
            string why=b.Ready(Operations.DispatchSlot(b));
            return why==null?"SELECT PORT OR STBD    ARM    RED RELEASE":side+why.ToUpperInvariant();
        }
        internal string BayHint()=>EscortSwitch(false);
        string CallHome()=>EscortSwitch(true);
        string EscortSwitch(bool press)
        {
            var b=bays[lane];
            if(b==null)return "NO HANGAR";
            if(!Operations.Local(out var captain)||!CanDirect(captain)||plane.Player!=captain||
               captain.Aircraft!=plane||!LiveCrew)return "CARRIER COMMAND REQUIRED";
            if(!DeckLink.CanRequest)return "AWAITING HOST";
            var side=lane==0?"PORT  /  ":"STBD  /  ";
            Order order;
            Aircraft escort=null;
            string label,result;
            if(CanAbortEscort(b,Order.StopDeployment))
            {
                order=Order.StopDeployment;label="CANCEL DEPLOY ALL";result="DEPLOYMENT CANCELLED";
            }
            else if(CanAbortEscort(b,Order.Cancel))
            {
                order=Order.Cancel;label="CANCEL AI LAUNCH";result="AI LAUNCH CANCELLED";
            }
            else if(CanAbortEscort(b,Order.WaveOff))
            {
                order=Order.WaveOff;label="WAVE OFF ESCORT";result="ESCORT WAVED OFF";
            }
            else
            {
                if(b.Busy)
                {
                    if(b.pilot||b.guest&&b.guest.Player)return side+"PLAYER FLIGHT";
                    if(b.stage>=Stage.Capture)return side+"PICKUP ENGAGED";
                    return side+"LIFT BUSY";
                }
                escort=b.Recallable;
                if(!escort||escort.Player)return side+"NO ESCORT TO RECOVER";
                order=Order.Recall;label="RECALL "+escort.definition.code;result="RECALL INITIATED";
            }
            if(!press)return side+label;
            string failure=null;
            if(DeckLink.Client)
            {
                // Flag aborts for host-side escort checks even if a different
                // pilot is already using the bay by the time the request arrives.
                failure=DeckLink.Ask(new DeckRequest(order,plane.NetId,lane,order==Order.Cancel||order==Order.WaveOff?1:0));
                result="REQUEST SENT";
            }
            else if(!plane.IsServer)return "HOST AUTHORITY REQUIRED";
            else if(order==Order.StopDeployment)failure=b.StopDeployment(captain);
            else if(order==Order.Cancel)b.Cancel("Launch cancelled");
            else if(order==Order.WaveOff)b.WaveOff("Wave off");
            else failure=b.Recover(escort,true);
            if(failure!=null)return failure;
            page=3;armedUntil=0;
            return side+result;
        }
        string SwitchGear()
        {
            if(plane.radarAlt<.2f)return "GEAR LOCKED ON GROUND";
            if(plane.gearState==LandingGear.GearState.LockedExtended){plane.SetGear(false);return "GEAR UP";}
            if(plane.gearState==LandingGear.GearState.LockedRetracted){plane.SetGear(true);return "GEAR DOWN";}
            return "GEAR IN TRANSIT";
        }
        string Radar()
        {
            if(!plane.radar)return "RADAR NOT FITTED";
            plane.CmdToggleRadar();return "RADAR MODE";
        }
        string Guidance(bool orbit)
        {
            if(plane.radarAlt<60)return "CLIMB ABOVE 60 M";
            if(guided&&orbit==turning){guided=false;return "MANUAL FLIGHT";}
            Guide(orbit);return orbit?"ORBIT":"HEADING HOLD";
        }
        void LinkKeys()
        {
            void Key(string id,string label,float x,float y,Func<string> action,float w=.021f,float h=.018f,float z=-.016f)
            {
                buttons.Add(new Push{id=id,label=label,position=new Vector3(x,y,z),w=w,h=h,action=action});
            }
            void Soft(int k,string label,Func<string> action)=>Key("key"+k,label,-.809f+(k-3.5f)*.398f/8.6f,-.165f,action);
            Soft(0,"NAV  /  RADAR OR FLIGHT DIRECTOR",()=>{page=page==1?0:1;return page==1?"FLIGHT DIRECTOR":"RADAR SCOPE";});
            Soft(1,"RNG  /  CHANGE RADAR RANGE",()=>{page=0;scopeRange=scopeRange==80?10:scopeRange*2;return scopeRange+" KM RANGE";});
            Soft(2,"SEN  /  RADAR POWER",Radar);
            Soft(3,"ID  /  IDENTIFICATION",()=>{page=0;ident=!ident;return ident?"IFF ON":"IFF OFF";});
            Soft(4,"WPN  /  NEXT WEAPON",()=>{plane.pilots[0].NextWeapon();return plane.weaponManager.currentWeaponStation?.WeaponInfo?.shortName??"EMPTY";});
            Soft(5,"CM  /  NEXT COUNTERMEASURE",ChangeCM);
            Soft(6,"BAY  /  LIFT CAMERA",()=>{page=page==3?0:3;return page==3?"LIFT CAMERA":"RADAR SCOPE";});
            Soft(7,"SYS  /  AIRFRAME STATUS",()=>{page=page==2?0:2;return page==2?"AIRFRAME":"RADAR SCOPE";});
            for(int i=0;i<2;i++)
            {
                int side=i;
                Key(i==0?"port":"starboard",i==0?"PORT LIFT  /  REPEAT FOR CAMERA":"STARBOARD LIFT  /  REPEAT FOR CAMERA",-1.29f+.064f*i,-.126f,()=>{
                    armedUntil=0;
                    if(lane==side){page=page==3?0:3;return page==3?"LIFT CAMERA":"RADAR SCOPE";}
                    lane=side;return lane==0?"PORT SELECTED":"STARBOARD SELECTED";
                },.029f,.034f);
            }
            Key("arm","RELEASE INTERLOCK",-1.162f,-.126f,()=>{
                if(armedUntil>Time.time){armedUntil=0;return "SAFE";}
                string caution=bays[lane]?.Ready();if(caution!=null)return caution;
                armedUntil=Time.time+10;return lane==0?"PORT ARMED   10 S":"STARBOARD ARMED   10 S";
            },.026f,.031f);
            Key("release","LAUNCH SELECTED AI AIRCRAFT",-1.098f,-.126f,Release,.025f,.03f);
            for(int i=0;i<4;i++)
            {
                int n=i;
                Key("gen"+(n+1),"GEN "+(n+1)+"    ENGINES "+(n+1)+" / "+(n+5),
                    -1.184f+(i-1.5f)*.056f,-.297f,()=>ToggleGenerator(n),.024f,.028f,-.004f);
            }
            Key("nav","NAVIGATION LIGHTS",-.9695f,-.3505f,()=>{plane.ToggleNavLights();return "NAV LIGHTS";},.037f,.031f);
            Key("brt","INSTRUMENT BRIGHTNESS",-.9695f,-.2795f,()=>{
                brightness=brightness>.85f?.59f:brightness>.47f?.32f:1;Repaint();return "BRIGHTNESS "+RoundToInt(100*brightness)+"%";
            },.036f,.029f);
            Key("flood","PANEL FLOODLIGHT",-.8765f,-.2795f,()=>{flood=(flood+1)%3;return flood==0?"FLOOD OFF":flood==1?"FLOOD LOW":"FLOOD HIGH";},.036f,.029f);
            Key("test","ANNUNCIATOR TEST",-.8765f,-.3505f,()=>{testUntil=Time.time+3;return "LAMP TEST   3 S";},.036f,.029f);
            Key("iff","IDENTIFICATION",-.7445f,-.2795f,()=>{page=0;ident=!ident;return ident?"IFF ON":"IFF OFF";},.036f,.029f);
            Key("sys","STRUCTURAL MONITOR",-.7445f,-.3505f,()=>{page=page==2?0:2;return page==2?"AIRFRAME":"RADAR SCOPE";},.036f,.029f);
            Key("bay","ESCORT CONTROL",-.6515f,-.3505f,CallHome,.036f,.029f);
            Key("flare","IR FLARE BURST",-.366f,-.356f,Flare,.028f,.03f);
            Key("ew","SELECT COUNTERMEASURE",-.302f,-.356f,ChangeCM,.028f,.03f);
            Key("radar","RADAR POWER",-.6515f,-.2795f,Radar,.036f,.029f);
            Key("gear","LANDING GEAR",-.54f,-.334f,SwitchGear,.036f,.086f,-.04f);
            Key("hold","HEADING HOLD / MANUAL",-.366f,-.238f,()=>Guidance(false),.028f,.03f);
            Key("orbit","ORBIT / MANUAL",-.302f,-.238f,()=>Guidance(true),.028f,.03f);
            Key("view","HEADING UP / NORTH UP",-.954f,.014f,()=>{northUp=!northUp;page=0;return northUp?"NORTH UP":"HEADING UP";},.044f,.017f);
            // The six touch regions lie directly over the painted +/- keys
            // on the 512 x 360 FLT display. Other pages have no touch regions.
            for(int i=0;i<3;i++)for(int j=0;j<2;j++)
            {
                int k=i,delta=j*2-1;
                float px=SettingX(k)+delta*35;
                float x=-.809f+(px/512f-.5f)*.398f;
                float y=.001f+(.5f-246/360f)*.268f;
                Key("adjust"+k+(j==0?"-":"+"),(j==0?"DECREASE ":"INCREASE ")+
                    new[]{"TRACK","ALTITUDE","AIRSPEED"}[i],x,y,()=>AdjustSetting(k,delta),.024f,.014f,-.008f);
                buttons[buttons.Count-1].setting=k;
            }
            for(int i=0;i<5;i++)
            {
                int n=i;
                Key("page"+i,new[]{"RADAR","FLIGHT DIRECTOR","AIRFRAME STATUS","HEADING HOLD","ORBIT"}[i],-.389f,.067f-.041f*i,()=>{
                    if(n>2)return Guidance(n==4);
                    page=n;return new[]{"RADAR","FLIGHT DIRECTOR","AIRFRAME STATUS"}[n];
                },.018f,.018f);
            }
        }
        void Repaint()
        {
            if(flight==null)return;
            foreach(var p in displays)if(p.renderer)Project(p.renderer,p.index,p.screen.texture);
            video=false;nextPage=0;
        }
        readonly List<(Renderer renderer,int index,Display screen)> displays=new List<(Renderer,int,Display)>();
    }
}
