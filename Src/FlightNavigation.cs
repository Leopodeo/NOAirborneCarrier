using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // A one-shot pick on the game's own map. Intercept the click only during
    // this operation, so setting a waypoint doesn't also select a target.
    public sealed class RoutePicker:MonoBehaviour,IPointerClickHandler
    {
        Palisade aircraft;
        DynamicMap map;
        int opened;
        internal static string Begin(Palisade ship)
        {
            var surface=DynamicMap.i;
            if(!surface||!surface.mapBackground||DynamicMap.mapMaximized)return "MAP UNAVAILABLE";
            surface.Maximize();
            if(!DynamicMap.mapMaximized)return "MAP UNAVAILABLE";
            var zone=new GameObject("AC-91 waypoint",typeof(RectTransform),typeof(Image),typeof(RoutePicker)){layer=5};
            var rect=(RectTransform)zone.transform;
            rect.SetParent(surface.mapBackground.transform,false);
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;
            rect.offsetMin=rect.offsetMax=Vector2.zero;
            zone.GetComponent<Image>().color=Color.clear;
            var picker=zone.GetComponent<RoutePicker>();
            picker.aircraft=ship;picker.map=surface;picker.opened=Time.frameCount;
            var notice=new GameObject("Plot leg",typeof(RectTransform),typeof(Image)){layer=5};
            var bar=(RectTransform)notice.transform;
            bar.SetParent(rect,false);bar.anchorMin=new Vector2(.08f,.94f);bar.anchorMax=new Vector2(.92f,.99f);
            bar.offsetMin=bar.offsetMax=Vector2.zero;
            notice.GetComponent<Image>().color=new Color(.01f,.025f,.02f,.9f);
            var legend=new GameObject("Legend",typeof(RectTransform),typeof(TextMeshProUGUI)){layer=5};
            var text=legend.GetComponent<TextMeshProUGUI>();
            var area=text.rectTransform;
            area.SetParent(bar,false);area.anchorMin=Vector2.zero;area.anchorMax=Vector2.one;
            area.offsetMin=area.offsetMax=Vector2.zero;
            text.raycastTarget=false;text.font=TMP_Settings.defaultFontAsset;
            text.enableAutoSizing=true;text.fontSizeMin=10;text.fontSizeMax=20;
            text.alignment=TextAlignmentOptions.Center;text.color=new Color(.65f,1,.65f);
            text.text="AC-91   /   CLICK TO MARK WAYPOINT     •     CLOSE MAP TO CANCEL";
            return "MARK WAYPOINT";
        }
        bool Ready=>map&&DynamicMap.mapMaximized&&aircraft&&aircraft.Active&&
            GameManager.IsLocalAircraft(aircraft.plane)&&aircraft.LiveCrew;
        void LateUpdate(){if(!Ready)Destroy(gameObject);}
        void OnDisable(){if(aircraft)Destroy(gameObject);}
        public void OnPointerClick(PointerEventData e)
        {
            if(!Ready||Time.frameCount<=opened||e.button!=PointerEventData.InputButton.Left||
                e.dragging||(e.pressPosition-e.position).sqrMagnitude>=100||!map.TryGetCursorCoordinates(out var mark))return;
            if(!aircraft.SetFix(mark,"MARK"))return;
            e.Use();Destroy(gameObject);map.Minimize();
        }
    }

    public sealed partial class Palisade
    {
        internal bool directTo,hasFix,liftHold;
        internal GlobalPosition fix;
        string fixName;
        float routeFloor,probeAfter;
        bool OnLeg=>guided&&directTo;
        bool OnLiftSpeed=>guided&&liftHold&&!turning;
        internal bool DirectorTraffic=>Receiving(bays[0])||Receiving(bays[1])||supply?.DonorId>0;
        Vector3 Leg=>Flat(fix.ToLocalPosition()-transform.position);
        internal void CaptureOrbit(Vector3 along)
        {
            var right=Vector3.Cross(Vector3.up,Flat(along).normalized);
            station=(transform.position+OrbitSign*OrbitRadius*right).ToGlobalPosition();
        }
        internal bool SetFix(GlobalPosition mark,string name)
        {
            var settings=LevelInfo.i?LevelInfo.i.LoadedMapSettings:null;
            var p=mark.AsVector3();
            if(settings&&settings.MapSize.x>0&&settings.MapSize.y>0&&
                (Abs(p.x)>settings.MapSize.x*.5f||Abs(p.z)>settings.MapSize.y*.5f))return false;
            directTo=false;hasFix=true;fix=mark;fixName=name;nextPage=0;
            return true;
        }
        internal string NearestFix()
        {
            if(!plane.NetworkHQ||!plane.NetworkHQ.TryGetNearestAirbase(transform.position,out var field)||!field||!field.center)
                return "NO FRIENDLY FIELD";
            return SetFix(field.center.position.ToGlobalPosition(),"BASE")?"BASE MARKED   PRESS DIRECT":"BASE OUTSIDE MAP";
        }
        internal string Direct()
        {
            if(OnLeg){directTo=false;return "TRACK HOLD";}
            if(!hasFix||Leg.sqrMagnitude<1000*1000)return "MARK A WAYPOINT OVER 1 KM AWAY";
            if(plane.radarAlt<=60||!Powered)return "DIRECTOR UNAVAILABLE";
            if(DirectorTraffic)return "LIFT ACTIVE   HOLD COURSE";
            Guide(false);directTo=true;probeAfter=0;routeFloor=0;
            course=Repeat(Azimuth(Leg),360);
            return "DIRECT TO "+fixName;
        }
        void TrackWaypoint(Vector3 velocity)
        {
            var delta=Leg;
            if(delta.sqrMagnitude<1000*1000)
            {
                directTo=false;hasFix=false;
                course=Repeat(Azimuth(velocity),360);
                return;
            }
            course=Repeat(Azimuth(delta),360);
            if(Time.time>=probeAfter)
            {
                probeAfter=Time.time+.75f;
                routeFloor=Min(14000,PathFloor(Flat(velocity).normalized));
            }
        }
        internal string SetDirectorMode(int mode)
        {
            if(mode==0)
            {
                guided=directTo=liftHold=false;
                return "MANUAL FLIGHT";
            }
            if(plane.radarAlt<=60)return "CLIMB ABOVE 60 M";
            if(!Powered)return "DIRECTOR NO POWER";
            if(mode==1)
            {
                Guide(false);
                return "TRACK HOLD";
            }
            if(mode==4)
            {
                if(OnLiftSpeed){liftHold=false;return "CRUISE SPEED";}
                if(Receiving(bays[0])||Receiving(bays[1]))return "LOWER BAY RECOVERY";
                Guide(false);liftHold=true;return "LIFT HOLD   324 KM/H";
            }
            if(DirectorTraffic)return "LIFT ACTIVE   HOLD COURSE";
            leftOrbit=mode==2;
            Guide(true);
            return leftOrbit?"LEFT ORBIT":"RIGHT ORBIT";
        }
        bool DirectorAdjustable(int index)
        {
            if(!guided||index<0||index>2)return false;
            if(index==0)return !DirectorTraffic;
            if(index==1)return true;
            return !OnLiftSpeed&&!Receiving(bays[0])&&!Receiving(bays[1]);
        }
        internal string DirectorDial(int index,int step)
        {
            if(!guided)return "ENGAGE TRACK OR ORBIT";
            if(!DirectorAdjustable(index))return "LIFT MANAGED";
            if(index==0&&turning)
            {
                float requested=Clamp(OrbitRadius+step*500,MinOrbit,MaxOrbit);
                if(requested!=OrbitRadius)
                {
                    OrbitRadius=requested;
                    CaptureOrbit(plane.rb.linearVelocity);
                }
                return "ORBIT "+(OrbitRadius*.001f).ToString("F1")+" KM";
            }
            if(index==0)
            {
                if(step!=0)directTo=false;
                course=Repeat(course+step*5,360);return "TRACK "+Compass(course).ToString("000")+"°";
            }
            if(index==1)
            {
                targetAltitude=Clamp(Round(targetAltitude*.01f)*100+step*100,650,8000);
                return "ALTITUDE "+RoundToInt(Height(targetAltitude))+(Metric?" M":" FT");
            }
            targetSpeed=Clamp(targetSpeed+step*5,100,178);
            return "AIRSPEED "+RoundToInt(SpeedUnits(targetSpeed))+(Metric?" KM/H":" KT");
        }
    }
}
