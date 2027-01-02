using System.Collections.Generic;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal readonly Dictionary<string,Transform> actuators=new Dictionary<string,Transform>();
        readonly Dictionary<string,Vector3> homes=new Dictionary<string,Vector3>();
        string lastPressed;
        float pressedUntil,testUntil;
        internal int flood;
        Light taskLamp;
        NavLights navigation;
        void LinkMotion()
        {
            const string prefix="Cabin / Motion ";
            foreach(var p in pieces)
            {
                if(!p||!p.name.StartsWith(prefix))continue;
                string id=p.name.Substring(prefix.Length);
                actuators.Add(id,p.transform);
                homes.Add(id,p.transform.localPosition);
            }
            navigation=plane.GetComponent<NavLights>();
        }
        void Pulse(string id)
        {
            lastPressed=id;
            pressedUntil=Time.unscaledTime+.19f;
        }
        internal void MoveSwitches()
        {
            if(!internalView||!bound)
            {
                if(taskLamp)taskLamp.enabled=false;
                return;
            }
            bool lit=flood>0&&!plane.disabled&&plane.GetPowerSupply()&&plane.GetPowerSupply().GetPowerAvailable()>.001f;
            if(lit&&!taskLamp)
            {
                var socket=new GameObject("AC-91 / panel flood");
                socket.transform.SetParent(plane.cockpit.transform,false);
                socket.transform.position=transform.TransformPoint(new Vector3(-.44f,5.63f,66.41f));
                socket.transform.rotation=transform.rotation*Quaternion.Euler(53,0,0);
                taskLamp=socket.AddComponent<Light>();
                taskLamp.type=LightType.Spot;
                taskLamp.shadows=LightShadows.None;
                taskLamp.innerSpotAngle=68;taskLamp.spotAngle=124;taskLamp.range=2.25f;
                taskLamp.color=new Color(1f,.88f,.72f);
            }
            if(taskLamp){taskLamp.enabled=lit;taskLamp.intensity=(flood==1?.7f:2.1f)*(goggles?.66f:1);}
            bool pressed=pressedUntil>Time.unscaledTime;
            float dt=Min(Time.unscaledDeltaTime,.1f);
            foreach(var entry in actuators)
            {
                var id=entry.Key;
                var t=entry.Value;
                if(!t)continue;
                if(id.StartsWith("cmd")||id.StartsWith("pad"))
                {
                    var v=id.StartsWith("cmd")?terminalFace:padFace;
                    t.localPosition=Vector3.MoveTowards(t.localPosition,homes[id]+v*Vector3.forward*(pressed&&lastPressed==id?.0052f:0),dt*.095f);
                    continue;
                }
                if(id.StartsWith("guard")||id.StartsWith("start")||id.StartsWith("dial"))
                {
                    bool dial=id.StartsWith("dial"),fuel=id.StartsWith("start");
                    int n=id[id.Length-1]-'0';
                    var rot=dial?padFace:fuel?overhead:terminalFace;
                    bool on=!dial&&(fuel?!Cut(n):n==0?WeaponsArmed:n==1?GunsEnabled:n==2?LaserEnabled:VlsEnabled);
                    var turn=Quaternion.AngleAxis(dial?dialTurn[n]:on?72:0,rot*(dial?Vector3.forward:Vector3.right));
                    t.localRotation=Quaternion.RotateTowards(t.localRotation,turn,dt*725);
                    continue;
                }
                if(id.StartsWith("key")||id.StartsWith("page")||id.StartsWith("release"))
                {
                    bool push=pressed&&(id==lastPressed||lastPressed=="release"&&id.StartsWith("release"));
                    var target=homes[id]+face*Vector3.forward*(push?.0052f:0);
                    t.localPosition=Vector3.MoveTowards(t.localPosition,target,dt*.095f);
                    continue;
                }
                if(id.StartsWith("gen"))
                {
                    float pitch=Connected(id[3]-'1')?0:-.64f*Rad2Deg;
                    var rocker=Quaternion.AngleAxis(pitch,Vector3.right);
                    t.localRotation=Quaternion.RotateTowards(t.localRotation,rocker,dt*365);
                    continue;
                }
                bool up=false;
                float spin=0;
                switch(id)
                {
                    case "port1":case "port-1":spin=lane==0?-58:9;break;
                    case "starboard1":case "starboard-1":spin=lane==1?54:-11;break;
                    case "arm1":case "arm-1":up=armedUntil>Time.time;break;
                    case "hold":up=guided&&!turning;break;
                    case "orbit":up=guided&&turning;break;
                    case "nav":up=navigation&&Native.Get<bool>(navigation,"isOn");break;
                    case "rdr":up=plane.radar&&plane.radar.activated;break;
                    case "iff":up=ident;break;
                    case "sys":up=page==2;break;
                    case "bay":up=pressed&&lastPressed==id;break;
                    case "test":up=testUntil>Time.time;break;
                    case "brt":spin=(1-brightness)*195-114;break;
                    case "flood":spin=55-flood*57;break;
                    case "flare":up=pressed&&lastPressed==id;break;
                    case "ew":up=plane.countermeasureManager.activeIndex.GetValueOrDefault()>0;break;
                }
                var rotation=up?Quaternion.AngleAxis(72,Vector3.right):Quaternion.AngleAxis(spin,face*Vector3.forward);
                t.localRotation=Quaternion.RotateTowards(t.localRotation,rotation,dt*725);
            }
        }
        string Flare()
        {
            var c=plane.countermeasureManager;
            if(c==null||!c.TryGetFlareEjector(out var eject)||eject.GetAmmo()<=0)return "FLARES EMPTY";
            c.PopFlares();
            return "IR FLARES";
        }
        string ChangeCM()
        {
            var c=plane.countermeasureManager;
            if(c==null||c.StationCount==0)return "NO COUNTERMEASURES";
            if(c.StationCount==1)return "ONE COUNTERMEASURE FITTED";
            c.NextCountermeasure();
            return "COUNTERMEASURE "+(c.activeIndex.GetValueOrDefault()+1);
        }
    }
}
