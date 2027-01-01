using HarmonyLib;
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
            h.Patch(AccessTools.DeclaredMethod(typeof(WeaponStation),"LaunchMount"),
                prefix:new HarmonyMethod(typeof(Vls),nameof(Next)));
        }

        static void Seat(MountedMissile __instance,Aircraft __0,Hardpoint __1)
        {
            if(!Plugin.IsOurs(__0)||__1?.transform==null||!__1.transform.TryGetComponent<VlsCell>(out var cell))return;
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
            Set(__instance,"railDelay",.25f);
            Set(__instance,"railSpeed",30f);
            Set(__instance,"railLength",18f);
            // Keep each pattern diagonal and alternate sides for common
            // weapons. The station sorter mixes priority with range from CG.
            int rank=(cell.slot*5)&15;
            __instance.priority=8*(1+4*rank+2*(cell.bank&1)+cell.bank/2);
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
            if(cell&&__instance.GetAmmoLoaded()>0)
            {
                cell.Stop();
                __instance.transform.rotation=cell.transform.rotation;
            }
        }

        // The game combines pylon and VLS rounds of the same type in one
        // station. A torn pylon must not consume the trigger press or stall
        // the cursor in front of intact rounds. Use the same rule on peers.
        static bool Next(WeaponStation __instance,Unit __0,ref int ___weaponIndex)
        {
            if(!(__0 is Aircraft a)||!Plugin.IsOurs(a)||__instance.Cargo)return true;
            var weapons=__instance.Weapons;
            while(___weaponIndex>=0&&___weaponIndex<weapons.Count)
            {
                var weapon=weapons[___weaponIndex];
                if(weapon&&(!(weapon is MountedMissile)||weapon.IsAttached()&&weapon.GetAmmoLoaded()>0))
                    return true;
                ___weaponIndex++;
            }
            return false;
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
        MountedMissile round;
        Aircraft carrier;
        float azimuth;

        internal void Eject(Aircraft owner,MountedMissile missile,Unit target)
        {
            carrier=owner;
            round=missile;
            round.transform.rotation=transform.rotation;
            azimuth=0;
            if(target&&owner.NetworkHQ&&owner.NetworkHQ.TryGetKnownPosition(target,out var point))
            {
                var local=owner.transform.InverseTransformDirection(point.ToLocalPosition()-transform.position);
                azimuth=Mathf.Clamp(Mathf.Atan2(local.x,local.z)*Mathf.Rad2Deg,-90,90);
            }
            enabled=true;
            VlsArt.Release(owner,bank,slot);
        }

        void LateUpdate()
        {
            if(!carrier||!round||!round.gameObject.activeInHierarchy){Stop();return;}
            float travel=Vector3.Distance(round.transform.position,transform.position);
            if(travel<=7)return;
            float bend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(7,14,travel));
            round.transform.rotation=carrier.transform.rotation*Quaternion.Euler(-90+70*bend,azimuth*bend,0);
        }

        internal void Stop()
        {
            enabled=false;carrier=null;round=null;
        }
    }
}
