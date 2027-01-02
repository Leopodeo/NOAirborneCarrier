using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static UnityEngine.Mathf;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    // One coordinator on the fuselage, four independent protected feeds. The
    // gun data host is never registered in the pilot's weapon selector. Only
    // the server creates rounds; the deck link carries presentation data.
    public sealed partial class CramBattery:MonoBehaviour
    {
        const int Drum=1500;
        internal const int Capacity=4*Drum;
        const float Traverse=205f, Elevate=165f, Depression=-8f;
        const float TrackingRange=3600f, FireRange=2350f;
        const float Pulse=.17f;

        sealed class Mount
        {
            public AeroPart section;
            public Transform foundation,ring,cradle,rotor,muzzle;
            public MeshRenderer flare;
            public AudioSource report;
            public float rest;
            internal int rounds=Drum;
            [NonSerialized] internal float yaw,tilt,goalYaw,goalTilt,spin,burst,pause,credit,glow,reportAt;
            [NonSerialized] internal Missile contact;
            [NonSerialized] internal AimSolver director;
            internal bool Working=>section&&section.hitPoints>25&&!section.IsDetached()&&muzzle;
        }
        [SerializeField] Transform[] pads;
        Mount[] mounts=Array.Empty<Mount>();
        [SerializeField] Gun reference;
        [SerializeField] AudioClip[] shots;
        Palisade ship;
        LaserBattery laser;
        BulletSim simulation;
        float nextSearch,hotUntil;
        int peerRounds=Capacity;
        readonly List<Missile> tracks=new List<Missile>(16);
        readonly RaycastHit[] blockers=new RaycastHit[24];

        internal static void Build(Encyclopedia catalogue,Dictionary<string,AeroPart> sections)
        {
            // Game-provided ammo, report and terminal effects. No stock turret,
            // weapon network registration or other airframe geometry is cloned.
            var stock=catalogue.weaponMounts.FirstOrDefault(x=>x&&x.jsonKey=="turret_30mm_rotary");
            var gun=stock&&stock.prefab?stock.prefab.GetComponentInChildren<Gun>(true):null;
            if(!gun||!gun.info||gun.info.muzzleVelocity<=0)
            {
                Plugin.Fault("AC-91 C-RAM unavailable, missing 30 mm rotary gun data");
                return;
            }
            var battery=sections["KEEL"].gameObject.AddComponent<CramBattery>();
            var host=Point(battery.transform,"AC-91 / C-RAM ammunition",Vector3.zero).gameObject;
            var data=battery.reference=host.AddComponent<Gun>();
            data.enabled=false;
            data.info=gun.info;
            data.ForceServerAuthority=true;
            data.Rearmable=false;
            CopyFields(gun,data,"impactEffectGround","impactEffectConcrete","impactEffectArmor",
                "impactEffectWater","selfDestructEffect","fireRate");
            battery.shots=Get<AudioClip[]>(gun,"fireSounds");
            battery.pads=new Transform[4];
            var art=Assets.NoGraphics?null:new Housing();
            for(int i=0;i<4;i++)
            {
                int side=i<2?-1:1;
                bool upper=(i&1)==0;
                var panel=sections["CRAM."+(i+1)];
                // The two pads lie wholly outboard of the detachable ROOT seam.
                var at=new Vector3(85*side,upper?2.22f:-1.60f,-22);
                var deck=Point(panel.transform,"AC-91 / C-RAM "+(i+1),at);
                deck.rotation=upper?Quaternion.identity:Quaternion.AngleAxis(180,Vector3.forward);
                battery.pads[i]=deck;
                var mount=new Mount{section=panel,foundation=deck,rest=upper?0:180};
                mount.ring=Joint(deck,"Bearing",Vector3.zero);
                mount.cradle=Joint(mount.ring,"Elevation",Vector3.up*1.29f);
                mount.rotor=Joint(mount.cradle,"Rotary cluster",Vector3.zero);
                mount.muzzle=Joint(mount.cradle,"Muzzle",Vector3.forward*3.47f);
                mount.ring.localRotation=Quaternion.Euler(0,mount.rest,0);
                art?.Assemble(mount);
                // A direct hit lands on the individual mount's damage section.
                var root=panel.gameObject.AddComponent<BoxCollider>();
                root.center=panel.transform.InverseTransformPoint(deck.TransformPoint(Vector3.up*.71f));
                root.size=new Vector3(2.40f,1.71f,2.38f);
                var hull=panel.GetComponentInParent<MeshCollider>(true);
                if(hull)root.sharedMaterial=hull.sharedMaterial;
                panel.mass+=1540f+Drum*data.info.massPerRound;
                panel.dragArea+=.26f;
            }
        }

        static Transform Joint(Transform parent,string name,Vector3 offset)
        {
            var node=new GameObject(name){layer=parent.gameObject.layer}.transform;
            node.SetParent(parent,false);node.localPosition=offset;
            return node;
        }

        // Unity clones scene references from the template, but the mod's
        // nested managed records are not serialized into the game build.
        // Bind to each instance's transforms and give it four fresh drums.
        void Awake()
        {
            if(pads==null||pads.Length!=4)return;
            mounts=new Mount[4];
            for(int i=0;i<4;i++)
            {
                var pad=pads[i];
                var ring=pad.Find("Bearing");
                var cradle=ring.Find("Elevation");
                var muzzle=cradle.Find("Muzzle");
                mounts[i]=new Mount{
                    foundation=pad,section=pad.GetComponentInParent<AeroPart>(true),
                    ring=ring,cradle=cradle,muzzle=muzzle,rotor=cradle.Find("Rotary cluster"),
                    flare=muzzle.GetComponent<MeshRenderer>(),report=cradle.GetComponent<AudioSource>(),
                    rest=(i&1)==0?0:180
                };
            }
        }
        void Start()
        {
            ship=GetComponent<Palisade>();
            laser=GetComponent<LaserBattery>();
            foreach(var m in mounts)
            {
                m.yaw=m.goalYaw=m.rest;
                if(m.report&&SoundManager.i)m.report.outputAudioMixerGroup=SoundManager.i.EffectsMixer;
                m.director=new AimSolver();
                Set(m.director,"rakeAmount",0f);
                Set(m.director,"simulationInterval",.14f);
            }
        }

        internal static int Rounds(Palisade p)
        {
            if(!p||!p.TryGetComponent<CramBattery>(out var b))return 0;
            if(p.plane&&!p.plane.IsServer&&DeckLink.Online)return b.peerRounds;
            int total=0;
            foreach(var m in b.mounts)if(m.Working)total+=m.rounds;
            return total;
        }
        internal static bool Firing(Palisade p)=>p&&p.TryGetComponent<CramBattery>(out var b)&&b.hotUntil>Time.time;
        internal bool ReadGun(int index,out int available,out string state)
        {
            available=0;state="FAIL";
            if(index<0||index>=mounts.Length||!ship||!mounts[index].Working)return false;
            var m=mounts[index];
            available=m.rounds;
            state=m.glow>Time.time?"FIRE":DeckLink.Client?"LINK":
                available==0?"EMPTY":!ship.GunReady(index)?"OFF":!ship.Powered?"PWR":
                ship.plane.gearDeployed||ship.plane.radarAlt<=65?"SAFE":m.contact?"TRACK":"AUTO";
            return true;
        }

        // 13 bits for available rounds; each head has 7 bits bearing,
        // 4 elevation and one activity bit. No projectile data on this link.
        internal static ulong Frame(Palisade p)
        {
            if(!p||!p.TryGetComponent<CramBattery>(out var b))return 0;
            ulong frame=(ulong)(uint)Rounds(p);
            for(int i=0;i<b.mounts.Length;i++)
            {
                var m=b.mounts[i];
                int az=RoundToInt(Repeat(m.yaw,360)*128/360)&127;
                // Reserve code 1 for an exactly level parked mount.
                int el=m.tilt<Depression*.5f?0:1+RoundToInt(Clamp01(m.tilt/88)*14);
                int active=m.Working&&m.glow>Time.time?2048:0;
                frame|=(ulong)(uint)(active|(el<<7)|az)<<(13+12*i);
            }
            return frame;
        }
        internal static void Display(Palisade p,ulong frame)
        {
            if(!p||!p.plane||p.plane.IsServer||!p.TryGetComponent<CramBattery>(out var b))return;
            b.peerRounds=Min(Capacity,(int)(frame&8191UL));
            for(int i=0;i<b.mounts.Length;i++)
            {
                var m=b.mounts[i];
                int v=(int)((frame>>(13+12*i))&4095UL);
                m.goalYaw=(v&127)*(360f/128);
                int el=(v>>7)&15;
                m.goalTilt=el==0?Depression:(el-1)*(88f/14);
                if((v&2048)!=0&&m.Working)b.PulseMount(m);
            }
        }

        bool Incoming(Missile m)
        {
            if(!m||m.disabled||!m.rb||!m.NetworkHQ||m.NetworkHQ==ship.plane.NetworkHQ||m.owner==ship.plane)return false;
            var position=m.transform.position-transform.position;
            if(position.sqrMagnitude>TrackingRange*TrackingRange||position.sqrMagnitude<145*145)return false;
            var velocity=m.rb.linearVelocity-ship.plane.rb.linearVelocity;
            float closing=-Vector3.Dot(position,velocity);
            if(closing<=0)return false;
            if(m.targetID==ship.plane.persistentID)return true;
            // Unguided rockets may be detected by the onboard radar without
            // producing a lock warning. Accept only a track crossing the wing.
            var near=transform.InverseTransformDirection(position+velocity*(closing/Max(1,velocity.sqrMagnitude)));
            return Abs(near.x)<145&&Abs(near.y)<35&&Abs(near.z)<90;
        }

        void Assign()
        {
            tracks.Clear();
            var plane=ship.plane;
            var warn=plane.GetMissileWarningSystem();
            if(warn!=null)
                foreach(var m in warn.knownMissiles)if(Incoming(m))tracks.Add(m);
            var radar=plane.radar;
            if(radar&&radar.activated&&radar.IsOperational())
                foreach(var u in radar.detectedTargets)
                    if(u is Missile m&&Incoming(m)&&!tracks.Contains(m))tracks.Add(m);

            for(int i=0;i<mounts.Length;i++)
            {
                var head=mounts[i];
                Missile chosen=null;
                float best=float.PositiveInfinity;
                if(head.Working&&head.rounds>0&&ship.GunReady(i))
                foreach(var m in tracks)
                {
                    var r=m.transform.position-head.cradle.position;
                    float dist=r.magnitude;
                    if(dist<115||Vector3.Dot(r,head.foundation.up)<-.16f*dist||
                        CrossesDeck(head.cradle.position,r))continue;
                    float closure=Vector3.Dot(plane.rb.linearVelocity-m.rb.linearVelocity,r)/Max(1f,dist);
                    float score=dist/Max(20,closure)+Vector3.Angle(r,head.cradle.forward)/Traverse;
                    if(laser&&laser.Engaging==m)score+=2.2f;
                    if(head.contact==m)score-=.4f;
                    for(int j=0;j<i;j++)if(mounts[j].contact==m)score+=3;
                    if(score<best){best=score;chosen=m;}
                }
                if(chosen==head.contact)continue;
                head.contact=chosen;
                if(chosen)
                {
                    head.director.SetTarget(plane,chosen,head.muzzle,reference.info);
                    Set(head.director,"targetVelPrev",chosen.rb.linearVelocity);
                }
            }
        }

        void FixedUpdate()
        {
            if(!ship||!ship.Active||!ship.plane.rb||!reference)return;
            var plane=ship.plane;
            bool server=plane.IsServer;
            bool allowed=ship.GunsEnabled&&ship.LiveCrew&&!plane.gearDeployed&&plane.radarAlt>65&&ship.Powered&&DeckLink.Allowed&&
                GameManager.gameResolution==GameResolution.Ongoing;
            if(server&&allowed&&Time.time>=nextSearch)
            {
                nextSearch=Time.time+.095f;
                Assign();
            }
            for(int i=0;i<mounts.Length;i++)
            {
                var mount=mounts[i];
                if(!mount.Working)continue;
                if(server)Control(mount,allowed&&ship.GunReady(i));
                else Move(mount);
            }
        }

        static void Move(Mount m)
        {
            float yaw=MoveTowardsAngle(m.yaw,m.goalYaw,Time.fixedDeltaTime*Traverse);
            float tilt=MoveTowards(m.tilt,m.goalTilt,Time.fixedDeltaTime*Elevate);
            if(yaw!=m.yaw)m.ring.localRotation=Quaternion.Euler(0,yaw,0);
            if(tilt!=m.tilt)m.cradle.localRotation=Quaternion.Euler(-tilt,0,0);
            m.yaw=yaw;m.tilt=tilt;
        }
        void Control(Mount m,bool enabledNow)
        {
            if(!enabledNow||m.rounds<=0||!Incoming(m.contact))
            {
                m.contact=null;m.goalYaw=m.rest;m.goalTilt=0;m.credit=0;
                Move(m);return;
            }
            var threat=m.contact;
            var plane=ship.plane;
            var aim=m.director.GetAimVector(out var distance);
            var inherited=plane.rb.GetPointVelocity(m.muzzle.position);
            // A local MAWS contact can precede its HQ tracking record.
            if(!(aim.sqrMagnitude>.0001f))
            {
                var offset=threat.transform.position-m.muzzle.position;
                distance=offset.magnitude;
                var v=threat.rb.linearVelocity-inherited;
                aim=offset+v*(distance/Max(50,reference.info.muzzleVelocity-Vector3.Dot(v,offset.normalized)));
            }
            var local=m.foundation.InverseTransformDirection(aim.normalized);
            m.goalYaw=Atan2(local.x,local.z)*Rad2Deg;
            m.goalTilt=Clamp(Asin(Clamp(local.y,-1,1))*Rad2Deg,Depression,88);
            Move(m);
            // Gate each round individually. An obstruction or a change of
            // target interrupts the burst immediately with no queued shots.
            if((Time.time>=m.burst&&Time.time<m.pause)||distance>FireRange||distance<115||
                Vector3.Angle(m.cradle.forward,aim)>.34f||!Clear(m,threat,distance))
            {m.credit=0;return;}
            if(m.burst<=Time.time)
            {
                m.burst=Time.time+.32f;
                m.pause=m.burst+.21f;
                m.credit=0;
            }
            m.credit+=Time.fixedDeltaTime*50f;
            int rounds=Min(m.rounds,FloorToInt(m.credit));
            m.credit-=rounds;
            if(rounds==0)return;
            if(!simulation)simulation=BulletSim.Create(plane,reference,null);
            var velocity=inherited+m.muzzle.forward*reference.info.muzzleVelocity;
            for(int i=0;i<rounds;i++)
            {
                simulation.AddBullet(m.muzzle,velocity,1.55f,3.8f,m.rounds%4==0,1.55f,
                    new Color(9.4f,3.6f,.68f),i*.02f,threat);
                m.rounds--;
            }
            m.section.ModifyMass(-rounds*reference.info.massPerRound);
            plane.NetworkHQ.missionStatsTracker?.MunitionCost(plane,rounds*reference.info.costPerRound);
            PulseMount(m);
        }

        // Instantaneous collider queries can miss an opening door over the
        // time a shell traverses the wing. Reserve the entire swept volume
        // around the pressure hull, both lifts and the aircraft below them.
        // Test in aircraft space as rounds inherit the carrier's velocity.
        static readonly Bounds bodyMask=new Bounds(new Vector3(0,0,9),new Vector3(68,31,145));
        static readonly Bounds liftMask=new Bounds(new Vector3(0,-17,1),new Vector3(68,42,61));
        bool CrossesDeck(Vector3 origin,Vector3 direction)
        {
            var ray=new Ray(transform.InverseTransformPoint(origin),transform.InverseTransformDirection(direction.normalized));
            return bodyMask.IntersectRay(ray)||liftMask.IntersectRay(ray);
        }

        bool Clear(Mount m,Missile target,float distance)
        {
            if(CrossesDeck(m.muzzle.position,m.muzzle.forward))return false;
            // Check the whole relative shot line, including our own wing,
            // guests queued for recovery, and escorts crossing the boresight.
            int hits=Physics.SphereCastNonAlloc(m.muzzle.position,.48f,m.muzzle.forward,blockers,distance,
                ~(int)PhysicsLayers.ExclusionZonesMask,QueryTriggerInteraction.Ignore);
            if(hits>=blockers.Length)return false;
            for(int i=0;i<hits;i++)
            {
                var c=blockers[i].collider;
                if(c&&!c.transform.IsChildOf(target.transform))return false;
            }
            return true;
        }

        void PulseMount(Mount m)
        {
            m.glow=hotUntil=Time.time+Pulse;
            if(!m.report||shots==null||shots.Length==0||m.reportAt>Time.time)return;
            m.reportAt=Time.time+.062f;
            var clip=shots[UnityEngine.Random.Range(0,shots.Length)];
            if(clip)m.report.PlayOneShot(clip,ship&&ship.internalView?.22f:.46f);
        }

        void LateUpdate()
        {
            if(Assets.NoGraphics||!ship)return;
            foreach(var m in mounts)
            {
                if(!m.flare)continue;
                bool firing=m.glow>Time.time&&ship.Active&&m.Working;
                m.flare.enabled=firing&&Repeat(Time.time*26,1)<.47f;
                if(!firing&&m.spin<=0)continue;
                m.spin=MoveTowards(m.spin,firing?1:0,Time.deltaTime*(firing?18:2));
                m.rotor.Rotate(0,0,m.spin*Time.deltaTime*2160,Space.Self);
            }
        }
    }
}
