using System;
using System.Linq;
using UnityEngine;
using Mirage;
using NuclearOption.Networking;
using static UnityEngine.Mathf;

namespace AirborneCarrier
{
    // Propellant burn is simulated on the aircraft owner's peer. Native
    // observer tanks have the last service setting but no engine draw.
    internal struct TankReading
    {
        internal uint aircraft,carrier;
        internal byte contact;
        internal float kg,ack;
        internal byte mode,speed;
        internal ushort altitude,course,bearing,distance;
        // Report only a bounded orbit relative to the pilot's live aircraft.
        // This is a steering hint. It never sets an aircraft pose or velocity.
        internal void ReadDirector(Palisade ship)
        {
            ack=ship.issuedFuel;
            mode=(byte)((ship.isolated<<2)|(ship.Powered?0:64));
            if(!ship.guided)return;
            mode|=(byte)(ship.turning?ship.leftOrbit?130:2:1);
            speed=(byte)(ship.liftHold?90:Clamp(RoundToInt(ship.targetSpeed),100,178));
            altitude=(ushort)Clamp(RoundToInt(ship.targetAltitude),650,14000);
            course=(ushort)RoundToInt(Repeat(ship.course,360)*10);
            if(!ship.turning)return;
            var delta=ship.station.ToLocalPosition()-ship.transform.position;
            delta.y=0;
            bearing=(ushort)RoundToInt(Repeat(Atan2(delta.x,delta.z)*Rad2Deg,360)*10);
            distance=(ushort)Clamp(RoundToInt(delta.magnitude),Palisade.MinOrbit,Palisade.MaxOrbit);
        }
        internal void FollowDirector(Palisade ship)
        {
            ship.ownerPower=(mode&64)==0;ship.SetGenerators((mode>>2)&15);
            ship.guided=(mode&3)==1||(mode&3)==2;
            ship.turning=(mode&3)==2;
            ship.leftOrbit=ship.turning&&(mode&128)!=0;
            ship.liftHold=ship.guided&&!ship.turning&&speed==90;
            if(!ship.guided)return;
            ship.targetSpeed=Clamp((float)speed,100,178);
            ship.targetAltitude=Clamp((float)altitude,650,14000);
            ship.course=Repeat(course*.1f,360);
            if(!ship.turning)return;
            float theta=bearing*.1f*Deg2Rad;
            ship.OrbitRadius=Clamp((float)distance,Palisade.MinOrbit,Palisade.MaxOrbit);
            var offset=new Vector3(Sin(theta),0,Cos(theta))*ship.OrbitRadius;
            ship.station=(ship.transform.position+offset).ToGlobalPosition();
        }
    }
    internal static partial class DeckLink
    {
        static float nextReading;
        static void SendReading(Player player)
        {
            if(!player||!player.Aircraft||!player.Aircraft.LocalSim||player.Aircraft.disabled||Time.unscaledTime<nextReading)return;
            var a=player.Aircraft;
            if(!Plugin.IsOurs(a)&&(!Arrival.assigned||Arrival.plane!=a))return;
            var bay=Arrival.assigned&&Arrival.plane==a?Arrival.lane:null;
            if(bay!=null&&bay.backupLower)return;
            nextReading=Time.unscaledTime+(bay!=null?.12f:.65f);
            var report=new TankReading{aircraft=a.NetId,kg=a.GetFuelQuantity()};
            if(Plugin.IsOurs(a)&&a.TryGetComponent<Palisade>(out var ship))report.ReadDirector(ship);
            if(bay!=null&&bay.carrier)
            {
                report.carrier=bay.carrier.NetId;
                report.contact=bay.OwnerContact();
            }
            NetworkManagerNuclearOption.i.Client.Send(report,Channel.Unreliable);
        }
        static void ReadTanks(INetworkPlayer sender,TankReading m)
        {
            if(!Online||!Allowed||!Spawner.i||!Spawner.i.IsServer||sender==null||
                !clients.TryGetValue(sender,out var peer)||Time.unscaledTime<peer.sampleAt)return;
            peer.sampleAt=Time.unscaledTime+.085f;
            var p=Owner(sender);
            if(!p||!p.HQ||!p.Aircraft||p.Aircraft.LocalSim||p.Aircraft.Player!=p||m.aircraft!=p.Aircraft.NetId||
                !(m.kg>=0)||m.kg>500000)return;
            var a=p.Aircraft;
            if(Plugin.IsOurs(a))
            {
                var ship=a.GetComponent<Palisade>();
                if(ship&&ship.plane==a&&ship.Active&&m.ack>=0&&m.ack<=ship.issuedFuel)
                {
                    // Ignore fuel already committed to a launch or transfer in
                    // the interval between a reading and its acknowledgement.
                    ship.pilotFuel=Min(a.GetFuelQuantity(),Max(0,m.kg-(ship.issuedFuel-m.ack)));
                    m.FollowDirector(ship);
                    ship.tankTime=Time.unscaledTime;
                }
                return;
            }
            foreach(var ship in Palisade.Fleet)
            {
                if(!ship||!ship.plane||ship.plane.NetworkHQ!=p.HQ)continue;
                foreach(var b in ship.bays)
                {
                    if(ship.plane.NetId!=m.carrier||b==null||b.guest!=a||b.stage<Stage.Approach)continue;
                    if(!ship.Active)
                    {
                        if(b.Evacuating&&m.contact==4)b.RecordContact(4);
                        return;
                    }
                    b.RecordContact(m.contact);
                    if(b.stage>Stage.Service||Time.unscaledTime-b.sampleTime<.5f)return;
                    float target=a.GetFuelTanks().Sum(t=>t?t.GetCapacity()*a.fuelLevel:0);
                    b.arrivalFuel=Clamp(m.kg,0,target);b.sampleTime=Time.unscaledTime;
                    return;
                }
            }
        }
    }
    public sealed partial class Palisade
    {
        internal float pilotFuel,tankTime=-100,hostFuel;
        internal float AvailableFuel
        {
            get
            {
                if(!plane)return 0;
                if(!plane.IsServer&&linked)return hostFuel;
                if(plane.LocalSim||!plane.IsServer||!plane.Player)return plane.GetFuelQuantity();
                if(Time.unscaledTime-tankTime>4)return 0;
                return Min(plane.GetFuelQuantity(),pilotFuel);
            }
        }
    }
    internal sealed partial class Bay
    {
        internal float arrivalFuel,sampleTime=-100;
        float contactAt=-100;
        byte contact;
        // A remote aircraft is rendered from buffered snapshots. Sampling
        // the two independently interpolated transforms on the host alone
        // can put a correctly aligned guest several metres behind the hook.
        // Confirm the physical envelope on the pilot's simulation. The host
        // independently checks closure, attitude, clearance and cross-track.
        // At the last few centimetres the winch can take another second
        // to settle. Wait for the pilot's body to match the moving pickup.
        const float LockSpeed=.44f;
        internal byte OwnerContact()
        {
            if(!guest||!guest.LocalSim||!guest.rb||guest.disabled||guest.gearDeployed||
               guest.gearState!=LandingGear.GearState.LockedRetracted)return 0;
            var e=Error;
            if(stage==Stage.Approach&&depth>=.99f&&Envelope(e,false))return 1;
            if(stage==Stage.Capture&&e.magnitude<1.25f&&Closing.magnitude<LockSpeed&&
               Quaternion.Angle(guest.transform.rotation,ship.transform.rotation)<3.5f)return 2;
            if(!latch||latch.connectedBody!=carrier.rb||Displacement.magnitude>2.5f||!AnchorSettled)return 0;
            if((stage==Stage.Hoist||Retracting)&&depth<=.01f)return 3;
            if(stage==Stage.Depart&&!Retracting&&depth>=.99f)return 4;
            return 0;
        }
        internal void RecordContact(byte value)
        {
            contact=value;contactAt=Time.unscaledTime;
        }
        bool Confirms(byte value)=>contact==value&&Time.unscaledTime-contactAt<=.75f;
        // Bound the timing allowance along the flight path. A stale report
        // never substitutes for the pilot's current close-range measurement.
        float LagDistance=>Clamp(PointVelocity.magnitude*.32f,7,37);
        bool Envelope(Vector3 e,bool observed)
        {
            float lag=observed?LagDistance:0;
            return Abs(e.x)<=8&&e.y>=-15&&e.y<=3.5f&&e.z<=10&&e.z>=-17-lag&&e.magnitude<=24+lag&&
                Closing.magnitude<=13&&Quaternion.Angle(guest.transform.rotation,ship.transform.rotation)<=26;
        }
        bool StableAtHook()
        {
            var e=Error;
            float angle=Quaternion.Angle(guest.transform.rotation,ship.transform.rotation);
            if(!Remote)return e.magnitude<.9f&&Closing.magnitude<LockSpeed&&angle<3;
            return Confirms(2)&&Abs(e.x)<3.5f&&Abs(e.y)<3.5f&&e.z<3.5f&&e.z> -LagDistance&&
                Closing.magnitude<4&&angle<6;
        }
    }
}
