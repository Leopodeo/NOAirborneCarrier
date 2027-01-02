using HarmonyLib;
using System.Collections.Generic;
using UnityEngine;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    // Keep the installed WeaponMount catalogue unchanged. Configure the
    // instantiated MountedMissile only on one of our tagged hardpoints.
    internal static class Vls
    {
        internal static bool IsCell(Weapon weapon)=>weapon&&weapon.GetComponentInParent<VlsCell>(true);

        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.DeclaredMethod(typeof(MountedMissile),"AttachToHardpoint"),
                prefix:new HarmonyMethod(typeof(Vls),nameof(Seat)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MountedMissile),"Fire"),
                prefix:new HarmonyMethod(typeof(Vls),nameof(Open)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MountedMissile),"Rearm"),
                postfix:new HarmonyMethod(typeof(Vls),nameof(Restow)));
            h.Patch(AccessTools.DeclaredMethod(typeof(MountedMissile),"ForceRemoval"),
                postfix:new HarmonyMethod(typeof(Vls),nameof(Removed)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WeaponStation),"LaunchMount"),
                prefix:new HarmonyMethod(typeof(Vls),nameof(Next)));
            h.Patch(AccessTools.DeclaredMethod(typeof(WeaponStation),"SafetyIsOn"),
                postfix:new HarmonyMethod(typeof(Vls),nameof(CheckSelector)));
        }

        static void Seat(MountedMissile __instance,Aircraft __0,Hardpoint __1)
        {
            if(!Plugin.IsOurs(__0)||__1?.transform==null||!__1.transform.TryGetComponent<VlsCell>(out var cell))return;
            if(cell.spent)cell.Load(__0);
            // Correct each donor rail's fore/aft and hanger offsets before
            // AttachToHardpoint captures the rest position used for rearming.
            var missile=__instance.transform;
            missile.SetPositionAndRotation(cell.transform.position,cell.transform.rotation);
            // External ARAD and AGM-99 mounts include a pylon. Inside the
            // magazine the well supports the round. None of the inert stores
            // should act as extra collision hulls on the carrier's rigidbody.
            for(var p=missile.parent;p&&p!=cell.transform;p=p.parent)
                if(p.TryGetComponent<MeshRenderer>(out var rail))rail.enabled=false;
            foreach(var c in missile.GetComponentsInChildren<Collider>(true))c.enabled=false;
            Set(__instance,"railDirection",MountedMissile.RailDirection.Forward);
            Set(__instance,"railDelay",VlsDrum.OpenTime);
            Set(__instance,"railSpeed",30f);
            Set(__instance,"railLength",18f);
            // Fire each of the four drums once before revisiting any of
            // them. Alternate sides when banks share a native station.
            __instance.priority=8*(1+4*cell.slot+2*(cell.bank&1)+cell.bank/2);
        }

        static void Open(MountedMissile __instance,Unit __0,Unit __1)
        {
            if(!(__0 is Aircraft a)||!Plugin.IsOurs(a)||
                __instance.GetAmmoLoaded()==0||!__instance.IsAttached())return;
            var cell=__instance.GetComponentInParent<VlsCell>(true);
            if(cell)cell.Eject(a,__instance,__1);
        }

        static void Restow(MountedMissile __instance)
        {
            if(!(__instance.attachedUnit is Aircraft a)||!Plugin.IsOurs(a))return;
            var cell=__instance.GetComponentInParent<VlsCell>(true);
            if(cell&&cell.spent&&__instance.GetAmmoLoaded()>0)
            {
                cell.Load(a);
                __instance.transform.rotation=cell.transform.rotation;
            }
        }

        // SetAmmoLevel reconstructs depleted stations on peers and on save
        // restore without calling Fire. No opening or second ammo debit here.
        static void Removed(MountedMissile __instance)
        {
            if(!(__instance.attachedUnit is Aircraft a)||!Plugin.IsOurs(a))return;
            var cell=__instance.GetComponentInParent<VlsCell>(true);
            if(!cell||cell.spent)return;
            cell.spent=true;
            if(!cell.drum)cell.drum=VlsDrum.Bind(a,cell);
            cell.drum.IndexNext();
            VlsArt.Spent(a,cell.bank,cell.slot);
        }

        // Keep native gear and ground safeties. Report a locked-out station to
        // both the game HUD and the AC-91 crew before they press the trigger.
        static void CheckSelector(WeaponStation __instance,Aircraft __0,int ___weaponIndex,ref bool __result)
        {
            if(__result||!Plugin.IsOurs(__0)||__instance.Cargo||__instance.Ammo<=0||
               !__instance.WeaponInfo||!__instance.WeaponInfo.missile||
               !__0.TryGetComponent<Palisade>(out var ship)||!ship.bound)return;
            __result=ship.NextRound(__instance,___weaponIndex)<0;
        }

        // The game combines pylon and VLS rounds of the same type in one
        // station. Keep the native fired prefix intact for partial rearming.
        // This second check also gates salvo steps already scheduled by the game.
        static bool Next(WeaponStation __instance,Unit __0,ref int ___weaponIndex)
        {
            if(!(__0 is Aircraft a)||!Plugin.IsOurs(a)||__instance.Cargo)return true;
            if(!a.TryGetComponent<Palisade>(out var ship))return true;
            var weapons=__instance.Weapons;
            int i=ship.NextRound(__instance,___weaponIndex);
            if(i<0)return false;
            if(i>___weaponIndex&&!DeckLink.Online)
            {
                var selected=weapons[i];
                for(int at=i;at>___weaponIndex;at--)weapons[at]=weapons[at-1];
                weapons[___weaponIndex]=selected;
            }
            else ___weaponIndex=i;
            return true;
        }
    }

    public sealed partial class Palisade
    {
        // An electrical interlock staggers openings in a bank. Opposite
        // banks are free to start together, even with a shared weapon type.
        readonly float[] nextHatch=new float[4];
        internal float ReserveHatch(int bank,float earliest)
        {
            float start=Mathf.Max(earliest,nextHatch[bank]);
            nextHatch[bank]=start+VlsDrum.Spacing;
            return start;
        }
    }

    // Five native hardpoints share one vertical firing port. A trigger still
    // consumes the selected native missile immediately, including its RPC.
    // Reserve its *rail* time only, so fast salvo commands neither drop rounds
    // nor interrupt a preceding ejection. Each drum has an independent clock.
    public sealed class VlsDrum:MonoBehaviour
    {
        internal const int Chambers=5,PerBank=4*Chambers;
        internal const float Step=360f/Chambers;
        internal const float OpenTime=.36f, LidClosed=1.30f, Spacing=.85f;
        const float Hold=LidClosed+.10f, Turn=2.40f;
        internal const float Cycle=Hold+Turn;
        struct Shot
        {
            public int slot;
            public float start;
            public float from;
        }
        readonly Queue<Shot> pending=new Queue<Shot>(Chambers);
        readonly VlsCell[] cells=new VlsCell[Chambers];
        Aircraft carrier;
        int bank,number;
        float ready,angle,drop,returnFrom,returnAt,returnTarget;
        bool returning,turning,restocked;
        internal float IndexAngle=>angle;
        internal float TimeToLock=>Mathf.Max(0,ready-Time.time);
        AudioSource driveSound;
        Palisade ship;
        int next;
        bool opened;
        Vector3 pivot;

        internal static VlsDrum Bind(Aircraft owner,VlsCell first)
        {
            int drum=first.slot%4;
            var points=owner.weaponManager.hardpointSets[5+first.bank].hardpoints;
            var drive=points[drum].transform.gameObject.AddComponent<VlsDrum>();
            drive.carrier=owner;
            drive.ship=owner.GetComponent<Palisade>();
            drive.bank=first.bank;
            drive.number=drum;
            drive.pivot=VlsArt.Pivot(first.bank,drum);
            for(int i=0;i<Chambers;i++)
            {
                var cell=points[drum+i*4].transform.GetComponent<VlsCell>();
                drive.cells[i]=cell;
                cell.drum=drive;
            }
            return drive;
        }

        internal float Reserve(int slot)
        {
            float now=Time.time;
            int chamber=slot/4;
            // An aircraft restored with part of its ammunition already spent
            // may need to index before its very first launch.
            float earliest=Mathf.Max(now,ready)+(next==chamber?0:Turn);
            float start=ship.ReserveHatch(bank,earliest);
            pending.Enqueue(new Shot{slot=slot,start=start,from=next*Step});
            ready=start+Cycle;
            next=(chamber+1)%Chambers;
            enabled=true;
            Advance(now);
            return start-now+OpenTime;
        }

        void Update()=>Advance(Time.time);

        void Advance(float now)
        {
            if(returning)
            {
                if(!TurnTo(returnFrom,returnTarget,now-returnAt))return;
                returning=false;
            }
            while(pending.Count>0)
            {
                var shot=pending.Peek();
                float age=now-shot.start;
                float target=Step*(shot.slot/4);
                if(age<0)
                {
                    if(shot.from!=target&&age>=-Turn)TurnTo(shot.from,target,age+Turn);
                    return;
                }
                if(!opened)
                {
                    if(turning)TurnTo(shot.from,target,Turn);
                    Pose(target);
                    Sound(Fx.Latch,.18f);
                    opened=true;
                    var cell=cells[shot.slot/4];
                    cell.released=true;
                    VlsArt.Release(carrier,bank,shot.slot);
                }
                if(age<Hold)return;
                if(!TurnTo(target,target+Step,age-Hold))return;
                pending.Dequeue();
                opened=false;
            }
            IndexNext(restocked);
            enabled=returning;
        }

        void Sound(Fx cue,float level)
        {
            if(Mechanics.Gain<=0||Assets.NoGraphics)return;
            if(!driveSound)
            {
                driveSound=Mechanics.Source(carrier,"Magazine "+(bank*4+number+1),true,14,145);
                driveSound.transform.localPosition=pivot;
            }
            Mechanics.Once(driveSound,cue,level*Mechanics.Gain,.86f);
        }

        // Retract below the rim, accelerate through the sweep, then remove
        // the last degree of backlash before lifting into the locking dogs.
        bool TurnTo(float from,float to,float elapsed)
        {
            if(!turning){turning=true;Sound(Fx.Loader,.24f);}
            float t=Mathf.Clamp01(elapsed/Turn);
            float travel=Mathf.DeltaAngle(from,to);
            float sweep=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.10f,.81f,t));
            float settle=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.81f,.91f,t));
            float stroke=Mathf.SmoothStep(0,1,Mathf.Min(t/.14f,(1-t)/.14f));
            Pose(from+travel*sweep+(sweep-settle)*Mathf.Sign(travel)*1.25f,stroke*.085f);
            if(t<1)return false;
            Pose(to);
            turning=false;
            Sound(Fx.Uplock,.20f);
            return true;
        }

        internal void IndexNext(bool animate=false)
        {
            restocked|=animate;
            if(pending.Count!=0)return;
            restocked=false;
            next=0;
            while(next<Chambers&&cells[next].spent)next++;
            next%=Chambers;
            float target=next*Step;
            // A supply load may refill several chambers in reverse order
            // in a single frame. Reserve only the final return stroke.
            returning=animate&&Mathf.Abs(Mathf.DeltaAngle(angle,target))>.01f;
            if(returning)
            {
                returnFrom=angle;
                returnTarget=target;
                returnAt=Time.time;
                ready=returnAt+Turn;
                enabled=true;
            }
            else
            {
                ready=Time.time;
                turning=false;
                Pose(target);
            }
        }

        void Pose(float degrees,float depth=0)
        {
            degrees=Mathf.Repeat(degrees,360f);
            if(angle==degrees&&drop==depth)return;
            angle=degrees;
            drop=depth;
            foreach(var cell in cells)
                if(!cell.released)Align(cell);
            VlsArt.Rotate(carrier,bank,number,angle,drop);
        }

        internal void Align(VlsCell cell)
        {
            var rotation=Quaternion.AngleAxis(angle,Vector3.up);
            var center=VlsArt.Cell(bank,cell.slot)-Vector3.up*VlsCell.Depth;
            cell.transform.SetLocalPositionAndRotation(pivot+rotation*(center-pivot)-Vector3.up*drop,
                rotation*Quaternion.Euler(-90,0,0));
        }
    }

    // The game advances a mounted round along its local forward rail each
    // frame, then spawns the networked missile with the carrier's point
    // velocity. Only change the attitude on that rail. Keep the nose upright
    // until the tail clears the well, then pitch into the free stream.
    public sealed class VlsCell:MonoBehaviour
    {
        internal const float Depth=3.1f;
        public int bank,slot;
        internal VlsDrum drum;
        internal bool spent,released;
        MountedMissile round;
        Aircraft carrier;
        float azimuth;

        internal void Load(Aircraft owner)
        {
            spent=false;
            Stop();
            if(drum)drum.IndexNext(true);
            VlsArt.Restow(owner,bank,slot);
        }

        internal void Eject(Aircraft owner,MountedMissile missile,Unit target)
        {
            carrier=owner;
            round=missile;
            spent=true;
            if(!drum)drum=VlsDrum.Bind(owner,this);
            Set(missile,"railDelay",drum.Reserve(slot));
            round.transform.rotation=transform.rotation;
            azimuth=0;
            if(target&&owner.NetworkHQ&&owner.NetworkHQ.TryGetKnownPosition(target,out var point))
            {
                var local=owner.transform.InverseTransformPoint(point.ToLocalPosition())-VlsArt.Muzzle(bank,slot);
                azimuth=Mathf.Clamp(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,-90,90);
            }
            enabled=true;
        }

        void LateUpdate()
        {
            if(!carrier||!round||!round.gameObject.activeInHierarchy){Stop();return;}
            if(!released)return;
            float travel=Vector3.Distance(round.transform.position,transform.position);
            if(travel<=7)return;
            float bend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(7,14,travel));
            round.transform.rotation=carrier.transform.rotation*Quaternion.Euler(-90+70*bend,azimuth*bend,0);
        }

        internal void Stop()
        {
            enabled=false;carrier=null;round=null;
            // A long frame can leave a round briefly on the rail after
            // indexing begins. Its socket stays fixed until it is clear.
            released=false;
            if(drum)drum.Align(this);
        }
    }
}
