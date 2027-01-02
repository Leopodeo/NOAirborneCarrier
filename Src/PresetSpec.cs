using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using NuclearOption.SavedMission;

namespace AirborneCarrier
{
    // Mission data uses catalogue keys. No prefab, position, price, mass or
    // mutable stock Loadout is shared between a berth, the UI and a request.
    [Serializable]
    internal sealed class PresetSpec : IEquatable<PresetSpec>
    {
        public string aircraft;
        public int fuel;
        public string[] mounts;
        internal PresetSpec Clone()=>new PresetSpec
        {
            aircraft=aircraft,fuel=fuel,mounts=mounts==null?null:(string[])mounts.Clone()
        };
        public bool Equals(PresetSpec other)=>Presets.Same(this,other);
        public override bool Equals(object obj)=>Equals(obj as PresetSpec);
        public override int GetHashCode()
        {
            unchecked
            {
                int hash=(aircraft?.GetHashCode()??0)*31+fuel;
                if(mounts!=null)foreach(string m in mounts)hash=hash*31+(m?.GetHashCode()??0);
                return hash;
            }
        }
    }

    internal readonly struct PresetOption
    {
        internal readonly string key,label;
        internal readonly float cost,mass;
        internal PresetOption(WeaponMount m,HardpointSet set)
        {
            int n=set.hardpoints.Count;
            key=m?m.jsonKey:"";
            label=m?m.mountName:"Empty";
            if(m&&n>1)
            {
                // State the total when both pylons carry a multiple rack.
                // For guns keep the game's per-gun round count visible.
                string weapon=m.info?m.info.weaponName:null;
                label=!string.IsNullOrEmpty(weapon)&&!m.info.gun&&m.ammo>0&&
                    (label==weapon||label==weapon+" x"+m.ammo)
                    ?weapon+" x"+(n*m.ammo):n+"x "+label;
            }
            cost=m?WeaponChecker.GetMountCost(m,set):0;
            mass=Presets.Mass(m,set);
        }
    }

    internal static partial class Presets
    {
        internal const byte Custom=255;
        internal const int MinFuel=25,MaxFuel=100;
        internal static bool Same(PresetSpec a,PresetSpec b)
            =>ReferenceEquals(a,b)||a!=null&&b!=null&&a.aircraft==b.aircraft&&a.fuel==b.fuel&&
                (ReferenceEquals(a.mounts,b.mounts)||a.mounts!=null&&b.mounts!=null&&a.mounts.SequenceEqual(b.mounts));

        static HardpointSet[] Points(AircraftDefinition d)
            =>d&&d.unitPrefab?d.unitPrefab.GetComponent<Aircraft>().weaponManager.hardpointSets:Array.Empty<HardpointSet>();
        internal static string Station(AircraftDefinition d,int index)
        {
            var points=Points(d);
            if(index<0||index>=points.Length)return "";
            string label=points[index].name;
            // Native dropdowns show a single missile, so their bank name
            // carries the count. Here each option already shows the total.
            if(d==Plugin.Type&&index>=CarrierKits.FirstBank)
            {
                string count=" ×"+points[index].hardpoints.Count;
                if(label.EndsWith(count,StringComparison.Ordinal))return label.Substring(0,label.Length-count.Length);
            }
            return label;
        }
        internal static int Mate(AircraftDefinition d,int index)
        {
            var p=Points(d);
            if(index<0||index>=p.Length)return -1;
            // The AC-91 groups its stations by wing. Only adjacent mirror
            // pairs can be expressed by the stock SymmetryWithPrev flag.
            if(d==Plugin.Type)
            {
                if(index==0)return -1;
                int mate=(index-1)%4<2?index+2:index-2;
                return mate<p.Length?mate:-1;
            }
            if(p[index].SymmetryWithPrev)return index-1;
            return index+1<p.Length&&p[index+1].SymmetryWithPrev?index+1:-1;
        }
        internal static float Mass(WeaponMount m,HardpointSet p)
            =>m?p.hardpoints.Count*(m.emptyMass+(m.info?m.info.massPerRound*m.ammo:0)):0;

