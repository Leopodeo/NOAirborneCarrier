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
            Station("Dorsal radar","KEEL",new Vector3(0,5.9f,-8),"Radar_CJ1");
            foreach(var side in new[]{"P","S"})
            {
                float x=side=="P"?-1:1;
                Station((x<0?"Port":"Starboard")+" intercept","ROOT."+side,new Vector3(x*66,-3.47f,-6.5f),"AAM3_double","AAM1_double","AAM2_double","ECMPod1");
                Station((x<0?"Port":"Starboard")+" escort","ROOT."+side,new Vector3(x*74,-2.93f,-12f),"AAM1_double","AAM3_double","AAM2_double","JammingPod1");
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
                Kit("Airborne command",.65f,"Radar_CJ1","AAM3_double","AAM1_double","AAM3_double","AAM1_double"),
                Kit("Electronic support",.72f,"Radar_CJ1","ECMPod1","JammingPod1","ECMPod1","JammingPod1"),
                Kit("Ferry",.9f,null,null,null,null,null)};
            ap.DefaultPlayerLoadout=ap.StandardLoadouts[0].loadout.Clone();
            a.loadout=ap.DefaultPlayerLoadout.Clone();
        }
    }
}
