using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using NuclearOption.SavedMission;
using static AirborneCarrier.Native;

namespace AirborneCarrier
{
    internal sealed partial class Airframe
    {
        void Armament()
        {
            var list=new List<HardpointSet>();
            var lookup=catalogue.weaponMounts.ToDictionary(x=>x.jsonKey);
            void Station(string name,string parent,Vector3 position,params string[] items)
            {
                var set=new HardpointSet{name=name,massLimit=7000,dimensions=new Vector3(6,5,9),precludingHardpointSets=new List<byte>(),SymmetryName=""};
                set.weaponOptions.Add(null);
                foreach(var key in items)set.weaponOptions.Add(lookup[key]);
                var p=stations[parent];
                var socket=Point(p.transform,name,position);socket.rotation=Quaternion.identity;
                var point=new Hardpoint{part=p,transform=socket,bayDoors=Array.Empty<BayDoor>(),BuiltInTurrets=Array.Empty<Turret>(),BuiltInWeapons=Array.Empty<Weapon>(),HardpointIndex=list.Count};
                ClearArray(point,"pylonOptions");set.hardpoints.Add(point);list.Add(set);
            }
            // Same socket depth below the crown, forward of the landing pad.
            // The old station at -16.5 m now houses the aft stores conveyor.
            Station("Dorsal radar","KEEL",new Vector3(0,8.95f,21.5f),"Radar_CJ1");
            foreach(var side in new[]{"P","S"})
            {
                float x=side=="P"?-1:1;
                Station((x<0?"Port":"Starboard")+" intercept","ROOT."+side,new Vector3(x*66,-3.47f,-6.5f),"AAM3_double","AAM1_double","AAM2_double","ECMPod1");
                Station((x<0?"Port":"Starboard")+" escort","ROOT."+side,new Vector3(x*74,-2.93f,-12f),"AAM1_double","AAM3_double","AAM2_double","JammingPod1");
            }

            // Keep the five original station indices stable. One hardpoint set
            // represents a bank, and every cell is a real single-round hardpoint.
            // Native loadout accounting therefore charges for twenty mounts,
            // tracks each launch and removes exactly one round's mass per shot.
            const string scimitar="AAM4_single_internal",scythe="AAM2_single_internal",
                arad="ARM1_single",heavy="AGM_heavy_internal",antiship="AShM1_internal",
                strike="AShM2_single",cruise="CruiseMissile1_internal";
            var ordnance=new[]{scimitar,scythe,arad,heavy,antiship,strike,cruise};
            var keel=stations["KEEL"];
            VlsArt.Build(keel);
            SupplyLiftArt.Build(keel);
            for(int bank=0;bank<4;bank++)
            {
                string label="VLS "+(bank<2?"port":"stbd")+((bank&1)==0?" inner":" outer")+" ×"+VlsDrum.PerBank;
                var set=new HardpointSet{name=label,massLimit=30000,dimensions=new Vector3(6.6f,6,6.6f),
                    precludingHardpointSets=new List<byte>(),SymmetryName=""};
                set.weaponOptions.Add(null);
                foreach(string key in ordnance)set.weaponOptions.Add(lookup[key]);
                for(int slot=0;slot<VlsDrum.PerBank;slot++)
                {
                    var center=VlsArt.Cell(bank,slot)-Vector3.up*VlsCell.Depth;
                    var socket=Point(keel.transform,label+" / "+(slot+1).ToString("00"),center);
                    socket.rotation=Quaternion.Euler(-90,0,0);
                    var cell=socket.gameObject.AddComponent<VlsCell>();
                    cell.bank=bank;cell.slot=slot;cell.enabled=false;
                    var hp=new Hardpoint{part=keel,transform=socket,bayDoors=Array.Empty<BayDoor>(),
                        BuiltInTurrets=Array.Empty<Turret>(),BuiltInWeapons=Array.Empty<Weapon>(),HardpointIndex=list.Count};
                    ClearArray(hp,"pylonOptions");
                    set.hardpoints.Add(hp);
                }
                list.Add(set);
            }
            a.weaponManager.hardpointSets=list.ToArray();
            StandardLoadout Kit(string name,float fuel,params string[] items)
            {
                var load=new Loadout();
                foreach(var key in items)load.mounts.Add(Loadout.Mount.FromWeaponMountSafe(key==null?null:lookup[key]));
                return new StandardLoadout{Name=name,loadout=load,FuelRatio=fuel};
            }
            var ap=def.aircraftParameters;
            ap.StandardLoadouts=new[]{
                Kit("Airborne command",.65f,"Radar_CJ1","AAM3_double","AAM1_double","AAM3_double","AAM1_double",scimitar,arad,scimitar,heavy),
                Kit("Electronic support",.72f,"Radar_CJ1","ECMPod1","JammingPod1","ECMPod1","JammingPod1",scimitar,arad,scimitar,arad),
                Kit("Ferry",.9f,null,null,null,null,null,null,null,null,null),
                Kit("Fleet air defence",.65f,"Radar_CJ1","AAM3_double","AAM1_double","AAM3_double","AAM1_double",scimitar,scythe,scimitar,scythe),
                Kit("Standoff strike",.55f,"Radar_CJ1","AAM3_double","AAM2_double","AAM3_double","AAM2_double",cruise,arad,cruise,heavy),
                Kit("Maritime strike",.60f,"Radar_CJ1","AAM2_double","JammingPod1","AAM2_double","JammingPod1",antiship,strike,antiship,scimitar)};
            ap.DefaultPlayerLoadout=ap.StandardLoadouts[0].loadout.Clone();
            a.loadout=ap.DefaultPlayerLoadout.Clone();
        }
    }
}