        // A disabled or event-only local prefab can still appear in a stock
        // hardpoint list. Require a real catalogue entry for save and network use.
        static bool Conventional(WeaponMount m)
        {
            if(!m||m.Cargo||m.Troops||m.slingloadHook||string.IsNullOrEmpty(m.jsonKey)||
                m.jsonKey=="AIR-2_Genie_single"||Encyclopedia.WeaponLookup==null||
                !Encyclopedia.WeaponLookup.TryGetValue(m.jsonKey,out var registered)||registered!=m)return false;
            var w=m.info;
            return !w||!(w.nuclear||w.strategic||w.cargo||w.troops||w.sling||w.mountedUnit||w.rearmShip||w.rearmGround);
        }
        static bool Available(WeaponMount m,HardpointSet point,FactionHQ hq)
            =>Conventional(m)&&WeaponChecker.MountAllowedHardpoint(m,point)&&WeaponChecker.MountAllowedHQ(m,hq);
        static WeaponMount Resolve(HardpointSet point,string key)
        {
            if(string.IsNullOrEmpty(key)||Encyclopedia.WeaponLookup==null||!Encyclopedia.WeaponLookup.TryGetValue(key,out var m)||
                !Conventional(m)||!WeaponChecker.MountAllowedHardpoint(m,point))return null;
            return m;
        }
        internal static PresetOption[] Options(AircraftDefinition d,FactionHQ hq,PresetSpec spec,int index)
        {
            var points=Points(d);
            if(index<0||index>=points.Length)return Array.Empty<PresetOption>();
            var point=points[index];
            var result=new List<PresetOption>(point.weaponOptions.Count+1){new PresetOption(null,point)};
            // Preclusion need not be symmetric. Keep the current station editable
            // when the user has to clear one side of a conflict.
            if(spec!=null&&spec.aircraft==d.jsonKey&&spec.mounts?.Length==points.Length)
            {
                for(int i=0;i<points.Length;i++)
                {
                    if(i==index||string.IsNullOrEmpty(spec.mounts[i]))continue;
                    if(point.precludingHardpointSets.Contains((byte)i)||points[i].precludingHardpointSets.Contains((byte)index))
                        return result.ToArray();
                }
            }
            foreach(var m in point.weaponOptions)
                if(Available(m,point,hq))result.Add(new PresetOption(m,point));
            return result.ToArray();
        }
        internal static PresetSpec FromLoadout(AircraftDefinition d,Loadout loadout,float ratio)
        {
            if(!d)return null;
            var points=Points(d);
            var slots=new string[points.Length];
            for(int i=0;i<slots.Length;i++)
            {
                var m=loadout?.mounts!=null&&i<loadout.mounts.Count?loadout.mounts[i].WeaponMount:null;
                slots[i]=Conventional(m)&&WeaponChecker.MountAllowedHardpoint(m,points[i])?m.jsonKey:"";
            }
            return new PresetSpec{aircraft=d.jsonKey,fuel=Mathf.Clamp(Mathf.RoundToInt(ratio*100),MinFuel,MaxFuel),mounts=slots};
        }
        // The editor always starts with an editable, legal copy. An explicit
        // customized or named dispatch instead fails if its stores are unavailable.
        internal static PresetSpec From(AircraftDefinition d,FactionHQ hq,int profile)
        {
            var spec=Recipe(d,profile);
            if(spec==null)return null;
            var points=Points(d);
            for(int i=0;i<points.Length;i++)
            {
                var key=spec.mounts[i];
                if(key!=""&&!Available(Resolve(points[i],key),points[i],hq))spec.mounts[i]="";
            }
            return spec;
        }

        static bool Shape(AircraftDefinition d,PresetSpec spec,int count)
            =>d&&spec!=null&&spec.aircraft==d.jsonKey&&spec.fuel>=MinFuel&&spec.fuel<=MaxFuel&&
              count>=0&&count<=Loadout.MAX_MOUNTS&&spec.mounts?.Length==count;

        // Mirrored manifests are refreshed many times a second. Inspect the
        // small key array directly here, then VetWeapon on the launch copy.
        internal static bool Valid(AircraftDefinition d,FactionHQ hq,PresetSpec spec)
        {
            var points=Points(d);
            if(!Shape(d,spec,points.Length))return false;
            for(int i=0;i<points.Length;i++)
            {
                if(spec.mounts[i]=="")continue;
                var m=Resolve(points[i],spec.mounts[i]);
                if(!m||!WeaponChecker.MountAllowedHQ(m,hq))return false;
                foreach(byte conflict in points[i].precludingHardpointSets)
                    if(conflict<points.Length&&spec.mounts[conflict]!="")return false;
            }
            return true;
        }

        internal static string Build(AircraftDefinition d,FactionHQ hq,PresetSpec spec,out Loadout kit,out float cost,out float mass)
        {
            var points=Points(d);
            cost=mass=0;
            kit=new Loadout(new List<Loadout.Mount>(points.Length));
            if(!Shape(d,spec,points.Length))return "Invalid aircraft, stations or fuel";
            for(int i=0;i<points.Length;i++)
            {
                string key=spec.mounts[i];
                if(key==""){kit.mounts.Add(Loadout.Mount.Empty);continue;}
                var m=Resolve(points[i],key);
                if(!m)return points[i].name+" unavailable";
                kit.mounts.Add(new Loadout.Mount(m));
                cost+=WeaponChecker.GetMountCost(m,points[i]);
                mass+=Mass(m,points[i]);
            }
            return Vet(d,hq,kit);
        }

        internal static string Vet(AircraftDefinition d,FactionHQ hq,Loadout kit)
        {
            var points=Points(d);
            if(kit==null||kit.mounts.Count!=points.Length)return "Incomplete loadout";
            // Deck dispatch has no Airbase object. VetWeapon uses the ordinary
            // HQ, event, hardpoint and conflict checks with a null base. The
            // pilot's current allocation is checked against the whole quote.
            var resources=new WeaponChecker.LoadoutResources(float.MaxValue,0,null);
            for(int i=0;i<points.Length;i++)
            {
                var mount=kit.mounts[i];
                if(mount.MountType==MountType.Empty)continue;
                var m=mount.WeaponMount;
                if(mount.MountType!=MountType.Weapon||!Conventional(m))return "Conventional stores only";
                if(!WeaponChecker.VetWeapon(ref resources,m,points[i],kit,null,hq,null,out var reason,out _))
                    return points[i].name+" / "+reason;
            }
            return null;
        }
    }
}
