using System.Collections.Generic;
using Mirage;
using Mirage.Serialization;
using NuclearOption.Networking;
using UnityEngine;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // The host chooses each package from the transport's live load. UnitCargo
    // keeps the original mission manifest even after a pallet has been dropped.
    internal static class SupplyCargo
    {
        const float Magazine=24000;
        internal static bool IsDonor(Aircraft a)=>a&&a.definition&&
            (a.definition.jsonKey=="QuadVTOL1"||a.definition.jsonKey=="UtilityHelo1");

        static bool Payload(UnitDefinition d,Container sling,out bool fuel,out float kg)
        {
            fuel=false;kg=0;
            if(!d||!d.unitPrefab||!(d.mass>0&&d.mass<=10000))return false;
            var source=sling?sling.gameObject:d.unitPrefab;
            if(!source.GetComponent<Container>())return false;
            if(source.TryGetComponent<Rearmer>(out var stores))kg=Min(d.mass,stores.Capacity);
            else if(source.GetComponent<Refueler>()){fuel=true;kg=d.mass;}
            return kg>0;
        }

        static Container Suspended(Aircraft a,SlingloadHook hook)
        {
            if(!hook||!hook.IsAttached()||hook.deployState!=SlingloadHook.DeployState.Connected||
                !(hook.GetSuspendedUnit() is Container c)||!c||c.disabled||!c.IsSlung()||
                c.NetworkHQ!=a.NetworkHQ)return null;
            return c;
        }
        internal static Container Slung(Aircraft a)
        {
            if(IsDonor(a)&&!a.disabled)
                foreach(var station in a.weaponStations)
                    foreach(var weapon in station.Weapons)
                        if(weapon is SlingloadHook hook)return Suspended(a,hook);
            return null;
        }

        static CarriedUnit AtRamp(UnitCargo cargo)
        {
            if(!cargo||!cargo.IsAttached()||cargo.GetAmmoLoaded()<=0||
                Native.Get<bool>(cargo,"serverDropPending"))return null;
            var moving=Native.Get<CarriedUnit>(cargo,"currentlyDeployingUnit");
            if(moving&&moving.gameObject.activeSelf)return null;
            // Same rear-first order and tie break as RemoveUnitsWithoutDeploy.
            // Never take a tank through an intervening vehicle or wreck.
            CarriedUnit rear=null;
            foreach(var item in Native.Get<List<CarriedUnit>>(cargo,"carriedUnits"))
                if(item&&(!rear||item.transform.localPosition.z<rear.transform.localPosition.z))rear=item;
            return rear&&rear.gameObject.activeSelf&&Native.Get<float>(rear,"hitPoints")>0?rear:null;
        }

        struct Package
        {
            internal WeaponStation station;
            internal byte index;
            internal UnitCargo cargo;
            internal CarriedUnit pallet;
            internal Container sling;
            internal bool fuel;
            internal float kg;
        }
        static bool Find(Aircraft a,Palisade ship,out Package next)
        {
            next=default;
            if(!IsDonor(a)||a.disabled||!a.networked)return false;
            // A hanging load occupies the lift approach. The transport must
            // line up at the internal unloading height on a separate pass.
            bool suspended=Native.Get<Unit>(a,"slungUnit");
            // A split hold has a forward and an aft station. Once on deck
            // only the aft occupied one can discharge through the ramp.
            UnitCargo rear=null;
            float z=float.MaxValue;
            if(!suspended)
                foreach(var station in a.weaponStations)
                foreach(var weapon in station.Weapons)
                {
                    if(!(weapon is UnitCargo bay)||!bay||!bay.IsAttached()||bay.GetAmmoLoaded()<=0)continue;
                    float at=a.transform.InverseTransformPoint(bay.transform.position).z;
                    if(at<z){z=at;rear=bay;}
                }
            foreach(var station in a.weaponStations)
            for(int i=0;i<station.Weapons.Count;i++)
            {
                var weapon=station.Weapons[i];
                if(!weapon)continue;
                var cargo=weapon as UnitCargo;
                var sling=weapon is SlingloadHook hook?Suspended(a,hook):null;
                if(!sling&&(!cargo||suspended||cargo!=rear))continue;
                var pallet=cargo?AtRamp(cargo):null;
                if(cargo&&!pallet)continue;
                var d=cargo?pallet.GetDefinition():sling.definition;
                if(!Payload(d,sling,out bool fuel,out float kg))continue;
                if(ship&&(fuel?FuelRoom(ship)<1:Magazine-ship.magazine<1&&Restock(ship,null,kg)<=0))continue;
                next=new Package{station=station,index=(byte)i,cargo=cargo,pallet=pallet,sling=sling,fuel=fuel,kg=kg};
                return true;
            }
            return false;
        }
        internal static bool HasLoad(Aircraft donor)=>Find(donor,null,out _);
        internal static CarriedUnit NextPallet(Palisade ship,Aircraft donor)
            =>Find(donor,ship,out var package)?package.pallet:null;
        internal static bool CanDeliver(Palisade ship,Aircraft donor)=>ship&&ship.Active&&donor&&
            donor.NetworkHQ==ship.plane.NetworkHQ&&Find(donor,ship,out _);

        static bool Healthy(FuelTank tank)=>tank&&tank.GetCapacity()>0&&
            !Native.Get<bool>(tank,"ruptured")&&!Native.Get<bool>(tank,"onFire")&&Native.Get<float>(tank,"leakRate")<=0;
        static float FuelRoom(Palisade ship)
        {
            var plane=ship.plane;
            if(plane.IsServer&&!plane.LocalSim&&plane.Player&&Time.unscaledTime-ship.tankTime>4)return 0;
            float observed=plane.GetFuelQuantity();
            float ratio=observed>0?Clamp01(ship.AvailableFuel/observed):1;
            float room=0;
            foreach(var tank in plane.GetFuelTanks())
                if(Healthy(tank))room+=Max(0,tank.GetCapacity()-tank.GetLevel()*ratio);
            return room;
        }
        static float Pump(Aircraft plane,float amount)
        {
            // Refuel(Unit) would refill the entire aircraft for one canister.
            // A common fraction of headroom keeps the wing tanks balanced.
            float room=0;
            foreach(var tank in plane.GetFuelTanks())
                if(Healthy(tank))room+=Max(0,tank.GetCapacity()-tank.GetLevel());
            if(room<1)return 0;
            float fraction=Clamp01(amount/room),added=0;
            foreach(var tank in plane.GetFuelTanks())
            {
                if(!Healthy(tank))continue;
                float cap=tank.GetCapacity(),before=tank.GetLevel();
                if(before<cap&&tank.Refuel(Lerp(before,cap,fraction)/cap))added+=tank.GetLevel()-before;
            }
            return added;
        }

        // A null donor is a read-only test for at least one affordable round.
        // The native rearm RPC indexes slot zero on every station, then fills
        // missile rails in reverse order. Skip a whole damaged station.
        static float Restock(Palisade ship,Aircraft donor,float kg)
        {
            var plane=ship.plane;
            var stations=plane.weaponStations;
            foreach(var s in stations)if(s.Weapons.Count==0||!s.Weapons[0])return 0;
            int[] rounds=donor?new int[stations.Count]:null;
            float loaded=0,cost=0;
            var pilot=plane.Player;
            for(int i=0;i<stations.Count;i++)
            {
                var s=stations[i];var w=s.WeaponInfo;
                if(!w||w.nuclear||w.strategic||w.energy||w.cargo||w.massPerRound<=0||
                    s.SalvoInProgress||s.Reloading||!(s.Weapons[0] is MountedMissile))continue;
                int missing=0;
                foreach(var rail in s.Weapons)
                {
                    if(!rail||!rail.IsAttached()||!(rail is MountedMissile)){missing=0;break;}
                    if(rail.GetAmmoLoaded()>0)continue;
                    if(rail.gameObject.activeSelf){missing=0;break;}
                    missing++;
                }
                int count=FloorToInt(Min(missing,(kg-loaded)/w.massPerRound));
                if(pilot&&w.costPerRound>0)count=FloorToInt(Min(count,(pilot.Allocation-cost)/w.costPerRound));
                if(count<=0)continue;
                if(!donor)return count*w.massPerRound;
                rounds[i]=count;
                loaded+=count*w.massPerRound;cost+=count*w.costPerRound;
            }
            if(loaded<=0)return 0;
            if(pilot&&cost>0)pilot.AddAllocation(-cost);
            plane.RpcRearm(new RearmEventArgs{Rearmer=donor,Stations=rounds});
            return loaded;
        }

        static void Remove(WeaponStation station,UnitCargo cargo,int count)
        {
            cargo.RemoveUnitsWithoutDeploy(count);
            station.AccountAmmo();
            station.Updated();
        }
        static bool Connected(Aircraft plane)=>!DeckLink.Online||!plane.Player||plane.LocalSim||
            DeckLink.Subscribed(plane.Player.Owner);
        internal static bool Transfer(Palisade ship,Aircraft donor,out float stores,out float fuel,int packages=64)
        {
            stores=fuel=0;
            if(!ship||!ship.Active||!ship.plane.IsServer||!donor||!donor.IsServer||
                !DeckLink.Allowed||!Connected(ship.plane)||!Connected(donor)||donor.NetworkHQ!=ship.plane.NetworkHQ)return false;
            var plane=ship.plane;
            for(int n=0;n<packages&&Find(donor,ship,out var item);n++)
            {
                var receipt=new SupplyReceipt{carrier=plane.NetId,donor=donor.NetId,station=item.station.Number,index=item.index};
                if(item.sling&&!item.sling.IsServer)break;
                if(item.fuel)
                {
                    // Reconcile engine burn reported by a remote pilot before
                    // applying this delivery to the host's observer tanks.
                    if(!plane.LocalSim&&plane.Player)
                    {
                        float burn=plane.GetFuelQuantity()-ship.AvailableFuel;
                        if(burn>0)plane.UseFuel(burn);
                    }
                    receipt.fuel=Pump(plane,item.kg);
                    if(receipt.fuel<=0)break;
                    if(!plane.LocalSim)ship.pilotFuel+=receipt.fuel;
                    fuel+=receipt.fuel;
                }
                else
                {
                    float service=Min(item.kg,Max(0,Magazine-ship.magazine));
                    float missiles=service<item.kg?Restock(ship,donor,item.kg-service):0;
                    if(service+missiles<=0)break;
                    ship.magazine+=service;
                    stores+=service+missiles;
                }
                if(item.cargo)
                {
                    Remove(item.station,item.cargo,1);
                    donor.AddDroppedCargo(item.station,item.index,1);
                    receipt.remaining=(byte)item.cargo.GetAmmoLoaded();
                }
                else
                {
                    receipt.sling=item.sling.NetId;
                    donor.SetSlingLoadAttachment(item.sling,SlingloadHook.DeployState.Retracting);
                    item.sling.Networkdisabled=true;
                }
                DeckLink.SendSupply(plane.NetworkHQ,receipt);
                if(item.sling)break;
            }
            if(stores+fuel<=0)return false;
            Plugin.InfoLine($"AC-91 #{plane.NetId} supplied by #{donor.NetId} / {stores:F1} kg stores / {fuel:F1} kg fuel");
            return true;
        }

        // AddDroppedCargo covers late joins. Current peers need to retire the
        // same pallet without the native deploy RPC spawning an extra crate.
        internal static void Register()=>Protocol.Set<SupplyReceipt>((w,m)=>{
            w.WriteUInt32(m.carrier);w.WriteUInt32(m.donor);w.WriteUInt32(m.sling);
            w.WriteByte(m.station);w.WriteByte(m.index);w.WriteByte(m.remaining);w.WriteSingleConverter(m.fuel);
        },r=>new SupplyReceipt{carrier=r.ReadUInt32(),donor=r.ReadUInt32(),sling=r.ReadUInt32(),
            station=r.ReadByte(),index=r.ReadByte(),remaining=r.ReadByte(),fuel=r.ReadSingleConverter()});
        internal static void Listen(IMessageReceiver bus)=>bus.RegisterHandler<SupplyReceipt>(Received,false);
        internal static void Stop(IMessageReceiver bus)=>bus?.UnregisterHandler<SupplyReceipt>();
        static void Received(INetworkPlayer sender,SupplyReceipt m)
        {
            if(!DeckLink.Client||!DeckLink.CanRequest||!Operations.Local(out var pilot)||!pilot.HQ||
                !(m.fuel>=0&&m.fuel<=10001))return;
            foreach(var a in pilot.HQ.GetActiveAircraft(false))
            {
                if(!a||a.IsServer||a.disabled)continue;
                if(a.NetId==m.carrier&&m.fuel>0&&Plugin.IsOurs(a))Pump(a,m.fuel);
                if(a.NetId!=m.donor||!IsDonor(a)||m.station>=a.weaponStations.Count)continue;
                var station=a.weaponStations[m.station];
                if(m.index>=station.Weapons.Count)continue;
                var weapon=station.Weapons[m.index];
                if(!weapon)continue;
                if(m.sling==0&&weapon is UnitCargo cargo)
                {
                    int count=cargo.GetAmmoLoaded()-m.remaining;
                    if(count>0)Remove(station,cargo,count);
                }
                // Native sling replication excludes the pilot who owns the
                // joint. Retire that joint without requesting another drop.
                if(m.sling!=0&&a.LocalSim&&weapon is SlingloadHook hook&&hook.GetSuspendedUnit() is Container c&&
                    c&&c.NetId==m.sling&&hook.deployState==SlingloadHook.DeployState.Connected)
                {
                    c.AttachOrDetachSlingHook(a,false);
                    Native.Set(a,"slungUnit",null);
                    hook.ApplyState(c,SlingloadHook.DeployState.Retracting);
                }
            }
        }
    }

    internal struct SupplyReceipt
    {
        internal uint carrier,donor,sling;
        internal byte station,index,remaining;
        internal float fuel;
    }
    internal static partial class DeckLink
    {
        internal static void SendSupply(FactionHQ hq,SupplyReceipt m)
        {
            if(!Online||!Allowed)return;
            foreach(var peer in clients.Keys)
            {
                if(!Subscribed(peer))continue;
                var pilot=Owner(peer);
                if(pilot&&pilot.HQ==hq)peer.Send(m,Channel.Reliable);
            }
        }
    }
}
