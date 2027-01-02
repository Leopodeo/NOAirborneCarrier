using System;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    // One pulsed supply switches between two directors. The host chooses
    // tracks and the installed Laser handles the beam, power, hit and damage.
    // Order before the game's Laser.FixedUpdate to revoke fire in the same step
    // a missile breaks lock or the line of sight crosses the aircraft.
    [DefaultExecutionOrder(-45)]
    public sealed class LaserBattery:MonoBehaviour
    {
        enum State:byte { Off, Safe, Masked, Charging, Cooling, Auto, Locked, Firing }
        static readonly string[] labels={"OFF","SAFE","MASK","CHG","COOL","AUTO","LOCK","FIRE"};
        const float Pulse=550f,Reserve=285f,MaxRange=4950f;
        const byte Lower=8;
        [SerializeField] Laser template;
        [SerializeField] Transform dorsal,ventral;
        Palisade carrier;
        Aircraft plane;
        Laser beam;
        WeaponStation station;
        PowerSupply power;
        Missile track;
        State state;
        bool lower,firing,cooling,charging;
        float heat,scan,expiry;
        uint remoteID;
        int mounted;
        internal int Bursts{get;private set;}
        internal float Seconds{get;private set;}
        internal Missile Engaging=>state==State.Firing||state==State.Locked?track:null;
        internal float Temperature=>Clamp01(heat/1.28f);
        internal float Cooldown=>cooling?Max(0,(heat-.52f)/.55f):0;
        internal bool LowerSelected=>lower;

        internal static void Prepare(GameObject obj,Encyclopedia catalogue)
        {
            var fit=catalogue.weaponMounts.FirstOrDefault(x=>x&&x.jsonKey=="laser_CargoJet1");
            var weapon=fit&&fit.prefab?fit.prefab.GetComponentInChildren<Laser>(true):null;
            if(!weapon){Plugin.Fault("AC-91 / transport laser unavailable");return;}
            var battery=obj.AddComponent<LaserBattery>();
            battery.template=weapon;
            var bow=obj.GetComponentsInChildren<AeroPart>(true).First(p=>p.name=="BOW");
            LaserOptics.Fit(obj.transform,bow.transform,out battery.dorsal,out battery.ventral);
        }

        internal static string Status(Palisade ship)
        {
            var p=ship?ship.GetComponent<LaserBattery>():null;
            return p?labels[(int)p.state]:"OFF";
        }
        internal static uint TargetId(Palisade ship)
        {
            var p=ship?ship.GetComponent<LaserBattery>():null;
            return p&&p.Engaging?p.track.NetId:0;
        }
        internal static byte Mode(Palisade ship)
        {
            var p=ship?ship.GetComponent<LaserBattery>():null;
            return p?(byte)((int)p.state+(p.lower&&p.Engaging?Lower:0)):(byte)0;
        }
        internal static void Mirror(Palisade ship,uint id,byte mode)
        {
            var p=ship?ship.GetComponent<LaserBattery>():null;
            if(!p||!DeckLink.Client||mode>15)return;
            p.state=(State)(mode&7);
            p.lower=(mode&Lower)!=0;
            p.remoteID=p.state>=State.Locked?id:0;
            p.expiry=Time.time+.34f;
        }
        void Awake()
        {
            carrier=GetComponent<Palisade>();
            plane=GetComponent<Aircraft>();
        }
        void Mount()
        {
            // Instantiate only the live game's optical controller with its
            // particle and beam children. The housing and gimbals are ours.
            var mount=new GameObject("AC-91 / HEL optical channel");
            mount.SetActive(false);
            mount.transform.SetParent(transform,false);
            beam=Instantiate(template,mount.transform,false);
            beam.AttachToUnit(plane);
            station=new WeaponStation(plane,false,true,true,false){WeaponInfo=beam.info};
            station.Weapons.Add(beam);
            beam.SetWeaponStation(station);
            if(beam.TryGetComponent<Renderer>(out var shell))shell.enabled=false;
            if(beam.TryGetComponent<Collider>(out var col))col.enabled=false;
            // Match the native fire-damage rate to half emitter output.
            // The AC-91 has 950 kJ available, below the cargo laser's stock
            // 2,000 kJ threshold. Preserve a reserve for avionics and lifts.
            Set(beam,"power",Pulse);
            Set(beam,"minCharge",Reserve);
            Set(beam,"fireDamage",Get<float>(beam,"fireDamage")*.5f);
            Set(beam,"volume",Get<float>(beam,"volume")*.5f);
            Set(beam,"vehicularPowerSupply",false);
            beam.transform.SetPositionAndRotation(dorsal.position,dorsal.rotation);
            mount.SetActive(true);
            mounted=Time.frameCount;
        }
        void OnDisable()
        {
            Cease();
            state=State.Off;track=null;remoteID=0;
        }
        void Cease()
        {
            if(!firing)return;
            firing=false;
            if(!beam)return;
            // Native gun inputs coast for .2 s. A defensive laser must never
            // keep burning forward after a destroyed or obscured target.
            Set(beam,"fireCommanded",false);
            beam.SetTarget(null);
        }
        void Fire(Transform head)
        {
            beam.transform.SetPositionAndRotation(head.position,head.rotation);
            if(!firing)
            {
                Bursts++;
                beam.GetTheoreticalEffectiveness(track.GlobalPosition(),true);
            }
            beam.SetTarget(track);
            beam.Fire(plane,track,plane.rb.linearVelocity,station,track.GlobalPosition());
            firing=true;
            Seconds+=Time.fixedDeltaTime;
        }
        bool Incoming(Missile m)
        {
            return m&&!m.disabled&&m.rb&&m.NetworkHQ&&m.NetworkHQ!=plane.NetworkHQ&&
                m.targetID==plane.persistentID&&m.owner!=plane;
        }
        // Exclude the carrier skin, an occupied lift, escorts and terrain
        // from the optical path. Do not ignore a friendly obstruction.
        static bool Clear(Transform head,Missile m)
        {
            if(!head)return false;
            var aim=m.transform.position-head.position;
            if(Vector3.Dot(head.parent.up,aim.normalized)<-.012f)return false;
            if(!Physics.Linecast(head.position,m.transform.position,out var hit,~(int)PhysicsLayers.ExclusionZonesMask))return true;
            return hit.collider&&hit.collider.transform.IsChildOf(m.transform);
        }
        void Acquire()
        {
            var warn=plane.GetMissileWarningSystem();
            Missile best=null;
            bool underside=false,masked=false;
            float bestTime=float.PositiveInfinity;
            if(warn!=null)foreach(var m in warn.knownMissiles)
            {
                if(!Incoming(m))continue;
                var delta=m.transform.position-transform.position;
                float r=delta.magnitude;
                if(r<65||r>MaxRange)continue;
                float closing=Vector3.Dot(plane.rb.linearVelocity-m.rb.linearVelocity,delta)/r;
                if(closing<=0)continue;
                float score=r/Max(65,closing);
                if(m==track)score*=.74f;
                if(score>=bestTime)continue;
                bool under=Vector3.Dot(transform.up,delta)<0;
                if(!carrier.OpticReady(under)||!Clear(under?ventral:dorsal,m))
                {
                    if(!carrier.OpticReady(!under)||!Clear(under?dorsal:ventral,m)){masked=true;continue;}
                    under=!under;
                }
                best=m;bestTime=score;underside=under;
            }
            if(track!=best||lower!=underside)Cease();
            track=best;lower=underside;
            state=track?State.Locked:masked?State.Masked:State.Auto;
        }
        void Aim(Transform head,Missile target,bool mirror)
        {
            if(!head)return;
            Vector3 axis=target?target.transform.position-head.position:head.parent.forward+head.parent.up*.35f;
            if(axis.sqrMagnitude<.01f)return;
            Vector3 up=Abs(Vector3.Dot(axis.normalized,head.parent.up))>.99f?head.parent.forward:head.parent.up;
            var pose=Quaternion.LookRotation(axis,up);
            head.rotation=mirror&&target?pose:Quaternion.RotateTowards(head.rotation,pose,(target?155:48)*Time.fixedDeltaTime);
        }
        void Replica()
        {
            if(state>=State.Locked&&Time.time>expiry){state=State.Auto;remoteID=0;}
            track=null;
            var net=NetworkManagerNuclearOption.i;
            if(remoteID!=0&&net&&net.Client.World!=null&&net.Client.World.TryGetIdentity(remoteID,out var id)&&id)
                track=id.GetComponent<Missile>();
            if(track&&track.disabled)track=null;
        }
        void FixedUpdate()
        {
            if(!carrier||!carrier.Active||!carrier.LiveCrew||!plane.rb||!DeckLink.Allowed||
                !dorsal||!ventral||carrier.Health("BOW")<.2f||carrier.Health("KEEL")<.3f)
            {
                Cease();state=State.Off;track=null;return;
            }
            if(!power)power=plane.GetPowerSupply();
            if(!power){Cease();state=State.Off;return;}
            if(!beam){Mount();return;}
            if(Time.frameCount==mounted)return;
            bool mirror=!plane.IsServer;
            if(mirror)Replica();
            else
            {
                heat=Max(0,heat+Time.fixedDeltaTime*(firing?1:-.55f));
                cooling=heat>=(cooling?.52f:1.28f);
                charging=power.GetChargeKJ()<(charging?620:Reserve+70);
                bool safe=plane.gearDeployed||plane.radarAlt<60;
                if(!carrier.LaserEnabled||(!carrier.OpticReady(false)&&!carrier.OpticReady(true)))
                {
                    state=State.Off;track=null;scan=0;
                }
                else if(safe||charging||cooling||!carrier.Powered)
                {
                    state=safe?State.Safe:charging||!carrier.Powered?State.Charging:State.Cooling;
                    track=null;
                }
                else if(Time.time>=scan||track&&(!Incoming(track)||!carrier.OpticReady(lower)))
                {
                    Acquire();scan=Time.time+.065f;
                }
                else if(!track&&state!=State.Masked)state=State.Auto;
            }
            Aim(dorsal,lower?null:track,mirror);
            Aim(ventral,lower?track:null,mirror);
            if(!track){Cease();return;}
            var head=lower?ventral:dorsal;
            if(mirror)
            {
                if(state==State.Firing)Fire(head);
                else Cease();
                return;
            }
            if(!Incoming(track)||!Clear(head,track))
            {
                Cease();state=State.Masked;track=null;scan=0;return;
            }
            if(Vector3.Angle(head.forward,track.transform.position-head.position)>.85f)
            {
                Cease();state=State.Locked;return;
            }
            state=State.Firing;
            Fire(head);
        }
    }
}
