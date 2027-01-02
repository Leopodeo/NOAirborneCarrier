using System;
using System.Linq;
using UnityEngine;
using NuclearOption.Networking;
using static UnityEngine.Mathf;
using U=UnityEngine.Object;

namespace AirborneCarrier
{
    public sealed partial class Palisade
    {
        internal float magazine=24000;
        internal float issuedFuel;
        // The native tanks draw on their simulating peer. A running total
        // lets the aircraft owner account for a missing or repeated frame.
        internal void IssueFuel(float kg)
        {
            if(kg>0&&plane&&plane.UseFuel(kg))
            {
                issuedFuel+=kg;
                if(!plane.LocalSim)pilotFuel=Max(0,pilotFuel-kg);
            }
        }
    }

    internal sealed partial class Bay
    {
        void Replenish()
        {
            ServiceGuest(ship,guest,label,guest.LocalSim||Time.unscaledTime-sampleTime<4,
                guest.LocalSim?guest.GetFuelQuantity():arrivalFuel,out message,out fuelTransferred,out ordnance);
        }
        internal static void ServiceGuest(Palisade ship,Aircraft a,string label,bool measured,float start,
            out string message,out float fuelTransferred,out float ordnance)
        {
            var carrier=ship.plane;
            message=null;fuelTransferred=ordnance=0;
            float capacity=a.GetFuelTanks().Sum(t=>t?t.GetCapacity():0);
            float request=Max(0,capacity*a.fuelLevel-start);
            if(!measured)message="Fuel reading unavailable";
            else if(request>0&&ship.AvailableFuel-request<15000)message="Carrier fuel reserve";
            else if(request>0)
            {
                a.Refuel(carrier);
                fuelTransferred=Max(0,a.GetFuelQuantity()-start);
                ship.IssueFuel(fuelTransferred);
                if(fuelTransferred+1<request)message="Fuel system damaged";
            }
            // Conventional munitions consume both carrier stocks and the pilot's
            // allocation. The game's Rearm event also services countermeasures.
            float cost=0;
            var player=a.Player;
            int[] supply=new int[a.weaponStations.Count];
            // The game's rearm handler reads the first weapon of each station.
            if(a.weaponStations.Any(s=>s.Weapons.Count==0)){message=message??"Rearm unavailable";return;}
            for(int i=0;i<supply.Length;i++)
            {
                var station=a.weaponStations[i];var w=station.WeaponInfo;
                if(!w||w.cargo||w.massPerRound<=0||w.energy)continue;
                int missing=Max(0,station.FullAmmo-station.GetAmmoTotal());
                if(missing==0)continue;
                if(w.nuclear){supply[i]=-3;message=message??"Conventional stores only";continue;}
                // Free Flight allocation divided by a small gun round price can
                // exceed Int32.MaxValue. Bound quantities before conversion.
                int rounds=FloorToInt(Min(missing,(ship.magazine-ordnance)/w.massPerRound));
                if(rounds<missing)message=message??"Carrier stores low";
                if(rounds<=0){supply[i]=-1;continue;}
                if(player&&w.costPerRound>0)rounds=FloorToInt(Min(rounds,(player.Allocation-cost)/w.costPerRound));
                if(rounds<missing)message=message??"Allocation limited";
                if(rounds<=0){supply[i]=-2;continue;}
                if(!(station.Weapons[0] is MountedMissile)&&!(station.Weapons[0] is MountedUnit))
                    rounds-=rounds%station.Weapons.Count;
                if(rounds<missing)message=message??"Rearm limited";
                supply[i]=rounds;
                ordnance+=w.massPerRound*rounds;
                cost+=w.costPerRound*rounds;
            }
            if(player&&cost>0)player.AddAllocation(-cost);
            ship.magazine=Max(0,ship.magazine-ordnance);
            a.RpcRearm(new RearmEventArgs{Rearmer=carrier,Stations=supply});
            Plugin.InfoLine($"{label} / #{a.NetId} serviced / {fuelTransferred:F0} kg fuel / {ordnance:F1} kg stores");
        }
        internal static void SeatToMap(Player pilot,Aircraft a,Aircraft carrier)
        {
            if(!pilot||!pilot.IsLocalPlayer||pilot.Aircraft&&pilot.Aircraft!=a)return;
            if(a&&pilot.Aircraft==a)pilot.RemoveAircraft(a);
            Arrival.Clear();
            Operations.Hide();
            if(CameraStateManager.i&&carrier)CameraStateManager.i.SetFollowingUnit(carrier);
            if(CombatHUD.i&&CombatHUD.i.aircraft==a)CombatHUD.i.RemoveAircraft();
            var display=a?Native.Get<StatusDisplay>(a,"statusDisplay"):null;
            if(display)U.Destroy(display.gameObject);
            if(GameplayUI.i)GameplayUI.i.ShowSelectAirbase();
            pilot.ShowMap(.3f);
        }
        // The game can have a physics change queued for the next fixed
        // step when this berth becomes cargo. Keep a weak marker across
        // destruction so that callback cannot touch the retired rigidbody.
        internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Aircraft,object> Stored=
            new System.Runtime.CompilerServices.ConditionalWeakTable<Aircraft,object>();
        internal static bool StillFlying(Aircraft __instance)=>!Stored.TryGetValue(__instance,out _);
        void Secure()
        {
            var a=guest;
            var pilot=a.Player;
            StowGuest(a);
            Stored.GetOrCreateValue(a);
            // Do not return an AI airframe both to field supply and to this bay.
            if(pilot)
            {
                if(!pilot.IsLocalPlayer)pilot.RpcRemovePlayerFromAircraft();
                a.ReturnToInventory();
                if(pilot.Aircraft==a)pilot.RemoveAircraft(a);
                if(pilot.IsLocalPlayer)SeatToMap(pilot,a,carrier);
            }
            else
            {
                a.NetworkunitState=Unit.UnitState.Returned;
                a.Networkdisabled=true;
            }
            Unhook(false);
            // ReturnToInventory schedules removal after two seconds. Give
            // the remote owner's camera and HUD time to process the handoff.
            if(!pilot||pilot.IsLocalPlayer)U.Destroy(a.gameObject);
            SetLoaded(slot,true);
            recovered++;stage=Stage.Return;state="STOWING";message=type.code+" recovered";
            Plugin.InfoLine(label+" / "+message);
        }
    }
}
