using System;
using System.Linq;
using UnityEngine;
using Mirage;
using NuclearOption.Networking;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    internal static partial class DeckLink
    {
        static DeckReply waiting;
        static Aircraft leaving;
        static float waitUntil;
        static void RefuseLink(string reason)
        {
            connected=false;accepted=default;connectAt=Time.unscaledTime+20;
            pending.Clear();waiting=default;leaving=null;
            if(status!=reason)Operations.Message(reason);
            status=reason;
        }
        static void Reply(INetworkPlayer sender,DeckReply m)
        {
            if(!Client||!Allowed||!pending.TryGetValue(m.sequence,out var r)||r.order!=m.order)return;
            pending.Remove(m.sequence);
            if(m.version!=Protocol.Version)
            {
                RefuseLink("Requires the same Palisade version");return;
            }
            if(m.denial==Protocol.CatalogueError||!Protocol.Matches(r.catalogue)||
                m.order==Order.Connect&&m.denial==null&&m.catalogue!=r.catalogue)
            {
                RefuseLink(Protocol.CatalogueError);return;
            }
            lastAck=Time.unscaledTime;
            if(!string.IsNullOrEmpty(m.denial))
            {
                if(m.order==Order.Connect){RefuseLink(m.denial);return;}
                if(m.order==Order.Secure)leaving=null;
                bool guest=m.order==Order.Recover||m.order==Order.HandFly||m.order==Order.Redeploy;
                // The caller can have changed aircraft since sending the order.
                // Keep automatic approach retries and map requests silent.
                if(r.order==Order.Dispatch||r.order==Order.DeployAll||r.order==Order.StopDeployment||
                    r.order==Order.Recall||r.order==Order.Cancel||
                    r.order==Order.WaveOff||r.order==Order.Recover||r.order==Order.Redeploy||r.order==Order.Secure)
                {
                    var ship=Palisade.Fleet.FirstOrDefault(x=>x&&x.plane&&x.plane.NetId==r.unit);
                    bool visiting=ship&&Arrival.lane?.ship==ship&&Arrival.plane&&GameManager.IsLocalAircraft(Arrival.plane);
                    if(ship&&(visiting||GameManager.IsLocalAircraft(ship.plane)))ship.Indicate(Fx.Reject);
                }
                Operations.Message(guest?ApproachCue.GuestStatus(m.denial):m.denial);return;
            }
            if(m.order==Order.Secure)
            {
                if(Operations.Local(out var owner))
                {
                    var p=Palisade.Friendly(owner.HQ).FirstOrDefault(s=>s.plane.NetId==m.unit);
                    Bay.SeatToMap(owner,leaving,p?p.plane:null);
                }
                leaving=null;return;
            }
            if(m.order==Order.Connect){accepted=m.catalogue;connected=true;status=null;return;}
            if(m.order==Order.Patrol||m.order==Order.Seat||m.order==Order.Fly)
            {
                waiting=m;waitUntil=Time.unscaledTime+12;
                ResolveReply();return;
            }
            if(m.order==Order.Dispatch)Operations.Message("Launch accepted");
            if(m.order==Order.DeployAll||m.order==Order.StopDeployment)
                Operations.Message((m.lane==0?"Port":"Starboard")+(m.order==Order.DeployAll?" deployment started":" deployment cancelled"));
            if(m.order==Order.Recall||m.order==Order.Recover||m.order==Order.HandFly)
                Operations.Message("Clearance received");
        }
        static void ResolveReply()
        {
            if(waiting.unit==0||!Operations.Local(out var player))return;
            if(waitUntil<Time.unscaledTime)
            {
                waiting=default;
                Operations.Message("Flight assignment expired");return;
            }
            var ship=Palisade.Friendly(player.HQ).FirstOrDefault(s=>s.plane.NetId==waiting.unit);
            if(!ship||!ship.linked)return;
            switch(waiting.order)
            {
                case Order.Patrol:Operations.Started(ship,true);break;
                case Order.Fly:
                    if(player.Aircraft!=ship.plane)return;
                    Operations.Started(ship,false);break;
                case Order.Seat:
                    if(waiting.lane>1)break;
                    var b=ship.bays[waiting.lane];
                    if(!player.Aircraft&&b.pilot!=player)return;
                    if(player.Aircraft){Arrival.Launched(b,player.Aircraft);Operations.FlightView();Operations.Hide();}
                    else Operations.ViewLift(b);
                    break;
            }
            waiting=default;
        }
        static void Snapshot(INetworkPlayer sender,DeckFrame m)
        {
            if(!Client||!Allowed||!connected||!Operations.Local(out var player))return;
            if(m.catalogue!=accepted||!Protocol.Matches(m.catalogue)){RefuseLink(Protocol.CatalogueError);return;}
            var ship=Palisade.Fleet.FirstOrDefault(x=>x&&x.plane&&x.plane.NetworkHQ==player.HQ&&x.plane.NetId==m.unit);
            if(!ship||ship.plane.IsServer||ship.bays[0]==null)return;
            lastAck=Time.unscaledTime;
            Apply(ship,m);
        }
        internal static bool Valid(LaneInfo f)=>Prepare(f,null,out _,out _);
        // Validate both sides before changing the ship. Keep the existing
        // layout and launch copy across movement-only snapshots.
        static bool Prepare(LaneInfo f,Bay bay,out bool setup,out Sortie sortie)
        {
            setup=false;sortie=null;
            if(f.manifest==null||f.manifest.Length>Berths.Limit||f.stage>Stage.Depart||f.mode>63||
                f.slot>f.manifest.Length||(f.mask>>f.manifest.Length)!=0||f.choice>=Wing.Types.Length||
                !(f.fuel>=0&&f.fuel<=500000&&f.stores>=0&&f.stores<=24000))return false;
            setup=bay==null||!Berths.Same(bay.manifest,f.manifest);
            if(setup&&!Berths.Valid(f.manifest))return false;
            bool batch=(f.mode&Protocol.Batch)!=0;
            if(batch&&(f.stage<Stage.Traverse||f.stage>Stage.Seal||f.mask==0||f.player!=0||f.guest!=0))return false;
            if(f.stage==Stage.Stowed)return f.slot==0&&f.kit==0&&f.custom==null;
            if(f.stage==Stage.Standby)return f.slot==0&&f.player==0&&f.guest==0&&f.kit==0&&f.custom==null&&
                f.depth==0&&f.index==0&&f.time<=Bay.ReadyWindow*10&&(f.time==0||f.open==255);
            if(f.slot==0||f.manifest[f.slot-1].kind!=f.choice)return false;
            bool loaded=(f.mask&(1u<<(f.slot-1)))!=0;
            if(f.stage>=Stage.Approach&&loaded)return false;
            if(batch)
            {
                var booked=f.manifest[f.slot-1];
                if(f.stage>Stage.Hold?loaded:f.kit!=booked.kit||!Presets.Same(f.custom,booked.custom))return false;
            }
            if(f.stage<Stage.Traverse||f.stage>Stage.Hold)return f.kit==0&&f.custom==null;
            if(!loaded)return false;
            var d=Wing.Type(f.choice);
            var existing=bay?.plan;
            if(existing!=null&&existing.type==d&&existing.profile==f.kit&&existing.error==null&&
                (f.kit==Presets.Custom?Presets.Same(existing.spec,f.custom):f.custom==null))
            {
                sortie=existing;
                return true;
            }
            if(!ValidKit(d,null,f.kit,f.custom))return false;
            if(bay==null)return true;
            sortie=new Sortie(d,bay.carrier.NetworkHQ,f.kit,f.custom);
            return sortie.error==null;
        }
        internal static void Apply(Palisade ship,DeckFrame m)
        {
            if(!Protocol.Matches(m.catalogue))return;
            if(ship.linked&&unchecked((int)(m.tick-ship.frame))<=0)return;
            if(!(m.ammo>=0&&m.ammo<=24000&&m.available>=0&&m.available<=500000)||
                !Prepare(m.left,ship.bays[0],out bool portChanged,out var portFlight)||
                !Prepare(m.right,ship.bays[1],out bool starChanged,out var starFlight))return;
            ship.frame=m.tick;ship.linked=true;ship.receivedAt=Time.unscaledTime;
            if(m.issued>ship.issuedFuel&&m.issued<10000000)
            {
                if(ship.plane.LocalSim)ship.plane.UseFuel(m.issued-ship.issuedFuel);
                ship.issuedFuel=m.issued;
            }
            ship.sponsor=PlayerById(m.sponsor);
            ship.magazine=m.ammo;ship.hostFuel=Clamp(m.available,0,500000);
            ship.cover=(m.flag&4)!=0;
            ship.patrolMode=(PatrolMode)m.patrolMode;
            CramBattery.Display(ship,m.guns);
            LaserBattery.Mirror(ship,m.laserTarget,m.laserMode);
            ship.supply?.Receive(m.donor,m.supply);
            if(!ship.plane.LocalSim)
            {
                ship.ownerPower=(m.flag&128)==0;ship.SetGenerators((m.flag>>3)&15);
                ship.guided=(m.flag&1)!=0;ship.turning=(m.flag&2)!=0;
                ship.station=m.station;
                // Preserve both approach directions without a second station
                // in the frame. The orbit centre is on the inside of the turn.
                if(ship.guided&&ship.turning)
                {
                    var radial=Vector3.ProjectOnPlane(ship.station.ToLocalPosition()-ship.transform.position,Vector3.up);
                    ship.leftOrbit=Vector3.Dot(radial,ship.transform.right)<0;
                    ship.OrbitRadius=Clamp(radial.magnitude,Palisade.MinOrbit,Palisade.MaxOrbit);
                }
                ship.course=m.course;ship.targetSpeed=m.speed;ship.targetAltitude=m.alt;
            }
            ship.bays[0].Mirror(m.left,portChanged,portFlight);
            ship.bays[1].Mirror(m.right,starChanged,starFlight);
        }
    }

    public sealed partial class Palisade
    {
        internal uint frame;
        internal bool linked;
        internal float receivedAt;
        internal void DropLink()
        {
            if(!linked)return;
            linked=false;
            if(plane)supply?.Receive(0,0);
            foreach(var b in bays)b?.DropRemotePilot();
        }
        internal void CheckLink()
        {
            if(!linked||plane.IsServer)return;
            if(!DeckLink.CanRequest||Time.unscaledTime-receivedAt>6||
                !Operations.Local(out var p)||p.HQ!=plane.NetworkHQ)DropLink();
        }
    }
    internal sealed partial class Bay
    {
        internal bool Coupled=>flyingIn;
        internal uint companion;
        Aircraft FindFlight(uint id)
        {
            if(id==0)return null;
            foreach(var a in carrier.NetworkHQ.GetActiveAircraft(false))
                if(a&&a.NetId==id)return a;
            return null;
        }
        // A lost mod link must never turn a crewed aircraft loose inside
        // the sealed hangar. The local accumulator can complete one stroke
        // while the host independently retires the idle reservation.
        internal bool backupLower;
        uint releasedGuest;
        internal void DropRemotePilot()
        {
            if(backupLower)return;
            ClearBatch();
            if(guest&&guest.LocalSim&&stage>=Stage.Capture)releasedGuest=guest.NetId;
            if(stage>=Stage.Hoist&&latch&&guest&&guest.LocalSim&&!guest.disabled&&carrier&&carrier.rb)
            {
                backupLower=true;emergency=true;blocked=false;duration=0;
                message="Deck link lost";state="EVACUATE";stage=Stage.Depart;
                return;
            }
            if(stage>=Stage.Approach)Unhook(stage>=Stage.Capture);
            pilot=null;plan=null;stage=Stage.Stowed;
        }
        void BackupStep(float dt)
        {
            if(stage==Stage.Depart)
            {
                duration+=dt;
                if(guest&&guest.LocalSim&&!guest.disabled&&latch)
                {
                    open=MoveTowards(open,1,dt/DoorTime);
                    if((depth<1||!AnchorSettled)&&duration<14)return;
                    if(!guest.Ignition&&guest.Identity.HasAuthority)guest.CmdToggleIgnition();
                    ReleaseGuest();
                }
                else{Unhook(false);stage=Stage.Return;}
            }
            depth=MoveTowards(depth,0,dt/EmptyTravel);
            if(depth<=0)open=MoveTowards(open,0,dt/DoorTime);
            if(open<=0)
            {
                index=0;slot=-1;stage=Stage.Stowed;
                backupLower=false;state=stock>0?"STOWED":"EMPTY";
            }
        }
        void FinishMirroredGuest(bool push)
        {
            Unhook(push&&stage>=Stage.Capture);
            guest=null;flyingIn=false;
        }
        void FollowMirroredGuest(Aircraft a,bool couple,Stage before)
        {
            guest=a;
            if(!a.LocalSim||!a.Player||!GameManager.IsLocalAircraft(a)||!a.pilots[0]||a.disabled)
            {
                // A captain can see whether the other pilot has coupled.
                // Only the owner may inject flight inputs.
                flyingIn=couple;
                return;
            }
            if(director==null)director=new Approach(this,a.pilots[0]);
            if(couple&&(!flyingIn||controls!=this))Couple();
            if(stage>=Stage.Capture&&!Suspended.Contains(a))
            {
                restore=!a.simplePhysics;
                Suspended.Add(a);
                if(restore)a.SetSimplePhysics();
            }
        }
        internal void Mirror(LaneInfo f,bool setup,Sortie flight)
        {
            if(backupLower)return;
            // Delayed snapshots of a cancelled pickup cannot re-attach the
            // pilot after separation. A new approach starts with clearance.
            if(releasedGuest!=0&&releasedGuest==f.guest&&f.stage>=Stage.Capture)return;
            releasedGuest=0;
            var before=stage;
            if(before>=Stage.Approach&&(f.stage<Stage.Approach||guest&&guest.NetId!=f.guest))
                FinishMirroredGuest(f.stage==Stage.Return&&(f.mode&8)!=0);
            if(setup)LoadPlan(f.manifest);
            for(int i=0;i<capacity;i++)
            {
                bool loaded=(f.mask&(1u<<i))!=0;
                if(loaded!=Loaded(i))SetLoaded(i,loaded);
            }
            if(choice!=f.choice)Focus(f.choice);
            emergency=(f.mode&16)!=0;blocked=(f.mode&4)!=0;fuelTransferred=f.fuel;ordnance=f.stores;
            if(before!=Stage.Capture&&f.stage==Stage.Capture)strength=0;
            slot=f.slot-1;stage=f.stage;message=f.notice;
            deployment=(f.mode&Protocol.Batch)!=0?f.mask:0;
            open=f.open/255f;depth=f.depth/255f;index=f.index/255f;
            duration=f.time*.1f;park=(f.mode&1)!=0;
            pilot=DeckLink.PlayerById(f.player);automatic=f.player==0;
            companion=f.recall;
            plan=flight;
            if(stage>=Stage.Approach)
            {
                var a=FindFlight(f.guest);
                if(a)FollowMirroredGuest(a,(f.mode&2)!=0,before);
            }
            else guest=null;
            switch(stage)
            {
                case Stage.Traverse:state="INDEXING";break;
                case Stage.Lower:state="LOWERING";break;
                case Stage.Hold:state="HOLD";break;
                case Stage.Return:state="RETURN";break;
                case Stage.Seal:state=Deploying||open>=1?"RESETTING":"SECURING";break;
                case Stage.Standby:state=duration>0?"OPEN":"CLOSING";break;
                case Stage.Approach:state=depth>=1?"READY":open>0?"EXTENDING":"INBOUND";break;
                case Stage.Capture:state="CATCH";break;
                case Stage.Hoist:state="HOISTING";break;
                case Stage.Depart:state=Retracting?"RETRACT":Evacuating?"EVACUATE":"LOWERING";break;
                case Stage.Inside:state="READY";break;
                case Stage.Service:state=park?"DOCKED":"SERVICE";break;
                default:state=stock>0?"STOWED":"EMPTY";break;
            }
            Paint();
        }
    }
}
